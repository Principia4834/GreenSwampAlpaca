using System.Diagnostics;
using Avalonia.Platform;

namespace GreenSwamp.Alpaca.Desktop;

// On Linux the web view needs WebKitGTK or WPE WebKit, neither of which every system has. The control chooses between
// them itself (WPE if present, otherwise WebKitGTK); this only records what is there and, if neither is, says so.
internal static class WebBackend
{
    private const string Install =
        "Install WebKitGTK 4.1 and try again:\n\n" +
        "Debian / Ubuntu:  sudo apt install libgtk-3-0 libwebkit2gtk-4.1-0 libsoup-3.0-0\n" +
        "Fedora:  sudo dnf install gtk3 webkit2gtk4.1 libsoup3\n" +
        "Arch:  sudo pacman -S gtk3 webkit2gtk-4.1 libsoup3";

    // Null if a web view can be used (always, other than on Linux), otherwise what to tell the person.
    public static string? Check()
    {
        if (!OperatingSystem.IsLinux()) return null;
        try
        {
            var gtk = WebViewAdapterInfo.GetAdapterInfo(WebViewAdapterType.WebKitGtk);
            var wpe = WebViewAdapterInfo.GetAdapterInfo(WebViewAdapterType.WpeWebKit);
            Trace.TraceInformation("WebKitGTK: installed={0} version={1} {2}", gtk.IsInstalled, gtk.Version, gtk.UnavailableReason);
            Trace.TraceInformation("WPE WebKit: installed={0} version={1} {2}", wpe.IsInstalled, wpe.Version, wpe.UnavailableReason);
            if (gtk.IsInstalled || wpe.IsInstalled) return null;
            return $"No web view library was found on this computer.\n\n{Install}";
        }
        catch (Exception ex)
        {
            // A failed check is not a reason to stop: the control will report its own failure.
            Trace.TraceWarning("The web view libraries could not be checked: {0}", ex.Message);
            return null;
        }
    }
}
