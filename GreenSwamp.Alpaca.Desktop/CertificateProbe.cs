using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GreenSwamp.Alpaca.Desktop;

internal static class CertificateProbe
{
    // Opens a normal TLS connection that must validate against the operating system trust store,
    // and returns the server certificate's SHA-256 fingerprint.
    public static async Task<string> GetFingerprintAsync(Uri origin)
    {
        X509Certificate2? leaf = null;
        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, errors) =>
            {
                leaf = certificate is null ? null : new X509Certificate2(certificate);
                return errors == System.Net.Security.SslPolicyErrors.None;
            }
        };
        using var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(10) };
        using var response = await client.GetAsync(origin, HttpCompletionOption.ResponseHeadersRead);

        return leaf is null
            ? throw new InvalidOperationException("The server did not present a certificate.")
            : string.Join(':', leaf.GetCertHash(HashAlgorithmName.SHA256).Select(b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)));
    }
}
