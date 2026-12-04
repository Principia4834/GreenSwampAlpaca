# Avalonia WebView Bridge Interface Control Document

**Status:** Implemented (branch `ClientAppSupportV2`)
**Contract version:** 2
**Last updated:** 2026-12-04 09:27

## 1. Purpose and scope

This document describes the interface between the GreenSwamp Alpaca server's Blazor UI and the `GreenSwamp.Alpaca.Desktop` Avalonia client, which hosts that UI in a web view. It covers the HTTPS and trust model, the page-to-host message bridge, child windows, sizing, and shutdown.

It replaces contract version 1, which was over-engineered and is withdrawn. Design goals for version 2:

- As simple as possible while remaining reasonably secure for a home network.
- Cross-platform (Windows, Linux including Raspberry Pi, macOS) using shared Avalonia APIs, with no platform-specific code paths.
- Browser-only operation is unchanged. The bridge is inert when `window.invokeCSharpAction` is absent.

Non-goals: defence against a hostile local network or a compromised client machine.

## 2. Components

| Party | Responsibility |
| --- | --- |
| Server | Serves the Blazor UI. Optionally listens on HTTPS with a PKCS#12 certificate. Unchanged otherwise. |
| Web page (`chartWindowInterop.js`) | Detects the desktop host and sends `open`, `close` and `resize` messages. Receives close notifications. |
| Desktop client | Main window with one `NativeWebView`. Each child window is a `NativeWebDialog`. Enforces the navigation guard and message validation. |

## 3. Transport security

### 3.1 Server HTTPS

Configuration section `DesktopHttps` (`DesktopHttpsSettings.cs`), applied before the app is built:

| Key | Meaning |
| --- | --- |
| `Enabled` | `true` adds the HTTPS listener alongside the existing HTTP URLs. Default off. |
| `Url` | HTTPS listen URL, for example `https://localhost:5443`. |
| `CertificatePath` | PKCS#12 file. It must contain a private key and must not be expired. |
| `CertificatePassword` | Password for the file. |

A bad or missing certificate fails start-up with a clear error. Environment variables use the `DesktopHttps__Key` form.

### 3.2 Trust model

1. The user installs the server's CA (or certificate) in the operating-system trust store once.
2. The client connects with a plain `HttpClient` that must validate against that store. An untrusted certificate is a hard failure.
3. On first use of a server origin, the client shows the leaf certificate's SHA-256 fingerprint. The user compares it out of band with the value shown on the server and confirms.
4. The confirmed fingerprint is saved per origin. Later runs proceed without a prompt while the fingerprint is unchanged.
5. If the fingerprint changes, the client prompts again, stating that the certificate has changed. Declining closes the client.

The web view APIs (`NativeWebView`, `NativeWebDialog`) expose no certificate-error hook, document-start script hook or message origin. This is why trust relies on the OS store and the pre-flight probe. The client only accepts `https` server URLs.

### 3.3 Client settings

File: `%APPDATA%\GreenSwampAlpacaClient\client.json` (the platform's application-data folder elsewhere).

| Field | Meaning |
| --- | --- |
| `ServerUrl` | Last server URL used. |
| `TrustedFingerprints` | Origin to confirmed SHA-256 fingerprint (colon-separated hex). |

Server URL precedence: first command-line argument, then the saved value, then a prompt.

## 4. Navigation guard

Applied to the main window and to every child window:

- Same-origin navigation proceeds.
- Other `http` and `https` links are cancelled and opened in the system browser.
- Everything else is blocked.
- `NewWindowRequested` is always marked handled. The target goes through the same rules.

## 5. Bridge messages

The page sends one JSON string per message through `window.invokeCSharpAction`. Messages are untrusted input and are validated by the client. Invalid or unknown messages are ignored silently.

### 5.1 Main page to client

| `op` | Fields | Client action |
| --- | --- | --- |
| `open` | `url`, `key`, `width`, `height`, `background` | Opens a child window if `key` is not already open. A repeat for an open key is ignored. |
| `close` | `key` | Closes that child window if open. |

Validation:

- `key` must match `^[A-Za-z0-9_-]{1,128}$`.
- `url` must be a path starting with `/popout/`, `/charts/` or `/telescope-view/`, resolve to the server origin, and must not start with `//`.
- `width` and `height` are integers clamped to 200-4000. Defaults are 640 and 480.
- `background` is a CSS colour string. It is applied to the child window through `TryGetWindow()` where the platform exposes that window. On Linux there is no window object and the default fill remains.

### 5.2 Child page to client

| `op` | Fields | Client action |
| --- | --- | --- |
| `resize` | `width`, `height` | Resizes the child window with `NativeWebDialog.Resize`. Same clamping as above. |

### 5.3 Client to main page

When a child window closes, the client calls `chartWindowInterop.onHostClosed(key)` on the main page. The page marks its stand-in window closed and invokes the Blazor `OnChartWindowClosed` callback.

## 6. Child window sizing

Window size is set before the window is shown, then corrected once by the page.

1. **Opening size (desktop host only).** `PopOutButton` passes `MeasureId` and `MeasureExtraHeight` to `chartWindowInterop.open`. If the element exists and has a non-zero size, the width sent is its width plus 16 px of pop-out padding. The height is its height plus `MeasureExtraHeight`. Otherwise the fixed `Width` and `Height` are used. Measuring the on-screen panel keeps the size correct under any UI zoom.
2. **Fit (all pop-outs).** `PopOutShell` calls `chartWindowInterop.fitToContent("gs-popout-content")` after first render. A `ResizeObserver` posts `resize` with the content size whenever it changes. In a browser it calls `window.resizeTo` instead.

Current measured panels:

| Pop-out | Measure id | Extra height |
| --- | --- | --- |
| GoTo & Slew (`/popout/actions/{n}`) | `gs-measure-goto-{n}` | 49 px |
| Hand controller (`/popout/hand/{n}`) | `gs-measure-hand-{n}` | 0 |

Chart and 3D pop-outs use their fixed sizes.

Known limitation: the opening size should not be smaller than the content. A window that opens too small and is then resized larger can show clipped content, because the embedded web view did not follow the window growing in testing. Opening at or above the content size and shrinking works reliably.

Known limitation: a brief blank (white or background-coloured) window shows before the page renders, because the dialog is created only when shown.

## 7. Window lifecycle and shutdown

- Child windows are owned by the main window (`Show(owner)`), centred on it.
- Closing a child removes it from the registry and notifies the main page (section 5.3).
- Closing the main window closes all child windows. It does not shut the server down. The Blazor UI circuit disconnects, and the server keeps running.
- Explicit server shutdown is unchanged. The existing `gsShutdown.js` flow closes the child stand-ins (which post `close`), then calls the server `/shutdown` endpoint.
- Server-side `JSDisconnectedException` entries in the log after a shutdown are expected.

## 8. Platform notes

- Windows: `app.manifest` declares Windows 10 support. This is required for embedded native controls.
- The WebView2 runtime is required on Windows. Its teardown message `Failed to unregister class Chrome_WidgetWin_0` is harmless.
- `NativeWebDialog.Focus` and `DefaultBackground` are not available in the package versions tested, so a repeat `open` is ignored and the background is set through `TryGetWindow()`.

## 9. Residual risks (accepted)

- Anything able to present a certificate trusted by the OS store could impersonate the server. The first-use fingerprint check mitigates this.
- The web view API provides no message origin, so the client trusts messages from pages loaded from the confirmed server origin and validates their contents.
- Other software on the LAN can reach the server's existing HTTP endpoints, as before this feature.
