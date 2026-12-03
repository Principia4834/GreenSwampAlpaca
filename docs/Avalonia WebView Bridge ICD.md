# Avalonia WebView Bridge Interface Control Document

**Status:** Proposed contract; not yet implemented  
**Contract version:** 1  
**Last updated:** 2026-12-03 11:51 (system local time)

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

The bootstrap and transport mechanics above are a proposed integration contract. They require a prototype to establish document-start injection, source validation and script execution on each selected platform; the presence of the Avalonia APIs alone does not establish that all these security properties are available.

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

## 11. References

- [Avalonia: embedding web content](https://docs.avaloniaui.net/docs/app-development/embedding-web-content)
- [Avalonia: NativeWebView](https://docs.avaloniaui.net/controls/web/nativewebview)
- [Microsoft: Blazor hosting models and circuits](https://learn.microsoft.com/en-us/aspnet/core/blazor/hosting-models)
- [Microsoft: develop secure WebView2 apps](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security)
