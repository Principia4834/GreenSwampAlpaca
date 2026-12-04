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
