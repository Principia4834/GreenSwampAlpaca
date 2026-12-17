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

using System.Security.Cryptography.X509Certificates;

namespace GreenSwamp.Alpaca.Server.Configuration;

// Optional HTTPS listener for the desktop client. The existing HTTP listeners are left unchanged.
public sealed class DesktopHttpsSettings
{
    public const string SectionName = "DesktopHttps";

    public bool Enabled { get; set; }

    // Absolute HTTPS origin, for example https://192.168.1.20:5443
    public string Url { get; set; } = string.Empty;

    // PKCS#12 file holding the server certificate and private key.
    public string CertificatePath { get; set; } = string.Empty;

    public string? CertificatePassword { get; set; }

    public static void Configure(WebApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(SectionName).Get<DesktopHttpsSettings>();
        if (settings is not { Enabled: true }) return;

        if (!Uri.TryCreate(settings.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException($"{SectionName}:Url must be an absolute HTTPS URL.");
        if (!Path.IsPathFullyQualified(settings.CertificatePath) || !File.Exists(settings.CertificatePath))
            throw new InvalidOperationException($"{SectionName}:CertificatePath must be the absolute path of an existing PKCS#12 file.");

        // Windows Schannel cannot use ephemeral private keys for TLS server authentication.
        var keyStorage = OperatingSystem.IsWindows() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
        var certificate = X509CertificateLoader.LoadPkcs12FromFile(settings.CertificatePath, settings.CertificatePassword, keyStorage);
        if (!certificate.HasPrivateKey || DateTime.UtcNow >= certificate.NotAfter.ToUniversalTime())
            throw new InvalidOperationException($"{SectionName}: the certificate has no private key or has expired.");

        var httpUrls = (builder.Configuration[WebHostDefaults.ServerUrlsKey] ?? string.Empty)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        builder.WebHost.ConfigureKestrel(options => options.ConfigureHttpsDefaults(https => https.ServerCertificate = certificate));
        builder.WebHost.UseUrls([.. httpUrls, url.GetLeftPart(UriPartial.Authority)]);
    }
}
