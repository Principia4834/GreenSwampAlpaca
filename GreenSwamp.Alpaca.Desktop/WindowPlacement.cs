/* Copyright(C) 2025-2026 Andy Watson (andrew.w.watson@btinternet.com)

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
using System.Text.Json.Serialization;

namespace GreenSwamp.Alpaca.Desktop;

// Where a window was when it was last closed. X and Y are screen pixels, Width and Height are the window's own
// units, and Scale is the render scaling of the screen it was on.
internal sealed record WindowPlacement(int X, int Y, double Width, double Height, bool Maximized, double Scale)
{
    // Below the smallest pop-out, which can be a short strip of controls.
    private const double Smallest = 50;
    private const double Largest = 20000;

    [JsonIgnore]
    public bool IsSensible =>
        Width is >= Smallest and <= Largest
        && Height is >= Smallest and <= Largest
        && Scale is > 0 and <= 10;
}

// Placements by window key, kept in one per-user file. Placements are specific to this machine, so the file is in
// the local (non-roaming) application data.
internal sealed class PlacementStore(string path)
{
    public const string MainKey = "main";

    public static PlacementStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreenSwampAlpaca", "window.json"));

    private readonly object _gate = new();

    // The saved placement, or null if there is none or the file cannot be read or holds nothing sensible.
    public WindowPlacement? Load(string key)
    {
        lock (_gate)
            return ReadAll().TryGetValue(key, out var placement) && placement.IsSensible ? placement : null;
    }

    public void Save(string key, WindowPlacement placement)
    {
        if (!placement.IsSensible) return;
        lock (_gate)
        {
            try
            {
                var all = ReadAll();
                all[key] = placement;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                // Written beside the file and moved over it, so that a crash cannot leave half a file.
                var temp = path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(all, ClientJsonContext.Default.DictionaryStringWindowPlacement));
                File.Move(temp, path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Losing a window's place is not worth interrupting the person for.
                System.Diagnostics.Trace.TraceWarning("The window's place could not be saved: {0}", ex.Message);
            }
        }
    }

    private Dictionary<string, WindowPlacement> ReadAll()
    {
        try
        {
            if (File.Exists(path)
                && JsonSerializer.Deserialize(File.ReadAllText(path), ClientJsonContext.Default.DictionaryStringWindowPlacement) is { } read)
                return new Dictionary<string, WindowPlacement>(read, StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // An unreadable file is treated as having nothing in it.
        }
        return new Dictionary<string, WindowPlacement>(StringComparer.Ordinal);
    }
}
