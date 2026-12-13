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
