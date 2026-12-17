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

// Source-generated serializer so the settings file works in trimmed builds.
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ClientSettings))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(Dictionary<string, WindowPlacement>))]
internal sealed partial class ClientJsonContext : JsonSerializerContext;

internal sealed record ServerEntry(string Name, string Url)
{
    public override string ToString() => $"{Name}  ({Url})";
}

// Per-user client settings: the saved servers and the certificate fingerprints the user has confirmed.
internal sealed class ClientSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GreenSwampAlpaca", "client.json");

    // Saved servers shown in the picker.
    public List<ServerEntry> Servers { get; set; } = [];

    // Confirmed SHA-256 certificate fingerprint per server origin.
    public Dictionary<string, string> TrustedFingerprints { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static ClientSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize(File.ReadAllText(FilePath), ClientJsonContext.Default.ClientSettings) ?? new ClientSettings()
                : new ClientSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return new ClientSettings();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, ClientJsonContext.Default.ClientSettings));
    }
}
