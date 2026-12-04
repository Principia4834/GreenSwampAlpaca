using System.Text.Json;

namespace GreenSwamp.Alpaca.Desktop;

// Per-user client settings: the server address and the certificate fingerprints the user has confirmed.
internal sealed class ClientSettings
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GreenSwampAlpacaClient", "client.json");

    public string? ServerUrl { get; set; }

    // Confirmed SHA-256 certificate fingerprint per server origin.
    public Dictionary<string, string> TrustedFingerprints { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static ClientSettings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<ClientSettings>(File.ReadAllText(FilePath)) ?? new ClientSettings()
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
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
