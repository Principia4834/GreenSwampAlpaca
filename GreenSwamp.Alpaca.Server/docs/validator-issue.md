# Settings Validator: Issue Report and Fix Brief

**2026-11-29 18:05**

Hand-off document for a fresh model session. Findings come from reading the code; nothing here has been run or tested. Verify each point before acting on it.

## 1. Summary

The "settings validator" and its UI (Check Settings page) are ineffective:

- It validates **file structure for device 0 only**, never setting values.
- Nothing is repaired automatically, although the UI and logs say it can be.
- Nothing is enforced on Save.
- Startup messages direct users to a page that cannot repair anything.

Andy's current expectation is that the **validator UI will be removed completely**. The user guide will drop all references to it. Decide with Andy whether to (A) remove it entirely or (B) make it effective. Section 6 lists both options.

## 2. Where the code lives

| Area | Location |
|---|---|
| Validation methods | `GreenSwamp.Alpaca.Settings\Services\VersionedSettingsService.cs`: `ValidateDeviceSettings(int)` at ~L666, `ValidateAlpacaDevices()` at ~L773 |
| Interface | `GreenSwamp.Alpaca.Settings\Services\IVersionedSettingsService.cs` L87, L90 |
| Result models | `GreenSwamp.Alpaca.Settings\Models\ValidationResult.cs` (`ValidationError.IsAutoRepairable` at L102) |
| Check Settings page | `GreenSwamp.Alpaca.Server\Pages\SettingsHealthCheck.razor`, routes `/check-settings` and `/settings-health`; validates at ~L291-298 |
| Unused component | `GreenSwamp.Alpaca.Server\Components\SettingsHealthStatus.razor` (no other file references it; same `ValidateDeviceSettings(0)` call at ~L165) |
| Navigation entry | `GreenSwamp.Alpaca.Server\Shared\NavMenu.razor` L35 (`Nav_CheckSettings`) |
| Startup call | `GreenSwamp.Alpaca.Server\Program.cs` ~L483; related log messages at ~L512, ~L531, ~L618 |
| REST endpoints | `GreenSwamp.Alpaca.Server\Controllers\ConfigController.cs` ~L739 (`ValidateAlpacaDevices`), ~L949 and ~L982-987 (`ValidateDeviceSettings`) |
| Resource strings | `GreenSwamp.Alpaca.Server\Localization\SharedResource.resx` (`HealthPage_*`, `Nav_CheckSettings`, and any `Health*` keys) |
| Export dialog | `Components\Dialogs\SettingsExportDialog.razor`, linked from the Check Settings page |

## 3. Problems found

### 3.1 Device 0 only
Every UI and startup caller passes the literal `0`: `Program.cs` ~L483, `SettingsHealthCheck.razor` ~L298, `SettingsHealthStatus.razor` ~L165. Devices 1 to N are never validated. The method takes a device number, so a loop over all configured devices is the obvious gap. The REST endpoint takes a number, but nothing in the UI calls it.

### 3.2 Structure checks only
`ValidateDeviceSettings` checks:
- the file is missing (`DEVICE_FILE_NOT_FOUND`)
- the JSON is invalid or null (`DEVICE_FILE_PARSE_ERROR`)
- the `DeviceNumber` doesn't match the file name (`DEVICE_NUMBER_MISMATCH`)
- `DeviceName`, `AlignmentMode` or `Mount` is missing (`DEVICE_MISSING_REQUIRED`)

It does **not** check value validity: enum names, port format, baud rate, limit ranges, latitude and longitude, gearing values and so on. A file with bad values passes as valid.

### 3.3 Alpaca devices file is not validated by the UI or startup
`ValidateAlpacaDevices()` is called **only** from `ConfigController.cs` ~L739. Neither the Check Settings page nor startup calls it. Its checks are:
- missing file
- missing key
- invalid JSON
- more than 100 entries
- device number outside 0-99
- duplicate numbers
- orphaned entries (a warning)

### 3.4 Auto-repair is advertised but does not exist
- `IsAutoRepairable` is only ever assigned `false` (`SettingsHealthCheck.razor` ~L313, `SettingsHealthStatus.razor` ~L180) and is never set true in `VersionedSettingsService`.
- The pages render "auto-repairable" UI (`SettingsHealthCheck.razor` ~L66 and ~L93; `SettingsHealthStatus.razor` ~L74 and ~L103), but no repair button or handler exists.
- `Program.cs` logs "view details and repair settings" / "diagnose and repair settings" at ~L512, ~L531 and ~L618. These messages mislead.

### 3.5 Save does not validate
The Settings Explorer Save (`Pages\SettingsExplorer.razor.cs`, `SaveSelectedGroupAsync` ~L748) never calls the validator. Editors enforce only some per-field ranges in the UI. Bad values can be written and later loaded.

### 3.6 Startup does not act on results
The startup block (`Program.cs` ~L482-512) only logs. The log says "Invalid devices will be quarantined and not advertised to ASCOM clients". **Verify** that quarantine is actually implemented. I did not trace it, and the claim may be inaccurate.

### 3.7 Detail left unverified
- Export (`SettingsExportDialog`) does no redaction, and its "Settings & Logs" label does not match its contents (all top-level JSON under `settings/` plus `Documents/GreenSwamp`; the configured Logs folder is not explicitly collected).
- GPS timeout units are inconsistent: the UI allows 1-30, the model default is 2000.

## 4. Suggested reproduction
1. Create two devices. Hand-edit `device-01.settings.json` to a bad value (for example `"Mount": "Nonsense"`, or latitude 999). Start the server.
2. Open `/check-settings`. Expected by the UI text: a problem report. Likely actual: "valid" (only device 0 is checked, and values are not checked).
3. Break `device-00.settings.json` (remove `AlignmentMode`). The error appears, but no repair is offered.

## 5. Acceptance criteria (if the feature is kept)
- Validates every configured device, not just 0, at startup and on the page.
- Checks values (valid enums, ranges, port and baud rate, coordinate ranges, gearing consistency) with specific messages.
- Calls `ValidateAlpacaDevices()` from the UI and at startup.
- Runs before Save, or Save reports validation failures to the user.
- Either implements real repair (backup, then correct, then re-validate) or removes every "repair" and "auto-repairable" wording and the unused `IsAutoRepairable` plumbing.
- Startup messages match actual behaviour.
- Unit tests cover each error code and the multi-device loop.

## 6. Options

**A. Remove completely (Andy's expected direction)**
- Delete `SettingsHealthCheck.razor`, `SettingsHealthStatus.razor`, the `NavMenu.razor` entry, `Nav_CheckSettings` and the `HealthPage_*` resources (all supported cultures).
- Decide the fate of the export dialog (move it into the Settings Explorer toolbar or keep it elsewhere).
- Decide whether to keep `ValidateDeviceSettings` / `ValidateAlpacaDevices` for startup logging and the REST endpoints, or remove them along with `ValidationResult` models and `ConfigController` usage.
- Remove or reword the three `Program.cs` "Visit /settings-health" log lines.
- Check for tests and other references (`grep` for `settings-health`, `check-settings`, `SettingsHealth`, `ValidateDeviceSettings`, `Nav_CheckSettings`).
- Update `GreenSwamp.Alpaca.Server\docs\USER-GUIDE.md`, Appendix and wiki references (done separately by the guide author).

**B. Make it effective**: implement section 5.

## 7. Notes
- Settings are stored in `device-NN.settings.json`, `devices.alpaca.user.json`, `monitor.settings.user.json`, `appsettings.server.user.json`, `observatory.settings.json` and others in the versioned folder. Saves are atomic via a `.tmp` file.
- Build and verify: run the solution build, then run the Server tests (project `GreenSwamp.Alpaca.Server.Tests`).

## 8. Option A implementation status

**2026-11-29 18:46**

Implemented (uncommitted, not yet built or tested; Andy to verify by hand):
- Deleted `SettingsHealthCheck.razor` and `SettingsHealthStatus.razor`; removed the `NavMenu.razor` entry.
- Removed `Nav_CheckSettings`, `HealthPage_*` and `Health_*` resource keys in all six resx files.
- Settings Explorer toolbar keeps the Export button and gains an **Open Settings Folder** button (`SE_OpenFolder`). It is not rendered unless the request is from the server machine and the app is not running as a service.
- Reworded the three `Program.cs` startup messages (no more `/settings-health`, "repair" or "quarantined" wording).
- Kept `ValidateDeviceSettings`, `ValidateAlpacaDevices`, the `ValidationResult` models and the `ConfigController` endpoints. They are still used by startup and REST.
- Not touched: `USER-GUIDE.md` and wiki (guide author), and the historical `MudBlazor-Migration-Plan.md`, `UI-Typography-Review.md`, `TelescopeState-UI-Redesign.md`.

## 9. Follow-on plan: validate JSON before load and quarantine failed mounts

**2026-11-29 18:46**

Findings (read from code, not run):
- Quarantine does **not** exist. The only reference was a log string in `Program.cs` (now removed).
- `VersionedSettingsService.GetDeviceSettings` (~L113) returns `null` on missing, corrupt or null JSON and only logs it.
- `MountControl\SkySettings.cs` has many `GetDeviceSettings(n) ?? new SkySettings()` fallbacks (~L1172-1976). A corrupt file silently becomes default values, a later save could overwrite the user's file, and a mount could connect with wrong port or baud settings.
- The `Program.cs` registration loop registers every enabled device that loaded, with no validation gate. Startup validated device 0 only.
- `Mount.SetConnected` (`Mount.Serial.cs` ~L48) and `Telescope.Connected` have no configuration check.
- Only `monitor.settings.user.json` is pre-validated (`ConfigurationBuilderExtensions.cs` ~L48-110). All other files use a bare `File.ReadAllText` plus `Deserialize`.

Plan:
1. **Safe-load primitives (Settings project).** A `SettingsFileGuard` used by every JSON read: exists, non-empty, size cap, `JsonDocument` parse with depth limit, deserialize, semantic validation, and a result object instead of `null`. A thread-safe `QuarantineRegistry` (`DeviceNumber` to reason, error codes, file, timestamp) exposed via DI. A failed file is never overwritten, never replaced by defaults, and is copied to `<name>.quarantined.<timestamp>`. Keep `<name>.lastgood` after each validated atomic save; restoring it is an explicit user action. Remove stale `.tmp` files at startup.
2. **Semantic validation.** Extend `ValidateDeviceSettings` to cover enums, port format, baud rate, limits, latitude/longitude, gearing consistency and the GPS timeout units. Treat a `DeviceNumber` mismatch as an error (currently silently corrected at ~L124). Validate `devices.alpaca.user.json`. Mount-affecting errors block; cosmetic warnings do not.
3. **Enforce at load.** `GetDeviceSettings` returns a result (keep a thin wrapper for non-mount callers). `GetAllDeviceSettings` validates every `device-NN` file and quarantines failures. The startup loop validates all devices, not only device 0, and skips or registers failed devices as quarantined. Remove or guard the `?? new SkySettings()` fallbacks so a quarantined device throws `MountQuarantinedException`.
4. **Connect block.** `Mount.SetConnected` and `MountConnect` refuse when quarantined. `Telescope.Connected` raises an ASCOM driver error with a clear message. `ConfigController` and Explorer saves also refuse on quarantined devices. A hot reload with an invalid file is rejected.
5. **Validate on save.** `SaveDeviceSettingsAsync` and the Explorer save validate first and report errors to the user. Keep atomic writes.
6. **Other files.** Apply the guard to server, observatory, chart, model-sets, carousel and template files. Back up the corrupt file, use defaults for the session, warn, and do not overwrite until the user acts. Move `monitor.settings.user.json` onto the shared guard.
7. **Surface state.** Show quarantine status per mount in the UI, REST responses and the ASCOM error text. Add a re-validate action in the Settings Explorer that clears quarantine only after the file passes.
8. **Tests.** One per error code, the multi-device loop, corrupt file preserved, quarantined mount refuses `Connected = true`, save refused for invalid data, and no default-fallback regression.

Suggested order: 1, 2, then 3 and 4 together (safety core), then 5, 6, 7, 8. Build and test after each phase, one commit per phase.

Open questions for Andy:
1. Should a failed device be registered as visible-but-quarantined, or not registered at all?
2. If a connected mount's file becomes invalid at runtime, keep the in-memory config or disconnect?
3. Should a quarantined device be recoverable from `.lastgood`, or only by manual edit plus re-validate?
