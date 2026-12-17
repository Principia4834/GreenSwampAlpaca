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
