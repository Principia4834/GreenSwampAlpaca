# Avalonia WebView Bridge Interface Control Document

**Status:** Proposed contract; not yet implemented  
**Contract version:** 1  
**Last updated:** 2026-12-03 12:30 (system local time)

## 1. Purpose and scope

This document defines the interface between the existing GreenSwamp Alpaca web application and a future Avalonia desktop client hosting it in WebViews. It covers discovery, child-window management, sizing, failures, disconnect, and explicit server shutdown. It is an implementation target, not a description of currently available APIs.

The existing server remains responsible for Blazor circuits, application state, mount control, and the HTTP endpoints. The desktop client is a separate application: its main Avalonia window and each child window contain a WebView loading the existing server. A WebView is not assumed to be a browser popup or to have `window.opener`.

**Agreed behavior:** closing the Avalonia main window closes its child windows and disconnects its UI. It must not request server shutdown. The user can continue to access the running server separately.

Normative terms **MUST**, **MUST NOT**, and **SHOULD** describe requirements for both implementations. Browser-only operation MUST remain supported without the desktop bridge.

## 2. Parties and boundaries

| Party | Responsibilities |
| --- | --- |
| Web application | Render the existing routes, detect a compatible bridge, send requests, consume responses/events, display failures, and retain browser fallback when no desktop host is present. |
| Desktop host | Establish a trusted WebView context; validate messages and routes; own the window registry, native windows and sizing; deliver responses/events; and close children when the main window closes. |
| Server | Serve the pages and existing `/shutdown` and `/stopped` endpoints; manage Blazor and chart connections. It is not a participant in the native message transport. |

Every interactive WebView has its own document and Blazor circuit. Sharing a server does not make circuit-scoped services or browser profiles the same. The host MUST establish the bridge in each trusted top-level document and preserve the same configured server origin for all child routes.

## 3. Transport, trust and discovery

1. The host MUST make a desktop-host marker and the page-to-host transport available **before application scripts use the bridge**, in every trusted top-level WebView document. The marker is an integration indicator, not an authentication secret. The host MUST ensure its bootstrap is not exposed to untrusted origins, frames or subsequent navigations. If the chosen WebView API cannot enforce this, the host MUST reject those messages using reliable platform-provided sender/origin information; otherwise the bridge MUST remain disabled.
2. The transport is UTF-8 JSON text. Page-to-host messages are delivered through Avalonia `NativeWebView.WebMessageReceived` using its `invokeCSharpAction` helper, subject to confirming behavior on the target WebView version. Host-to-page messages are delivered to the current document's `window.gsDesktopBridge.receive` using `NativeWebView.InvokeScript`; serialize data as JSON and safely encode it as a JavaScript argument, never concatenate untrusted input into executable script.
3. The host identifies the sender by the actual WebView instance and trusted top-level navigation, not by an ID supplied in JSON. It MUST validate the current origin, sender context, route and payload before every operation. Origin means scheme, host and effective port; redirects and navigation away from the trusted origin revoke bridge privileges. Do not authorize by URL prefix alone.
4. After the receiver is installed, the document sends `hello`. The host responds with protocol version, a fresh `documentId`, `windowRole` and supported capabilities. A child WebView's role and key are assigned by the host from its registry, not selected by the page. A new top-level document gets a new identity and repeats the handshake. A delayed response for an old document MUST be discarded.
5. No marker means normal browser mode and existing popup behavior. Marker present but handshake pending, unsupported, timed out or broken means desktop integration failure: show an error and do not silently use `window.open`. Do not infer desktop-host presence solely from a user agent or a URL query parameter.
6. Version 1 requires the capabilities `window.open`, `window.close`, `window.query`, `window.resize`, and `host.shutdown.prepare`. The page MUST disable affected actions with a visible error if a required capability or version is unavailable. Unsupported versions MUST NOT be interpreted as version 1.

The bootstrap and transport mechanics above are a proposed integration contract. They require a prototype to establish document-start injection, source validation and script execution on each selected platform; the presence of the Avalonia APIs alone does not establish that all these security properties are available. Origin and bridge checks are not server authentication: the server-identity and connection requirements in section 11 apply before any remote content is loaded or the bridge is enabled.

## 4. Message envelope

Messages are JSON objects with the following fields. JSON property names and operation names are case-sensitive. Strings are UTF-8, and IDs are opaque random UUID strings. Each document generates a new UUID `requestId` for each request. Request IDs are unique across the host session.

| Field | Type | Requirement |
| --- | --- | --- |
| `version` | integer | Required; `1` for version 1. |
| `kind` | string | Required: `request`, `response`, or `event`. |
| `name` | string | Required operation or event name from this document. |
| `requestId` | string | Required for requests and their responses; absent from events. |
| `documentId` | string | Required after successful handshake; absent from `hello` request. The host assigns it and associates it with the sending WebView/document. |
| `payload` | object | Required; use `{}` where an operation has no fields. |
| `ok` | boolean | Required on responses only. `true` means success; `false` means an error. |
| `error` | object | Required only when `ok` is false: `{ "code": "...", "message": "..." }`. `code` is stable and `message` is diagnostic, not trusted UI markup. |

A response MUST repeat the request's `version`, `name`, and `requestId`. A successful `hello` response includes its newly assigned `documentId`; other responses and events include the current target document's `documentId`. A failed `hello` response may omit `documentId`. Unknown names, missing fields, wrong types, oversized messages and unsupported versions MUST be rejected without performing the operation. Maximum message size is 16 KiB, measured as UTF-8 bytes. Do not include secrets in messages, diagnostic text or logs.

### Handshake example

Page to host:

```json
{"version":1,"kind":"request","name":"hello","requestId":"a0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","payload":{}}
```

Host to the same document:

```json
{"version":1,"kind":"response","name":"hello","requestId":"a0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","documentId":"b0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","ok":true,"payload":{"windowRole":"main","windowKey":null,"capabilities":["window.open","window.close","window.query","window.resize","host.shutdown.prepare"]}}
```

A child receives `windowRole: "child"` and its assigned `windowKey`; a main document receives `windowRole: "main"` and `windowKey: null`.

### Request/response example

```json
{"version":1,"kind":"request","name":"window.open","requestId":"c0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","documentId":"b0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","payload":{"windowKey":"gs-radec-chart-0","path":"/charts/radec/0?type=Polar&label=Mount","width":1200,"height":700}}
```

```json
{"version":1,"kind":"response","name":"window.open","requestId":"c0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","documentId":"b0eebc99-9c0b-4ef8-bb6d-6bb9bd380a11","ok":true,"payload":{"windowKey":"gs-radec-chart-0","result":"created"}}
```

## 5. Operations

All operations below are page-to-host requests; the host sends exactly one response for each accepted request while the document remains alive. For any failed operation, `payload` is `{}` and `error.code` is one of the codes in section 7. A request accepted by the transport is not itself a successful operation.

| Name | Sender | Request `payload` | Successful response `payload` |
| --- | --- | --- | --- |
| `hello` | Any trusted top-level document | `{}` | `windowRole`, `windowKey`, `capabilities` as in section 4. |
| `window.open` | Main only | `windowKey`, `path`, integer `width`, integer `height` | `windowKey`, `result`: `created` or `focused`. |
| `window.close` | Main only | `windowKey` | `windowKey`, `result`: `closed` or `alreadyClosed`. |
| `window.query` | Main only | `windowKey` | `windowKey`, `isOpen`: boolean. |
| `window.resize` | Child only | integer `width`, integer `height` | `width`, `height`: actual resulting content viewport dimensions in CSS pixels, after clamping. |
| `host.shutdown.prepare` | Main only | `{}` | `{ "result": "prepared" }`; all child windows owned by this host session have closed. This operation MUST NOT stop the server. |

### Window registry and navigation

- Keys are case-sensitive strings of 1-128 ASCII letters, digits, hyphens or underscores. The host owns one registry per main-window session, mapping keys to child windows. The current keys are `gs-popout-hand-{device}`, `gs-popout-actions-{device}`, `gs-radec-chart-{device}`, `gs-pulse-chart-{device}` and `gs-telescope-view-{device}`.
- `path` MUST be a root-relative path on the current configured server origin. Version 1 permits only `/popout/hand/{device}`, `/popout/actions/{device}`, `/charts/radec/{device}`, `/charts/pulse/{device}`, and `/telescope-view/{device}`, where `{device}` is a non-negative integer. Chart routes may have the existing `type` and `label` query parameters. Reject fragments, network-path references, absolute URLs, invalid encoding, path traversal, unexpected paths, duplicate query keys and unexpected query fields. Resolve and compare the resulting origin and canonical path before navigating. Apply a practical length limit within the 16 KiB envelope limit.
- A new `window.open` creates an Avalonia window and WebView; bind its key and role before navigation. `created` means the native window was created and navigation initiated, **not** that the page or its Blazor circuit finished loading. The host MUST surface later navigation failures in that window. The application MUST NOT assume a successful response proves the route rendered.
- If the key is already open for the same resolved route, focus the existing window and return `focused` without navigating it. If the key maps to a different route, return `KEY_CONFLICT`; do not navigate or replace it. The host MUST serialize operations per key so rapid repeated opens cannot create duplicates.
- Closing an already-closed key succeeds with `alreadyClosed`. `window.query` reports the host registry at response time. A host-level window close sends `window.closed` to the current main document when possible. A missing or replaced main document is not a reason to keep the child open.
- The current web application's `chartWindowInterop.isOpen` is synchronous; a native query is asynchronous. Implementation MUST either adapt callers to await `window.query` or maintain a documented, reconciled local cache. A cache alone is not authoritative after reload, lost events or reconnection; query the host before decisions requiring authoritative state.

### Sizing

Widths and heights are positive, finite integers in CSS pixels and describe the **content viewport**, not the native outer frame. Version 1 accepts 1-8192 for each requested dimension; the host MUST clamp to platform and visible-work-area constraints and report the resulting viewport size. Existing initial dimensions are preferences, not guarantees. Convert using the actual WebView zoom, device pixel ratio and display scale, accounting for window decoration; do not assume one CSS pixel equals one Avalonia device-independent pixel.

Panel pages measure their content with `ResizeObserver`; they SHOULD coalesce updates and suppress identical measurements. The host MUST restrict `window.resize` to the requesting child, prevent resize feedback loops, and avoid moving the window off-screen. A child cannot resize a sibling or the main window. User resize behavior and minimum/maximum sizes should remain usable. DPI, zoom, multi-monitor moves and clamped sizes require real-device verification.

## 6. Host events and document lifecycle

Events are host-to-page messages without a `requestId`. The host MUST only deliver an event to the current trusted document assigned the matching `documentId`.

| Event `name` | Recipient | `payload` | Meaning |
| --- | --- | --- | --- |
| `window.closed` | Main | `windowKey`, `reason` | A registered child has closed; `reason` is `user`, `requested`, `mainClosing`, or `shutdown`. |
| `host.closing` | Any reachable child | `{}` | Best-effort notification before main-window closure. Cleanup MUST NOT depend on receiving it. |

For `window.close`, `window.closed` MAY arrive before its response. Consumers MUST be idempotent and tolerate either order. The registry MUST be updated before emitting the event. An event is best-effort, not a durable delivery mechanism. Reloading a main document MUST re-handshake and query the registry as needed; it MUST NOT create duplicate windows. Closing a child while the main document is reloading MUST still remove it from the host registry.

Page disposal MUST release pending callback references, observers and timers. A host MUST invalidate pending document-specific responses when that document navigates or disappears. Existing Blazor active-view and circuit cleanup remains server-owned; no desktop message substitutes for a mount motion stop or the existing connection-loss safeguards.

## 7. Errors, timeouts and retry

| Code | Meaning |
| --- | --- |
| `UNSUPPORTED_VERSION` | Protocol version not supported. |
| `NOT_READY` | Host is initializing, closing or not able to accept the operation. |
| `FORBIDDEN` | Origin, role, sender or operation is not authorized. |
| `INVALID_REQUEST` | Invalid envelope, payload, route, key, dimensions or message size. |
| `KEY_CONFLICT` | An existing key identifies a different route. |
| `UNAVAILABLE` | Required host feature is unavailable. |
| `OPERATION_FAILED` | Native operation or window creation failed. |

The page waits up to 5 seconds for `hello` and each operation. On timeout it MUST report an unknown outcome, not claim success or blindly open a browser popup. The page SHOULD reconcile `window.open` or `window.close` with `window.query` after the bridge is available again; query by key before retrying. For a `host.shutdown.prepare` timeout, follow section 8 rather than infer that children closed.

The host MUST keep a bounded deduplication record for at least 30 seconds per live document: a repeated request with the same `requestId` and identical content returns the recorded response or joins the pending operation without repeating it. A reused ID with different content is `INVALID_REQUEST`. The page MUST NOT automatically retry an operation with a new ID after a timeout without reconciling its state. Deduplication is scoped to the current document; a reloaded document uses new IDs and reconciles via query.

Errors presented to people MUST use localized application text appropriate to the failure. Diagnostic detail may be logged safely; do not present native-host failures as browser popup blocking. If a response cannot be delivered because the document has gone away, the host MUST still clean up its registry and resources.

## 8. Close, disconnect and server shutdown

### 8.1 Main Avalonia window closes

1. The host stops accepting new window operations and closes all child windows belonging to that main-window session. It MAY send `host.closing` first, but MUST NOT wait indefinitely for page acknowledgement.
2. The host disposes its WebViews and associated resources; their Blazor connections disconnect. It MUST NOT call `POST /shutdown`, request that the server process stop, or shut down the mount solely because the desktop UI closes.
3. The server remains available to other browser or desktop clients. This contract does not claim that unrelated server configuration, process failures or separate administrative actions cannot stop it.

### 8.2 User confirms the web application's explicit Shutdown action

The existing explicit Shutdown action remains distinct from closing the desktop client. In browser mode retain the existing confirmation, child-window cleanup, broadcast and POST behavior.

In desktop mode, after the existing confirmation:

1. The page requests `host.shutdown.prepare`; the host rejects further child opens and closes this session's native children. It MUST NOT itself send the shutdown POST.
2. On `prepared`, the page performs the existing shutdown broadcast and submits **one** `POST /shutdown` from the main document. The server's existing response is a static stopped page; the server schedules its own termination. Do not close the main WebView before its form submission can occur.
3. If prepare fails or times out, show a localized error and do not automatically submit the POST. The user may retry the explicit action; reconcile child state first. If POST delivery or its outcome is uncertain, report the uncertainty and do not automatically retry it. A lost response does not prove that the server is still running.
4. The intended initial desktop behavior is to leave the main window open showing the server's stopped response. This is a proposed UX choice, not a requirement implied by closing the main window; the future host must still handle a failed navigation or an unavailable server visibly. No automatic server restart is part of this contract.

Other app tabs currently receive a `BroadcastChannel` message and either close or navigate to `/stopped`. Browser storage/profile isolation may prevent other WebViews or desktop sessions receiving it. Therefore the desktop host MUST close its own registered children directly and MUST NOT assume the broadcast coordinates other host processes. Cross-session shutdown propagation beyond the existing server disconnect/reconnect behavior requires separate design and testing.

### 8.3 Server lost or restarted without a shutdown request

A disconnected circuit, WebView navigation error, process crash or network interruption is **not** permission to submit `/shutdown`. Preserve the existing reconnect/error UI where possible, surface the unavailable state, and re-establish the bridge for any newly loaded document. The host's child registry remains authoritative for windows it still owns. Normal server-side connection-loss safety handling must continue to apply.

## 9. Compatibility and implementation touchpoints

The current application uses `chartWindowInterop.open` for panel, chart and 3D windows; it uses `window.open`, stores `Window` objects and polls for closure. Panel pages invoke `closeWithOpener` and `fitToContent`; `gsShutdown.begin` directly closes tracked browser windows and posts to `/shutdown`. These functions require host-aware alternatives, while their browser paths remain intact. Relevant sources:

- `GreenSwamp.Alpaca.Server\wwwroot\js\chartWindowInterop.js`
- `GreenSwamp.Alpaca.Server\wwwroot\js\gsShutdown.js`
- `GreenSwamp.Alpaca.Server\Components\PopOutButton.razor`
- `GreenSwamp.Alpaca.Server\Components\PopOutShell.razor`
- `GreenSwamp.Alpaca.Server\Components\MountInfo.razor.cs`
- `GreenSwamp.Alpaca.Server\Pages\_Layout.cshtml`
- `GreenSwamp.Alpaca.Server\Program.cs`, for existing `/shutdown`, `/stopped` and service registrations

The current codebase also contains `CircuitHandlerService`, whose implementation stops the host when its tracked circuit count reaches zero. A source search during preparation found no registration of that handler in the server project; this is not a runtime proof. Before delivery, verify the deployed configuration and any indirect registration do not violate section 8.1. The currently registered `CircuitConnectionWatch` is for releasing held motion on connection loss and must not be bypassed.

The host bridge is separate from application authentication and does not change it. Determine profile/cookie sharing and deployment prerequisites in the desktop design. Charts use additional SignalR connections; a native window having opened does not imply chart data is connected. The 3D page requires WebGL and must be tested with the chosen WebView and graphics environment.

## 10. Acceptance criteria

1. An ordinary browser with no marker preserves existing popup, focus, sizing and shutdown behavior. A marked but unsupported/unresponsive host produces an error, never a silent browser-popup fallback.
2. Every existing panel, chart and 3D route opens in an Avalonia-owned window. A repeated open for the same key and route focuses the same window; an incompatible route yields `KEY_CONFLICT`. Separate device keys stay independent.
3. Closing a child updates registry and callbacks; close/reopen, main-page reload, event-before-response, timeout, lost event and concurrent open are handled without duplicates or stale authoritative state.
4. Panel sizing follows content, zoom and DPI and respects the visible work area; it does not enter a resize loop. Chart and 3D resizing remain usable.
5. Closing the main Avalonia window closes its children and disconnects the UI; with no separate shutdown action the server remains reachable, including when it was the last UI client.
6. Confirming explicit Shutdown prepares native children and submits the existing POST once; cancel, prepare failure, timeout, uncertain POST outcome and disconnected server do not cause an unintended or repeated POST.
7. Reject malformed, oversized, untrusted-origin, frame, unsupported-version and unauthorized-role messages; never expose the bridge to external pages. Test navigation and delayed messages as well as initial load.
8. Test hand-controller motion release on window closure, focus loss and connection loss, and gamepad behavior. Test chart live data, 3D WebGL, chart export, settings/profile sharing, and server restart in the actual target WebView.
9. Meet the spoofing and connection tests in section 11.7 before enabling the desktop bridge in a supported release.

## 11. Server impersonation and WebView security

### 11.1 Threat and limits of origin checks

A hostile server, DNS or proxy substitution, network attacker, or unrelated local process binding an expected port could present a malicious page at the address the client expects. An origin check compares the URL's scheme, host and port; it does **not** prove which process or server supplied the page. A page controlled by that attacker can imitate the bridge handshake and issue bridge requests if it is mistakenly trusted. Even with the bridge disabled, loading the page can present a deceptive UI, execute web scripts in the WebView, or attempt to steal credentials. The marker, `documentId`, route allowlist and message validation are not server authentication.

The risk is not limited to remote connections. Loopback HTTP avoids ordinary off-machine network interception but does not authenticate the process on that port. A locally privileged attacker, compromised operating system, trusted server that has been compromised, or arbitrary script running in an otherwise legitimate origin can still defeat the protection discussed here. This ICD does not claim to secure a compromised server or endpoint.

### 11.2 Connection and identity policy

The recommended production baseline is an explicitly enrolled HTTPS server origin whose TLS identity the actual WebView validates. The approved origin MUST be configured in the native client, not supplied by a webpage or an unverified discovery response. HTTPS MUST use a valid certificate for that hostname, chain to an appropriate trusted public or managed private CA, and pass normal certificate validity and hostname checks. Use current platform TLS defaults: TLS 1.3 preferred, TLS 1.2 where needed; reject obsolete protocols. A private CA or certificate is trustworthy only after secure provisioning; its mere use does not establish the right server identity.

- Apply the same authenticated-origin policy to the main document and every child WebView, navigation, redirect, application script and asset, and Blazor/SignalR WebSocket connection. Restrict additional origins to an explicit reviewed allowlist; block HTTPS-to-HTTP downgrade and mixed active content. A redirect to a different origin MUST NOT inherit bridge access. Where the app relies on a content delivery origin or service worker, its content and update path require equivalent integrity and trust review; otherwise block them.
- The host MUST enforce this policy before loading network content and throughout the lifetime of the **actual WebView traffic**, not just for a separate native HTTP probe. A preliminary check followed by an independently resolved WebView request is vulnerable to substitution or a different TLS connection. If the selected WebView cannot provide the necessary enforcement, fail closed and use a verified supported integration rather than claiming the check is effective. Clear or isolate stale WebView profile state, caches and service workers when trust is changed; disabling the bridge alone does not stop cached hostile scripts from affecting the web UI.
- Invalid, expired, wrong-host, untrusted or otherwise failing certificates MUST block navigation and the bridge. Do not silently bypass certificate errors, downgrade to HTTP, or provide an unsafe continue button. Show a native, locally supplied error explaining that the server identity could not be verified and provide an out-of-band recovery process. Never render an unverified server's error page as the trusted application.
- Standard CA and hostname validation authenticates the enrolled hostname under the configured trust store; it does not necessarily distinguish the intended server from an attacker possessing another valid certificate for that hostname or a malicious trusted CA. **Certificate or public-key pinning is not part of this deployment.** The client relies on secure CA enrollment, the applicable trust store and normal certificate and hostname validation, with this residual risk acknowledged. The WebView2 certificate-error event is documented for certificates it cannot verify; it does not itself enforce rejection of a valid but unexpected certificate.
- Localhost is not automatically trusted. For production desktop use, prefer an authenticated HTTPS loopback endpoint with an appropriately trusted identity and the same connection checks, or another separately designed and verified authenticated local transport that actually carries the WebView content. A development-only HTTP mode may be considered only as an explicit insecure opt-in, with a persistent warning and native bridge disabled; it does not establish a trusted application UI and MUST NOT be presented as protected mount control. Do not apply this exception to LAN or remote HTTP.

The current `Program.cs` default constructs an `http://` listener, binding either `localhost` or `*` based on the saved remote-access setting; a supplied `--urls` can alter that binding. Therefore the proposed authenticated desktop mode is **not currently established** by the default listener. It requires a verified HTTPS endpoint or a trusted TLS-terminating reverse proxy, configured certificate and client enrollment. Secure any proxy-to-server hop too, or constrain it to a protected local boundary; a proxy must not be a way to serve attacker-replaced content. Assess impacts on ASCOM/Alpaca discovery, HTTP clients and existing browser access before changing listeners; an additional secure UI endpoint may be preferable to silently replacing the protocol endpoint. Verify the chart server-side SignalR client connections as well as the WebView connection under the selected certificate and proxy configuration.

### 11.3 Enrollment, key changes and recovery

Enrollment is a native-host operation, not a page-driven handshake. An administrator or user MUST provision the expected HTTPS origin and trust material through an authenticated, independent channel, such as a managed configuration or an in-person verified public-key fingerprint. An automatically discovered URL, page-provided fingerprint, or first-use prompt with an unverified fingerprint is not authentication against an active attacker. The user must have a way to check the identity out of band before accepting it. Store enrolled trust configuration with OS access controls; only an authorized administrator or user may change it.

The deployment uses a private CA rather than certificate or public-key pinning. Verifying a CA fingerprint during initial enrollment authenticates the trust anchor; it does not mean the client pins each leaf certificate. CA replacement, compromise or loss MUST trigger explicit authenticated re-enrollment; do not silently trust a replacement CA. Server leaf certificates may be renewed under the existing trusted CA while normal certificate-chain, validity and hostname checks continue to apply. See section 12 for lifecycle requirements.

### 11.4 Shared secrets and authentication roles

A shared secret configured on the server can help **authenticate the client to the server** over an already authenticated TLS connection, but that is a different question from authenticating the server to the client. A password, API key, bearer token, shared marker or JavaScript-delivered secret alone does not protect an unencrypted or attacker-controlled page; a fake server can capture or relay it. A native challenge-response proof of server knowledge is also insufficient if checked on a separate connection: an attacker can relay a challenge to the real server while supplying different WebView content. Do not invent a custom HMAC handshake as a substitute for authenticated transport and binding to the actual content connection.

If client authentication is required, select an established, reviewed mechanism such as normal application authentication, or mutual TLS where supported and operationally appropriate. Mutual TLS authenticates the client **and** uses server TLS authentication; it does not replace bridge authorization. Do not expose native credentials, private keys or shared secrets to JavaScript, URLs, logs or page-controlled storage. Use per-installation or per-user credentials where practical, OS-protected client storage and server-side secret storage/access controls, strong random provisioning, rotation and revocation. Never commit secrets, embed a universal secret in a distributed client, or hard-code them in the web app. Rate-limit and audit authentication failures without logging secrets. A non-secret bridge handshake or proof of client login MUST NOT be treated as evidence that the remote page is authentic.

### 11.5 Restrict what trusted pages can do

Authentication of the server is necessary but not sufficient: an XSS flaw, compromised same-origin script or compromised server can send allowed bridge messages. Keep the bridge limited to the exact operations in section 5, validate actual sender frame and origin for each message, enforce role and route allowlists, and revoke authorization on navigation. Do not add a generic native-method invocation, shell execution, arbitrary file access, unrestricted URL loading or generic download target. Validate and safely encode messages sent in either direction. A web message MUST NOT itself be considered proof of a genuine user gesture or user consent.

The existing web Shutdown action is a server-side operation: a malicious same-origin page may bypass the bridge and attempt `POST /shutdown` directly. Bridge restrictions do not protect that endpoint or other mount-control APIs. Server-side authentication, authorization, CSRF/origin defenses and any required native user confirmation are separate design decisions and must be reviewed and verified independently. Avoid implying that client authentication alone grants authorization to shut down or control a mount.

Prefer same-origin, self-hosted application scripts and assets; apply a tested restrictive Content Security Policy and protect against injection, including script, frame and connection sources, without breaking the Blazor, chart or 3D requirements. CSP and integrity controls are defense in depth, not a remedy for a hostile server that controls the entire response. Use a standard-privilege native process, isolate external navigation from the bridged WebView, and avoid sending sensitive data into a document after navigation. Browser profiles, cookies and storage should be isolated appropriately between unrelated servers and cleared or invalidated when the server trust relationship changes.

### 11.6 Decisions and implementation feasibility

These security requirements are proposed for implementation and must be validated on the actual Avalonia/WebView versions and supported platforms. Before implementation, decide the supported local and remote deployment modes; ownership and installation of certificates; client authentication requirements; and the user experience for enrollment and certificate renewal. Certificate or public-key pinning is not selected. Confirm reliable main-frame sender validation, document-start bootstrap, navigation restrictions and WebSocket/asset coverage on Windows WebView2 and any other target engine. Where an engine cannot enforce a requirement, it MUST NOT be represented as a supported secure configuration.

### 11.7 Security acceptance tests

- Reject an untrusted CA, expired certificate, hostname mismatch and HTTPS-to-HTTP redirect for both main and child windows; no remote content or bridge is exposed as trusted. Verify a known-valid certificate for the **wrong enrolled hostname** also fails.
- Verify private-CA enrollment and explicit replacement, leaf renewal under the trusted CA, removal and failure recovery. Test the actual WebView, assets and reconnects, not merely a separate HTTP client. Since pinning is not used, document and test the behavior of another applicable trusted CA issuing for the same hostname rather than claiming it will be rejected.
- Attempt DNS changes, connection switching after preflight, a substituted loopback HTTP listener, hostile redirects, mixed-content script loads and WebSocket downgrade. Confirm that insecure endpoints cannot be treated as authenticated, that no credentials are disclosed, and that failures are visible in native UI.
- Test an untrusted iframe, top-level navigation, stale document messages and attempts to open disallowed routes or invoke unsupported operations. Test the chosen engine's sender-identification and injection restrictions rather than relying on claimed IDs.
- Test a replayed or relayed secret/challenge against the design; verify that no page-provided secret, handshake marker or successful client login makes a substituted server trusted. Verify secret rotation and revocation if client credentials are used.
- Test shutdown and mount endpoints separately for authentication, authorization and cross-origin request protection; test a malicious script in the trusted origin to establish the remaining limits of the bridge and server-side controls.

## 12. Deployment: per-installation private CA

### 12.1 Selected model and scope

The selected model is **option 2: a unique private certificate authority (CA) for each server installation**. The server presents an HTTPS leaf certificate issued by that CA, and each desktop client explicitly enrolls its public trust anchor. Certificate/public-key pinning is not used. Verification of a CA fingerprint during enrollment authenticates the public CA certificate being installed; it does not pin the server leaf certificate. The client relies on the applicable trust store and ordinary TLS chain, validity and hostname verification, including the residual trusted-CA risks in section 11.

This section is a proposed design, not existing functionality. The current workflow packages the server as Windows MSI, Linux DEB and macOS DMG, including Linux ARM and ARM64; the future Avalonia client is a separate application and will need its own packages. The current server defaults to HTTP. No existing package, certificate provisioning, authenticated HTTPS endpoint, client wizard or trust-store integration is claimed to implement this section today.

### 12.2 Responsibility and artifact boundary

| Party | Required responsibility | MUST NOT |
| --- | --- | --- |
| GitHub Actions / release pipeline | Build and test server and future client packages; sign or notarize releases where configured; distribute setup components and guidance. | Generate or distribute production customer CA keys, server keys, per-customer client credentials or a universal shared CA. |
| Server package and first-run setup | Install the server and provisioning tools; create and preserve a unique installation identity; configure HTTPS and expose an authenticated enrollment procedure. | Put keys in the package, silently replace an existing CA, or expose the CA signing key to clients. |
| Desktop client package and first-run wizard | Install the client and needed prerequisites; guide server selection, independent CA verification, explicit trust approval and HTTPS connection. | Trust discovered content automatically, bypass TLS errors or silently install a broad trust anchor. |
| User / administrator | Control the server hostname and trust enrollment; independently verify the CA fingerprint; approve applicable trust-store changes; manage backups and recovery. | Treat a fingerprint obtained only from the same unverified server connection as proof of identity. |

### 12.3 Server package and provisioning requirements

1. **Package scope.** The Linux ARM/ARM64 DEB MUST install the server and the chosen supported TLS/provisioning components, document dependencies, and prepare protected persistent state. The Windows MSI and macOS server DMG MUST provide equivalent functionality for supported server platforms, using platform-appropriate setup and permissions. A macOS DMG is a distribution image, not inherently an installer with automatic setup hooks; an explicit signed first-run setup helper or other supported flow may be required.
2. **Generate on the target, once.** On installation or an explicitly designed first-run/setup operation, generate a unique CA and TLS server key using a cryptographically secure platform RNG. Never generate them in CI, ship them in a generic image or package, or reuse them across customers. Provisioning MUST be idempotent and safe under concurrent starts; an existing CA MUST NOT be overwritten on ordinary upgrade, repair or restart. If state is missing, partial or corrupt after initialization, stop secure startup and surface recovery steps rather than silently create a replacement. A clean first installation and recovery must be distinguishable.
3. **Storage and privilege.** Store CA private key, server private key and related state outside replaceable application directories, with least-privilege ownership and OS access controls. The TLS listener needs access to its leaf private key, not unrestricted access to the CA root signing key. Prefer an offline or otherwise protected CA root and a constrained issuer where practical; issuance and renewal need an explicit, implementable privileged workflow. If automatic renewal requires an online CA key, document the residual compromise risk. Never export private keys to clients, logs, the browser, release artifacts or unprotected backups.
4. **Endpoint.** Configure an HTTPS listener or bundled and supported reverse proxy with the CA-issued server certificate and the intended hostname or IP in the certificate's subject alternative names. Establish a stable resolvable name, appropriate bind addresses, firewall policy, sane validity periods and reliable system time. An IP address can be used only when it is included as an IP subject alternative name; hostname and IP are not interchangeable. Do not load credentials or application pages until the actual WebView TLS connection validates.
5. **Compatibility and backend.** The existing HTTP default and Alpaca protocol/discovery must be assessed before changing listeners. If an HTTPS UI proxy forwards to HTTP, protect the backend with a local-only bind or another verified boundary; document and test whether existing Alpaca clients require a separate endpoint. Do not claim HTTPS alone secures a separately reachable HTTP control API. The proxy must support the application's WebSocket and chart connections and, if used, its deployment, updates, service lifecycle and configuration become part of the server package responsibilities.
6. **Enrollment material.** Provide an administrative local-console or otherwise authenticated way to display/export only the public CA certificate, full SHA-256 certificate fingerprint, exact HTTPS URL and installation identity. For a headless RPi, an authenticated administrative session or physical access is a possible independent channel. The output must let the user compare the full fingerprint; a QR code may transfer it from a trusted display. A download over unauthenticated HTTP is only a candidate, not an independently verified identity.
7. **Lifecycle.** Preserve identity across updates and ordinary reinstalls. Define explicit leaf renewal, hostname/address changes, CA expiry, backup/restore, authorized reset and compromise recovery, including old-trust removal and client re-enrollment for a CA change. Backups containing private keys require encryption and access controls. Cloned images or restored backups containing the same CA create the same identity: provide an explicit, documented migration versus new-installation reset procedure; do not silently clone or regenerate keys. Uninstall/purge must clearly state whether state and keys are preserved or deleted and how trust is removed from clients.
8. **Failure behavior.** Missing keys, invalid certificates, failed renewal or uncertain provisioning MUST yield actionable native/local diagnostics and fail closed for the secure UI; no silent HTTP fallback, regenerated identity or certificate-error bypass. Noninteractive package operations MUST not require an interactive prompt; offer a separate setup/recovery step where needed.

### 12.4 Client installer and enrollment requirements

1. **Packages.** Provide distinct Avalonia client MSI, DEB and signed/notarized macOS application/DMG as supported, separate from the server packages. Package the first-run wizard, appropriate WebView runtime/dependency checks, documentation and any optional privileged trust helper. A DMG copy-to-Applications flow must not be assumed to run installation scripts. Package and platform choices are subject to prototype verification.
2. **Select and verify.** Discover or enter a server address as an untrusted candidate. Retrieve only the candidate public CA certificate and calculate its SHA-256 fingerprint. The native wizard MUST ask the user to compare the **full** fingerprint with one obtained from the server's independent trusted channel; a page or QR code obtained only through the untrusted connection is insufficient. No credentials, native bridge or trusted application page are enabled before verification and trust installation succeed. Show the proposed server name, CA identity and trust scope.
3. **Consent and scope.** Explain that installing a root may affect other applications and domains, and request explicit user/admin consent using the actual OS mechanism. Use the narrowest supported trust scope that the selected WebView genuinely honors; do not assume a user-only or app-only store works on every platform. Windows WebView2, macOS WKWebView and Linux WebKit backends require independent validation. On macOS, manual trust may require a separate Keychain action; Linux system-store changes generally require administrator privileges. If narrowly scoped trust is not feasible, disclose broader trust and offer cancel; never silently install a system-wide root or claim trust is application-only.
4. **Connect and operate.** After enrollment, validate the actual WebView TLS connection, chain, name and validity for main and child windows and all relevant assets and connections as required by section 11. The hostname entered in the approved origin must match the certificate and resolve on the user's network. Client/server authentication and mount authorization remain separate requirements. Bridge use MUST remain disabled and a native error shown on failure; no warning bypass or HTTP downgrade.
5. **Manage trust.** Provide an explicit view of enrolled server identities and a documented re-enrollment/removal procedure. Do not silently replace a trusted CA. Uninstall MUST explain whether it removes trust; remove an OS trust anchor only with explicit consent and only when ownership and other uses are established. Handle multiple clients and multiple enrolled RPi servers independently, and warn that a machine-wide CA may remain trusted by other applications.

### 12.5 GitHub Actions secrets and release responsibilities

- **Release signing, not installation identity.** GitHub Actions secrets MAY hold credentials required to sign/notarize packages or authenticate to a release/signing service. The existing macOS release job already references Apple signing identity, certificate and password secrets; their existence does not imply anything about TLS identity. A future Windows signing service or platform-specific distribution may require its own credentials. Package-signing identity authenticates the publisher/artifact; it does not authenticate a user's RPi or replace its private CA.
- **No customer CA in GitHub.** Production RPi CA and TLS private keys, installation-specific user credentials and universal shared passwords MUST NOT be generated or stored in GitHub secrets, checked into the repository, passed through CI logs, or embedded in artifacts. A GitHub secret is available to authorized workflows; it is not a secure means of distributing the same secret to all installations. The RPi generates its own identity locally.
- **Scope and protection.** Use protected release environments and required reviewers where available, restrict branch/tag access, and grant each job and `GITHUB_TOKEN` only necessary permissions. Expose secrets only to the minimal trusted signing/notarization steps. Do not run untrusted pull-request code or consume untrusted artifacts in a secret-bearing release job; be cautious with privileged triggers such as `pull_request_target` and `workflow_run`. Fork and Dependabot workflows have restricted secret availability: keep ordinary validation separate from protected release signing and fail release jobs explicitly if required secrets are unavailable.
- **Handling.** Prefer short-lived credentials or OIDC for supported external services. Avoid printing secrets or placing them in process arguments, caches, uploaded artifacts or logs; masking is not guaranteed. Protect temporary signing files/keychains, clean them up in success and failure paths, use isolated runners, audit access and rotate/revoke compromised credentials. Pin and review third-party actions and dependencies; verify signatures and release artifacts. Prefer signing services or hardware-backed keys over exporting long-lived signing keys where operationally available.
- **Testing.** CI MAY generate disposable test-only CAs and keys locally within an isolated test job to exercise provisioning and validation. They MUST be clearly marked test-only, never used for deployed installations, and not uploaded as public artifacts or retained in caches. Test logs and diagnostics must not leak private keys. No real user enrollment material is required for CI.

See [GitHub: using secrets](https://docs.github.com/en/actions/how-tos/write-workflows/choose-what-workflows-do/use-secrets) and [GitHub: secure use reference](https://docs.github.com/en/actions/reference/security/secure-use).

### 12.6 Deployment acceptance and unresolved choices

- Test two clean installations produce distinct CAs and server keys; an upgrade, repair, restart and permitted backup restore preserve the expected identity. Simulate partial initialization, CA/key loss, explicit reset, intentional migration and cloned images; none may silently create or share an identity.
- Verify end-to-end enrollment with an independent fingerprint channel, explicit consent, wrong fingerprint, cancellation and authorization failure. Confirm the actual native WebView rejects unknown, expired and wrong-name certificates and has no bypass or HTTP fallback.
- Exercise leaf renewal, hostname change, CA replacement, trust removal, multiple clients, uninstall/reinstall, offline operation after enrollment, incorrect clock and inaccessible protected key. Document what happens to existing server and client connections during renewal.
- Verify HTTPS, WebSockets and chart connections through the selected endpoint; test direct HTTP backend exposure and existing ASCOM/Alpaca compatibility. Run a real Windows, macOS and Linux/RPi install and upgrade matrix, including headless and noninteractive flows.
- Before implementation choose direct Kestrel HTTPS versus a supported bundled proxy, CA/issuer key custody and renewal mechanics, server naming and discovery, least-broad trust strategy for each actual WebView engine, backup/reset UX, and separate API authentication/authorization. These are engineering decisions to validate, not established capabilities.

## 13. References

- [Avalonia: embedding web content](https://docs.avaloniaui.net/docs/app-development/embedding-web-content)
- [Avalonia: NativeWebView](https://docs.avaloniaui.net/controls/web/nativewebview)
- [Microsoft: Blazor hosting models and circuits](https://learn.microsoft.com/en-us/aspnet/core/blazor/hosting-models)
- [Microsoft: develop secure WebView2 apps](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)
- [Microsoft: WebView2 certificate error event](https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/win32/icorewebview2_14)
- [OWASP: Transport Layer Security Cheat Sheet](https://cheatsheetseries.owasp.org/cheatsheets/Transport_Layer_Security_Cheat_Sheet.html)
- [Apple: certificate management](https://support.apple.com/en-us/guide/deployment/depb5eff8914/web)
- [Debian: update-ca-certificates](https://manpages.debian.org/update-ca-certificates.8.html)
