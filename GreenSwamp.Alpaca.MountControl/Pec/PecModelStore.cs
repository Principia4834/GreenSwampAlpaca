/* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published
    by the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <https://www.gnu.org/licenses/>.
 */
using System.Text.Json;

namespace GreenSwamp.Alpaca.MountControl.Pec;

/// <summary>
/// PEC models of one mount, kept as <c>&lt;name&gt;.json</c> files in the device PEC folder
/// (see <c>IVersionedSettingsService.GetDevicePecFolder</c>). Models are imported from, and exported to,
/// this server's JSON or an EQMOD PEC file (PEMPro, PECPrep).
/// </summary>
public sealed class PecModelStore(string folder, TimeProvider? time = null)
{
    public const string ImportedLineage = "imported";
    private const int MaxNameLength = 80;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { WriteIndented = true };
    private static readonly char[] Allowed = [' ', '-', '_', '.'];
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _gate = new();

    public string Folder { get; } = folder ?? throw new ArgumentNullException(nameof(folder));

    /// <summary>Names of the saved models, in order.</summary>
    public IReadOnlyList<string> Names()
    {
        lock (_gate)
        {
            return [.. Load().Keys.Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    public PecModel? Get(string name)
    {
        lock (_gate)
        {
            return Load().GetValueOrDefault(name);
        }
    }

    /// <summary>Saves a model under its own name, replacing any of that name.</summary>
    public void Save(PecModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var named = model with { Name = Clean(model.Name), Points = model.Points ?? [] };
        lock (_gate)
        {
            Write(named);
        }
    }

    public bool Delete(string name)
    {
        lock (_gate)
        {
            var path = PathOf(Clean(name));
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
    }

    /// <summary>A model as a file: this server's JSON, or EQMOD's PEC file that PEMPro reads.</summary>
    public (string FileName, string Contents) Export(string name, bool eqmod)
    {
        var model = Get(name) ?? throw new KeyNotFoundException($"No PEC model {name}");
        return eqmod
            ? (model.Name + EqmodPecFile.Extension, EqmodPecFile.Write(model))
            : (model.Name + ".json", JsonSerializer.Serialize(model, Json));
    }

    /// <summary>Takes a model file in, under a name of its own, and returns that name.</summary>
    /// <exception cref="InvalidOperationException">It is neither this server's JSON nor an EQMOD PEC file.</exception>
    public string Import(string contents, string? fileName = null, int harmonics = PecModel.DefaultHarmonics)
    {
        ArgumentNullException.ThrowIfNull(contents);
        var fallback = Path.GetFileNameWithoutExtension(fileName ?? "Imported");
        PecModel? model;
        if (EqmodPecFile.Looks(contents))
        {
            try
            {
                model = EqmodPecFile.Read(contents, fallback, _time.GetUtcNow().UtcDateTime, harmonics);
            }
            catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException)
            {
                throw new InvalidOperationException($"That PEC file cannot be used: {e.Message}");
            }
        }
        else
        {
            try
            {
                model = JsonSerializer.Deserialize<PecModel>(contents, Json);
            }
            catch (JsonException)
            {
                throw new InvalidOperationException(
                    "That is neither a PEC model saved by this server nor an EQMOD PEC file from PEMPro or PECPrep");
            }
        }

        if (model is null || !(model.WormPeriodSeconds > 0) || model.Harmonics == 0
            || !(model.StepsPerWormCycle >= 0) || model.A.Concat(model.B).Any(v => !double.IsFinite(v)))
            throw new InvalidOperationException("That is not a PEC model this server can play");

        lock (_gate)
        {
            var models = Load();
            var name = Unique(models, Clean(string.IsNullOrWhiteSpace(model.Name) ? fallback : model.Name));
            // Made against some other step count: out of step until resynced here.
            model = model with { Name = name, Points = model.Points ?? [], Lineage = ImportedLineage };
            Write(model);
            return name;
        }
    }

    /// <summary>A model's name is its file's: letters, digits, spaces and . - _ only, up to 80 characters.</summary>
    public static string Clean(string name)
    {
        var kept = new string([.. (name ?? "").Where(c => char.IsLetterOrDigit(c) || Allowed.Contains(c))]).Trim(' ', '.');
        if (kept.Length == 0) throw new ArgumentException("A PEC model needs a name of letters, digits, spaces and . - _");
        return kept.Length > MaxNameLength ? kept[..MaxNameLength].TrimEnd(' ', '.') : kept;
    }

    private static string Unique(Dictionary<string, PecModel> models, string name)
    {
        var candidate = name;
        for (var n = 2; models.Keys.Contains(candidate, StringComparer.OrdinalIgnoreCase); n++) candidate = $"{name} {n}";
        return candidate;
    }

    private string PathOf(string name) => Path.Combine(Folder, name + ".json");

    private Dictionary<string, PecModel> Load()
    {
        var models = new Dictionary<string, PecModel>(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(Folder)) return models;
        foreach (var file in Directory.EnumerateFiles(Folder, "*.json"))
        {
            try
            {
                if (JsonSerializer.Deserialize<PecModel>(File.ReadAllText(file), Json) is { Harmonics: > 0 } model)
                {
                    // The file's name is the model's, so that renaming and deleting find the file again.
                    var name = Path.GetFileNameWithoutExtension(file);
                    models[name] = model with { Name = name, Points = model.Points ?? [] };
                }
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
            {
                // An unreadable file is left out, not fatal to the others.
            }
        }
        return models;
    }

    private void Write(PecModel model)
    {
        Directory.CreateDirectory(Folder);
        var path = PathOf(model.Name);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(model, Json));
        File.Move(temporary, path, overwrite: true);
    }
}
