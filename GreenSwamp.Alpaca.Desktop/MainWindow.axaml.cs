using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Media;
using Avalonia.Threading;

namespace GreenSwamp.Alpaca.Desktop;

public partial class MainWindow : Window
{
    private static readonly string[] ChildPathPrefixes = ["/popout/", "/charts/", "/telescope-view/"];
    private static readonly Regex WindowKeyPattern = new("^[A-Za-z0-9_-]{1,128}$");

    private readonly string[] _args;
    private readonly bool _secure;
    private readonly ClientSettings _settings = ClientSettings.Load();
    private readonly Dictionary<string, NativeWebDialog> _children = new();
    private Uri? _origin;

    public MainWindow(string[] args)
    {
        _args = args;
        _secure = args.Contains("--secure", StringComparer.OrdinalIgnoreCase);
        InitializeComponent();
        _ = new PlacementTracker(this, PlacementStore.MainKey, PlacementStore.Default, PlacementGuard.MainMinWidth, PlacementGuard.MainMinHeight);
        Opened += async (_, _) => await StartAsync();
        Closing += (_, _) => CloseChildren();
        Web.EnvironmentRequested += (_, e) => ConfigureEnvironment(e);
        Web.NavigationStarted += (_, e) => GuardNavigation(e.Request, () => e.Cancel = true);
        Web.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            GuardNavigation(e.Request, () => { });
        };
        Web.WebMessageReceived += (_, e) => Dispatcher.UIThread.Post(() => HandleMainMessage(e.Body));
        ServerButton.Click += async (_, _) =>
        {
            var url = await PickServerAsync();
            if (url is not null) await ConnectAsync(url);
        };
    }

    // Keeps web view data in a per-user folder instead of beside the exe (read-only once installed). Every web view must use the same options.
    // macOS needs nothing: WKWebView already stores its data per user.
    private static void ConfigureEnvironment(WebViewEnvironmentRequestedEventArgs e)
    {
#if DEBUG
        e.EnableDevTools = true;   // temporary, for diagnosing the gamepad
#endif
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GreenSwampAlpaca", "webview");
        var cache = Path.Combine(data, "cache");
        switch (e)
        {
            case WindowsWebView2EnvironmentRequestedEventArgs windows:
                windows.UserDataFolder = data;
                break;
            case GtkWebViewEnvironmentRequestedEventArgs gtk:
                gtk.BaseDataDirectory = data;
                gtk.BaseCacheDirectory = cache;
                break;
            case LinuxWpeWebViewEnvironmentRequestedEventArgs wpe:
                wpe.DataDirectory = data;
                wpe.CacheDirectory = cache;
                break;
        }
    }

    private async Task StartAsync()
    {
        // An address on the command line wins; a single saved server is used directly; otherwise the user picks.
        var url = _args.FirstOrDefault(a => !a.StartsWith("--"));
        var first = true;
        while (true)
        {
            url ??= first && _settings.Servers.Count == 1 ? _settings.Servers[0].Url : await PickServerAsync();
            first = false;
            if (url is null) { Close(); return; }
            if (await ConnectAsync(url)) return;
            url = null;
        }
    }

    private async Task<string?> PickServerAsync()
    {
        var example = _secure ? "https://192.168.1.20:5443" : "http://192.168.1.20:31416";
        var url = await new ServerPickerWindow(_settings.Servers, text => TryGetOrigin(text, out var origin) ? origin!.AbsoluteUri : null, example)
            .ShowDialog<ServerEntry?>(this);
        _settings.Save();
        return url?.Url;
    }

    // Switches the web view to the given server. On any failure the current server stays loaded.
    private async Task<bool> ConnectAsync(string url)
    {
        if (!TryGetOrigin(url, out var origin)) return false;
        if (_secure && !await ConfirmCertificateAsync(origin!)) return false;

        CloseChildren();
        _origin = origin;
        if (!_settings.Servers.Any(s => s.Url == origin!.AbsoluteUri)) _settings.Servers.Add(new ServerEntry(origin!.Host, origin.AbsoluteUri));
        _settings.Save();
        Web.Source = origin!;
        return true;
    }

    // Secure mode only: the certificate must validate against the OS trust store and the user confirms its fingerprint on first use.
    private async Task<bool> ConfirmCertificateAsync(Uri origin)
    {
        string fingerprint;
        try
        {
            fingerprint = await CertificateProbe.GetFingerprintAsync(origin);
        }
        catch (Exception ex)
        {
            await new PromptWindow("Cannot connect securely",
                $"The server's certificate could not be validated by this computer. Install the certificate authority in the operating system trust store, then try again.\n\n{ex.Message}",
                "Close").ShowDialog<string?>(this);
            return false;
        }

        var key = origin.GetLeftPart(UriPartial.Authority);
        if (!_settings.TrustedFingerprints.TryGetValue(key, out var trusted) || trusted != fingerprint)
        {
            var reason = trusted is null ? "This is the first connection to this server." : "The server's certificate has CHANGED since you last confirmed it.";
            var confirmed = await new PromptWindow("Confirm server certificate",
                $"{reason}\n\nCompare this SHA-256 fingerprint with the value shown on the server. Only continue if they match exactly.\n\n{fingerprint}",
                "They match").ShowDialog<string?>(this);
            if (confirmed is null) return false;
            _settings.TrustedFingerprints[key] = fingerprint;
        }

        return true;
    }

    private bool TryGetOrigin(string? text, out Uri? origin) =>
        Uri.TryCreate(text, UriKind.Absolute, out origin) && origin.Scheme == (_secure ? Uri.UriSchemeHttps : Uri.UriSchemeHttp);

    private bool IsServer(Uri? uri) =>
        uri is not null && _origin is not null && uri.Scheme == _origin.Scheme && uri.Authority == _origin.Authority;

    // Same-server navigation proceeds; web links open in the system browser; everything else is blocked.
    private void GuardNavigation(Uri? target, Action block)
    {
        if (target is null || IsServer(target) || target.AbsoluteUri == "about:blank") return;
        block();
        if (target.Scheme is "http" or "https")
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(target);
    }

    private void HandleMainMessage(string? body)
    {
        var message = ParseMessage(body);
        if (message is null) return;
        var key = message.Value.GetProperty("key").GetString();
        if (key is null || !WindowKeyPattern.IsMatch(key)) return;

        switch (message.Value.GetProperty("op").GetString())
        {
            case "open" when TryChildUri(message.Value.GetProperty("url").GetString(), out var uri):
                OpenChild(key, uri!, ClampSize(message.Value, "width", 640), ClampSize(message.Value, "height", 480),
                    message.Value.TryGetProperty("background", out var background) ? background.GetString() : null);
                break;
            case "close" when _children.TryGetValue(key, out var child):
                child.Close();
                break;
        }
    }

    private static JsonElement? ParseMessage(string? body)
    {
        try
        {
            using var document = JsonDocument.Parse(body ?? string.Empty);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int ClampSize(JsonElement message, string name, int fallback) =>
        message.TryGetProperty(name, out var value) && value.TryGetInt32(out var size) ? Math.Clamp(size, 200, 4000) : fallback;

    // Child pages must be one of the known server routes.
    private bool TryChildUri(string? path, out Uri? uri)
    {
        uri = null;
        if (_origin is null || path is null || !path.StartsWith('/') || path.StartsWith("//") ||
            !ChildPathPrefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal))) return false;
        uri = new Uri(_origin, path);
        return IsServer(uri);
    }

    private void OpenChild(string key, Uri uri, int width, int height, string? background = null)
    {
        // NativeWebDialog.Focus is not available in the referenced package version, so a repeat request is ignored.
        if (_children.ContainsKey(key)) return;

        var dialog = new NativeWebDialog { Title = "GreenSwamp Alpaca", CanUserResize = true, Source = uri };
        dialog.EnvironmentRequested += (_, e) => ConfigureEnvironment(e);
        dialog.Resize(width, height);
        dialog.NavigationStarted += (_, e) => GuardNavigation(e.Request, () => e.Cancel = true);
        dialog.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            GuardNavigation(e.Request, () => { });
        };
        dialog.WebMessageReceived += (_, e) => Dispatcher.UIThread.Post(() => HandleChildMessage(dialog, e.Body));
        dialog.Closing += (_, _) =>
        {
            _children.Remove(key);
            NotifyClosed(key);
        };
        _children[key] = dialog;
        dialog.Show(this);
        // TryGetWindow returns null on Linux, where the window keeps the default fill.
        if (background is not null && Color.TryParse(background, out var color) && dialog.TryGetWindow() is { } window)
            window.Background = new SolidColorBrush(color);
    }

    private static void HandleChildMessage(NativeWebDialog dialog, string? body)
    {
        var message = ParseMessage(body);
        if (message is null || !message.Value.TryGetProperty("op", out var op) || op.GetString() != "resize") return;
        var width = ClampSize(message.Value, "width", 640);
        var height = ClampSize(message.Value, "height", 480);
        dialog.Resize(width, height);
    }

    private void NotifyClosed(string key)
    {
        try
        {
            _ = Web.InvokeScript($"chartWindowInterop.onHostClosed({JsonSerializer.Serialize(key, ClientJsonContext.Default.String)})");
        }
        catch (ObjectDisposedException)
        {
            // The main window is closing as well.
        }
    }

    private void CloseChildren()
    {
        foreach (var child in _children.Values.ToArray()) child.Close();
    }
}
