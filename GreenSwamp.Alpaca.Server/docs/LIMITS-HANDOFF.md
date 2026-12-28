# Limits review and staged plan - session hand-off

Updated: 2026-12-28 11:00

**Section 10 (2026-12-28 09:52, extended 09:59 in 10.4) records decisions D1/R2/D3 and the items found coded; it supersedes the matching statements in sections 3, 6 and 9.**

Status: Stage 1 and Stage 2 coded, built, unit tested. Stage 3 not started. **Section 9 (review update, 2026-12-21) amends the requirements and supersedes parts of sections 3, 4 and 6; Stage 2 is not complete until the section 9 items are closed.**

## 1. Requirements (from Andy)

All mount types (GEM `GermanPolar`, `Polar`, `AltAz`; Simulator and SkyWatcher drivers) support two independent kinds of limit.

**Hardware limits** - absolute protection, motion from any source (Alpaca client, UI, hand controller) must stop.
- Axis 1 (RA/Az): symmetric about an index position (setting `AxisIndexX`, default home).
- Axis 2 (Dec/Alt): lower and upper limits.
- Retreat (moving back inside) must be allowed.
- A separate advanced setting disables hardware limits.

**Motion limits** - user-facing, under normal operation.
- Horizon limit: slew to a target below the horizon is refused.
- Flip limits: range of RA/Az reachable from both orientations, as +/- around a reference direction. Reference: AltAz = 180 deg; GEM = meridian; Polar = centre of the region reachable both normal and through the pole.
- Tracking limits: extra angle beyond the flip limit during which tracking continues.
- Reaching a horizon limit or tracking limit runs a user preset action: None, Stop, Park.
- Horizon tracking applies to all pier sides and all mount types.
- No change to exception types.

## 2. Original review findings (before any change)

- `CheckAxisLimits` was gated by `LimitsOn`; hardware hits ran `MeridianTrackingAction` (default None).
- Hardware limits were disabled for GEM.
- No motion gate for slew, MoveAxis, hand-controller moves or pulse guide.
- `HorizonLimit` enforced only in the GoTo UI.
- Horizon tracking limit was GEM-only and Normal pier only.
- AltAz flip check was odd; flip and hardware limits were conflated.
- Limit flags not exposed to the UI.

## 3. Staged plan

| Stage | Scope | Status |
|---|---|---|
| 1 | Settings infrastructure and editor UI | Done, uncommitted |
| 2 | Hardware-limit handlers | Coded, uncommitted. **Not complete**: motion-source gating, physical-rotation target check and tracking-off rules are open (section 9) |
| 3 | Motion-limit handlers | Not started |
| 4 | UI status and reporting | Not started |
| 5 | Documentation | Not started |

### Stage 1 (done)
- New `[UniqueSetting]` properties on `GreenSwamp.Alpaca.Settings\Models\SkySettings.cs`: `HardwareLimitsEnabled` (true), `AxisIndexX` (0), `HorizonLimitAction` ("None").
- Runtime wrapper `GreenSwamp.Alpaca.MountControl\SkySettings.cs`: new fields/properties/load/save; `HorizonLimitAction` typed `LimitAction`; `AxisUpperLimitY` returns the raw value; new `EffectiveAxisUpperLimitY` adds |latitude| for Polar (consumers use it).
- Keys added to `Settings\Templates\common.json`, the three `*-overrides.json`, `Server\appsettings.json` templates and 4 schema files. **Convention: a new setting goes into every JSON location, not only class defaults.**
- `Settings\Services\LimitSettingsValidator.cs` (warnings in `VersionedSettingsService.ValidateDeviceSettings`; errors block the save in `SettingsExplorer.razor.cs`).
- `Components\SettingsGroups\LimitsEditor.razor` rewritten: hardware panel (index, axis 1 range, axis 2 lower/upper, Advanced enable checkbox) and motion panel.
- `Localization\SharedResource*.resx` (neutral + de, es, fr, it, zh-Hans) updated; unused keys removed.
- Meaning of existing keys: `LimitsOn` = "Motion Limits On"; `AxisLimitX` = axis 1 half-range about `AxisIndexX`; `HourAngleLimit` = flip half-range; `AxisTrackingLimit` = extra tracking angle; `MeridianTrackingAction`+`ParkLimitName`; `AxisHzTrackingLimit`+`HorizonTrackingAction`; `HorizonLimit`+`HorizonLimitAction`+`ParkHzLimitName`.

### Stage 2 (done)
- New `GreenSwamp.Alpaca.MountControl\Mount.HardwareLimits.cs` (partial `Mount`): limits, penetration, flag update, target check, slew validation, `CheckHardwareLimits`, stop and latch/release, warning text.
- `CheckAxisLimits` (`Mount.Lifecycle.cs`) calls `CheckHardwareLimits()` first, independent of `LimitsOn`; dead hardware branch removed.
- `SetSteps` (`Mount.cs`) calls `UpdateHardwareLimitStatus`; `IsTargetWithinLimits` delegates to `IsTargetWithinHardwareLimits`.
- `SlewController.SetupPhaseAsync` calls `ValidateSlewAgainstHardwareLimits` and fails with "Target is beyond the hardware limits" for every slew type with a target (RaDec, AltAz, Home, Park, MoveAxis). Target inside the limits is always accepted (slew retreat).
- Failure surfaces unchanged: Alpaca `DriverException`, sync path `InvalidOperationException`, UI snackbar.
- Retreat design: detected by observed motion (penetration increases by more than 2 arc-seconds between ticks while latched), not by mapping rate signs (Simulator negates Y rate, SkyWatcher does not). Cost: up to about one tick of outward motion.
- Stop = `_slewController.RequestCancellation()`, `CancelAllAsync()` (cancels GoTo, pulse-guide and HC CTSs, including the AltAz pulse-goto loops), `MountStopAxes()`. Tracking is left off after a stop.
- Raw X and Y limit tolerance 1 arc-second.

## 4. Stage 3 plan (motion limits) - not started

1. Horizon limit enforced in `Mount` (slew set-up), using `HorizonLimit` and `HorizonLimitAction`.
2. Horizon tracking limit on all mounts and all pier sides (currently GEM + Normal pier only in `CheckAxisLimits`), using `AxisHzTrackingLimit` and `HorizonTrackingAction`.
3. One flip-limit model replacing `IsWithinFlipLimits` (in `Mount.Position.cs` and duplicated in `Axes.cs`): reference 180 deg for AltAz, meridian for GEM, both-reachable centre for Polar.
4. Tracking limit = flip limit plus `AxisTrackingLimit`.
5. Independent per-limit actions None / Stop / Park; re-enable AltAz and Polar motion limits in `CheckAxisLimits` (currently forced false for non-GEM).
6. Keep `LimitDebouncer` for motion limits (hardware limits stay immediate).

Polar reachability reference: `T:\source\repos\Principia4834\GSServer\Resources\Manuals\plot_polar_reachability.py`. For a target (HA, Dec): `poleward_dec` = -dec if southern. Normal: app_x = HA, app_y = poleward_dec. Through-pole: app_x = HA + 180, app_y = 180 - poleward_dec. `raw_x` = -app_x if southern; `raw_y` = 180 - app_y if left. Margin = min(ra_limit + 1/3600 - |wrap180(raw_x)|, raw_y - lower, upper - raw_y). Flip reference = centre of the both-reachable region.

## 5. Stage 4 and 5

- Stage 4: show the four limit flags, `HardwareLimitActive` and warnings in the UI. Data is already on `Mount.LimitStatus`, `HardwareLimitActive`, `LimitWarningActive`, `LimitWarningMessage`, `LimitWarningSequence`. Not yet exposed to the UI.
- Stage 5: update docs (`USER-GUIDE.md`, `DEVELOPER-GUIDE.md`, `API-REFERENCE.md`) with a "YYYY-MM-DD HH:MM" timestamp taken from the system clock.

## 6. Known gaps and risks (Stage 1-2)

- **Not tested against the Simulator or a live mount.** An attempt to start the Simulator in a test failed with `NullReferenceException` at `Mount.Defaults()` (`Mount.Init.cs:46`) during `MountStart()`; cause not investigated and the test file was removed. `QueueMigrationTests.cs` has a skipped test noting `MountStart()` needs a full environment. `MountStopAxes` is a no-op on an unconnected mount, so the physical stop is unverified.
- Pulse guide, MoveAxis and hand-controller moves have no start-time gate; they rely on the observed-motion stop (up to about one tick of overshoot).
- GEM hardware limits are now on. Template defaults are +/-180 on both axes against unwrapped raw positions; raw positions beyond +/-180 could trip falsely.
- With `LimitsOn` set, AltAz and Polar no longer run `MeridianTrackingAction` on a hardware hit; they only stop. Their motion limits are inactive until Stage 3.
- `HorizonLimitAction` is stored and editable but not yet used by any handler.
- `LimitType.Hardware` enum value is now unused. `Telescope.CheckReachable` (Polar only) and `Mount.IsTargetReachable` were left unchanged.
- AutoHome uses MoveAxis slews and is now refused if its target is beyond the limits.
- `MountButtonBar.razor` shows as modified in git; confirm those changes are intended before committing.
- `BuildDeviceForMode` does not apply the mode's override template or set `AlignmentMode`; tests set values on the runtime settings directly. Simulator reports `PolarMode.Right` always.

## 7. Tests

`GreenSwamp.Alpaca.MountControl.Tests`:
- `HardwareLimitTests.cs`: template defaults, wrapper round-trip, latitude add-on, flags (index, axis 2, disabled, independent of `LimitsOn`), Polar Right/Left, target and slew validation, template Home within limits (reads override JSON from the source tree), penetration, stop/latch/retreat on an unconnected mount via reflection.
- `LimitSettingsValidatorTests.cs`: each validator rule.
- Last full run before the removed simulator file: 196 passed, 3 skipped. Not re-run after removing it. One unrelated timing test (`CommandsTransactionTests.CleanLine_LateStrayFrame_…`) failed once and passed on three reruns.
- Internal members made `internal` for tests: `GetHardwareLimits`, `GetHardwarePenetration`, `UpdateHardwareLimitStatus`, `IsTargetWithinHardwareLimits`, `CheckHardwareLimits`, `Mount.GetHomeAxes`.

## 8. Working rules for the next session

- Andy: do not commit unless asked (add `Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>` if you do). Build before and after each edit set.
- Finish the stage in full; do not defer open items as "caveats". Check each path before reporting it as unchecked.
- Before editing `.razor`/UI: consult MudBlazor, ApexCharts and Microsoft Learn MCPs, and list the calls made. Use `MudText Typo`, no font-size styles.
- Source files are UTF-8 with BOM and CRLF; verify after edits. Partial `Mount` classes: search all files before claiming something is missing.
- Windows/PowerShell only. Use evidence-based statements; read the code before asserting.

## 9. Review update 2026-12-21 09:14

Source: Andy's review of sections 1-8 against the uncommitted code on branch SlewRateGraphic. Every code fact below was read from the working tree on this date; file:line references are to that tree. Items marked **DECISION** need an answer from Andy before the code is changed. Items marked **UNVERIFIED** were not established from the code.

### 9.1 Amended and new requirements

**R1. One action enumeration, used everywhere.**
- Current `LimitAction` (`MountControl\Enums.cs:79`) is `None, StopTracking, Park`. Required: `None, Stop, TrackingOff, Park`.
- Meaning (to confirm, DECISION D1): `None` = warning only; `Stop` = stop all motion (cancel slews, MoveAxis, pulse guide, HC; `MountStopAxes`); `TrackingOff` = switch tracking off only, as today's `StopTracking` does (`Mount.Lifecycle.cs:118-123`); `Park` = start park to the named park position.
- Today `StopTracking` is the only non-park action and it does NOT stop axes; there is no `Stop`. Note `MountStopAxes` (`Mount.Lifecycle.cs:162-185`) also sets `Tracking=false` and `TrackingMode.Off`, so `Stop` as implemented by it implies tracking off. Decide whether `Stop` should leave tracking untouched (needs a new method) or may imply tracking off.
- Every place that names the enum must change together (search results for `StopTracking`):
  - code: `Enums.cs:82`, `Mount.Lifecycle.cs:118`, `GoToPanel.razor` (lines 216, 261), `LimitsEditor.razor` (lines 92, 121, 135), `GoToSettingsViewModel.cs`, `SkySettings.cs` (MountControl wrapper: 3 parse sites at about 2107-2112, 3 save sites at about 2309-2312), `Settings\Models\SkySettings.cs:207` comment, `LimitSettingsValidator.cs:33,82`;
  - schemas: `settings-template.schema.json:276,281,308`, `settings-override.schema.json:128,137,142`, `Templates\appsettings.schema.json:589`, `Server\appsettings.schema.json:347`;
  - resx: `GoTo_StopTracking`, `Lim_StopTracking` in all six resx files, plus new keys for `Stop` and `TrackingOff`.
- No template JSON value currently holds `"StopTracking"` (only the schemas do), but user files under `%AppData%/GreenSwampAlpaca/{version}/appsettings.user.json` may. The parse sites use `Enum.TryParse(..., out var x) ? x : LimitAction.None`, so an unknown stored value silently becomes `None`. **DECISION D2**: migrate stored `"StopTracking"` to `"TrackingOff"` (accept it as an alias on load), or break compatibility.
- The enum should live in one place. Both `Settings\Models\SkySettings.cs` (strings) and the runtime wrapper (enum) hold the value; keep the string constants in the Settings project aligned with the enum names.

**R2. Tracking stays off after a retreat.**
- A hardware stop leaves tracking off (`MountStopAxes` sets `Tracking=false` and `TrackingMode=Off`). Retreat and release of the latch (`ReleaseHardwareLimit`, `Mount.HardwareLimits.cs`) must NOT restore tracking. Tracking resumes only on an explicit user or client request.
- This also applies to a retreat slew that was started with `tracking: true`. **UNVERIFIED**: whether `SlewController` re-enables tracking at slew completion. Add a test and fix if so.
- The same rule applies to `TrackingOff`, `Stop` and `Park` actions from motion limits.

**R3. Horizon limit action fires for every motion type.**
- When a horizon limit is reached, the configured action runs regardless of what is moving the mount: slew, MoveAxis, hand controller, pulse guide or tracking.
- Today: `HorizonLimit` is checked only in the GoTo panel (`GoToPanel.razor.cs:113`, snackbar only; `HorizonLimitAction` is not used by any handler). The horizon tracking check in `CheckAxisLimits` is `SideOfPier == Normal && _altAzm.Y <= AxisHzTrackingLimit` (`Mount.Lifecycle.cs:61-62`) and the whole block is forced false for non-GEM (`Mount.Lifecycle.cs:66-70`).
- **DECISION D3**: section 1 says a slew to a target below the horizon is *refused*; R3 says the action runs for any motion type. Define whether a refused slew also executes the action, or the refusal is the whole response for slews, with the action applying to motion that is already under way.

**R4. After a limit has triggered, only motion towards the permitted zone is allowed.**
- Applies to hardware limits and to motion limits (horizon, flip, tracking), and to every motion source: slew, hand controller, MoveAxis, tracking, pulse guide and any other source.
- Today this is only enforced for hardware limits and only reactively (observed penetration growth, `CheckHardwareLimits`). See 9.5 for the gating design.

**R5. GEM hardware limits are accepted as implemented (replaces the "false trip" risk in section 6).**
- Raw axis positions past +/-180 degrees are correct measures of actual mount rotation and must not occur; hitting them must stop the mount.
- Hardware limit detection must use real physical rotation. It must never use derived app or celestial coordinates because those wrap.
- Code check: the live check does use unwrapped physical rotation. `SetSteps` (`Mount.cs:1524-1536`) converts steps with `ConvertStepsToDegrees` (`Mount.cs:1370`, linear: `steps / _factorStep[axis]` or `Rad2Deg1(steps * _factorStep[axis])`, no wrapping) and passes the result to `UpdateHardwareLimitStatus`.
- **GAP**: the slew-target check does not use physical rotation. `ValidateSlewAgainstHardwareLimits` (`Mount.HardwareLimits.cs:84-103`) tests the output of `MapSlewTargetToAxes`, whose conversions wrap (`Axes.cs` uses `Range180`/`Range270`/`Range360`/`RangeAxesXy` at 344, 475-483, 588-671). A target that wraps into range may need more than the allowed rotation to reach, or the wrapped value may hide a target that is physically out of range. Required: the target check compares the physical target (the axis position the slew will actually command, relative to the current step count), not the wrapped derived value. **DECISION D4**: confirm how `SlewController` turns a target axis value into a commanded step count (shortest path or direct), then define the physical-target value to test.
- The Settings validator also needs reviewing against R5: `AxisIndexX` is limited to +/-180 and `AxisLimitX` to 360 (`LimitSettingsValidator.cs:43-47`).

### 9.2 Polar reachability algorithm (recorded from the script)

Source read: `T:\source\repos\Principia4834\GSServer\Resources\Manuals\plot_polar_reachability.py` (its own header names the path `Docs\plot_polar_reachability.py`). It plots valid endpoints only, assumes ideal polar alignment and a geometric horizon, and does not model slew paths or tracking duration.

Inputs: site `latitude` (south if negative); `polar_mode` left/right; `ra_limit` = `AxisLimitX` (symmetric physical RA-axis limit, 0 < x <= 360); `dec_lower`, `dec_upper` = settings as shown in Hardware Limits, with -90 <= lower <= upper <= 90.

1. Latitude-adjusted Dec limits (`dec_axis_limits`): `adjusted = (lower, upper + |latitude|)`. Effective raw limits: if left, `raw = (180 - adjusted_upper, 180 - adjusted_lower)`, otherwise `raw = adjusted`.
2. For a target (hour angle HA, declination Dec), both in degrees (`mount_margins`): `poleward_dec = -Dec` if southern else `Dec`.
3. Two candidate orientations:
   - Normal: `app_x = HA`, `app_y = poleward_dec`.
   - Through the pole: `app_x = HA + 180`, `app_y = 180 - poleward_dec`.
4. For each: `raw_x = -app_x` if southern else `app_x`; `raw_y = 180 - app_y` if left else `app_y`.
5. Margin per orientation: `min( ra_limit + 1/3600 - |wrap180(raw_x)|, raw_y - raw_lower, raw_upper - raw_y )`. The orientation is reachable if the margin is greater than 0. `wrap180(a) = (a + 180) mod 360 - 180`.
6. Classification: both orientations reachable = both margins > 0; normal only = normal > 0 and through-pole <= 0; through-pole required = through > 0 and normal <= 0; otherwise unreachable.

Observations on the script (facts, to be considered when writing Stage 3):
- The script wraps `raw_x` (step 5) and assumes the axis index is 0. The code's hardware limit is `|rawX - AxisIndexX| <= AxisLimitX` on the unwrapped value (`Mount.HardwareLimits.cs:50,65`). The two agree only when `AxisLimitX <= 180` and the index is 0; the wrap is valid for a reachability map but must not be copied into the live hardware limit check (R5).
- The latitude add-on (step 1) is applied to Polar only in the code, matching the script's Polar-only scope.
- The script does NOT compute a "centre of the region reachable both ways". **Derivation from the formulas above (to be confirmed, not from the script)**: with a southern sign flip ignored, normal needs `|HA| <= L` and through-pole needs `|wrap180(HA + 180)| <= L`, so both require `180 - L <= |HA| <= L` (so L >= 90 and the Dec limits). That is two bands, east and west, each centred on HA = +/-90 degrees, not one band. **DECISION D5**: the requirement says the Polar flip reference is the centre of the both-reachable region; define whether it is two references (HA +/-90 degrees) or a single value, and how the flip half-range applies to each.

### 9.3 Stage 2 items, checked against the code

**Stage 2 verification (accepted).** Verification against the Simulator or a live mount is out of scope; no fix for the `NullReferenceException` at `Mount.Init.cs:46`. Remove the verification gap from the list of open Stage 2 items. The physical stop remains unverified and the tests are unit-level only.

**GetHomeAxes flow (item 9): CONFIRMED consistent.**
- `Mount.Init.cs:41` and `:72` set `_homeAxes = GetHomeAxes(Settings.HomeAxisX, Settings.HomeAxisY)`. These are the only assignments.
- `GetHomeAxes` (`Mount.cs:1589`) returns raw mount axes: non-Polar uses `Axes.AxesAppToMount`; Polar subtracts 180 degrees in the southern hemisphere and uses `Axes.AzAltToAxesXy`.
- `GoToHome` (`Mount.cs:1049-1054`) slews to `[_homeAxes.X, _homeAxes.Y]` as `SlewType.SlewHome`; `MapSlewTargetToAxes` passes `SlewHome` through unchanged (`Mount.cs:1300`). So the home target is already in raw mount axes and the hardware check compares like with like. `Mount.cs:401` converts the same value back to app axes and `Mount.Operations.cs:298,345` uses it as a raw position.
- Caveats: `_homeAxes` is computed only at initialisation, so a changed `HomeAxisX/Y` takes effect on the next init (not checked whether a settings change re-runs init). Home is a wrapped-derived value, so R5 gap D4 applies to it too.

**EffectiveAxisUpperLimitY (item 10): CONFIRMED it is an internal calculation, not a setting.**

- In HEAD the runtime getter `AxisUpperLimitY` already returned `_axisUpperLimitY + (Polar ? |Latitude| : 0)`. Stage 1 changed the getter to the raw value and added the read-only `EffectiveAxisUpperLimitY` with the old expression (`MountControl\SkySettings.cs:1441-1455`; git diff confirms).
- It is not persisted: the save path writes `_axisUpperLimitY` (`:2304`); there is no JSON key, schema entry or editor field for it. The editor binds the raw `AxisUpperLimitY` of the Settings model (`LimitsEditor.razor:41`).
- Consumers: `Mount.HardwareLimits.cs:37,40` and tests (`HardwareLimitTests.cs:104,105,289`). The latitude-adjusted behaviour matches the script (9.2 step 1).
- Net: the stage 1 change did not add a setting, but it did add a public property and changed the meaning of an existing one. Recommended: compute the adjustment privately in `GetHardwareLimits` and remove the public property. **DECISION D6**: approve, and decide whether the wrapper getter `AxisUpperLimitY` should return the raw value (as now) or the adjusted value (as in HEAD).

**LimitSettingsValidator (item 11): what it does.**
- `Settings\Services\LimitSettingsValidator.cs`: static `Validate(SkySettings)` returns a list of `LimitSettingsIssue(Code, Property, Message, IsError)`.
- Errors (block the save in `SettingsExplorer.razor.cs`): `Axis1Range` (AxisLimitX not finite, <= 0 or > 360); `IndexRange` (AxisIndexX beyond +/-180); `Axis2Range` (lower/upper outside +/-90 for Polar, +/-180 otherwise); `Axis2Order` (lower >= upper); `FlipRange` (HourAngleLimit outside 0-180); `TrackingRange` (AxisTrackingLimit negative); `HorizonRange` (HorizonLimit beyond +/-90); `HorizonTrackingRange` (AxisHzTrackingLimit beyond +/-90); `ActionInvalid` (action not in `None, StopTracking, Park`).
- Warnings: `FlipBeyondHardware` (GEM only, hardware limits enabled, flip + tracking limit greater than AxisLimitX); `ParkMissing` (action is Park but the named park position does not exist).
- Callers: `VersionedSettingsService.ValidateDeviceSettings` (`:805-816`, everything reported as warnings so existing files still load) and `SettingsExplorer.razor.cs` (errors block the save). `LimitsEditor.razor` shows the issues using resx keys `Lim_Err_<Code>`.
- Nothing in the requirements asks for it, and it duplicates range knowledge that Stage 3 will change (flip reference, tracking limit). Several rules will need rewriting for R1 (action names) and R5 (index/range).
- **DECISION D7**: keep as is, trim to range sanity and action validity, or defer. If kept, it is part of Stage 1 and must be updated with R1 and R5.

**MountButtonBar.razor and localisation (item 12): required.**

- The diff (`git diff`) removes `@using ASCOM.Alpaca`, `GreenSwamp.Alpaca.Server.Components`, `...Components.ButtonBar`, `...Components.Dialogs`, `...Models`, and removes the `@if (State.IsGermanPolarMode)` wrapper so the Flip SOP button is shown for every mount type. Andy has confirmed these changes are required.
- Required follow-up (not yet done): fix the broken indentation left by the removed `@if` block; consult the MudBlazor, ApexCharts and Microsoft Learn MCP servers before any further `.razor` edit (workspace rule). The six resx changes are accepted; the key set will change again for R1.

**Dead code (item 13): action to remove.**
- `LimitType.Hardware` (`Enums.cs:222`) has no remaining use: the only `LimitType.` references are `Meridian` and `Horizon` (`Mount.Lifecycle.cs:56,61,68,69,73`). Remove it in Stage 2 clean-up (check `Mount.Lifecycle.cs` comment `// Hardware limits are handled by CheckHardwareLimits` at line 55 is kept or reworded).
- The `LimitType` dictionary and the non-GEM forced-false block (`Mount.Lifecycle.cs:66-70`) are replaced in Stage 3; do not extend them.

**Internal visibility (item 14): REVIEWED.**
- `MountControl.csproj:37` already declares `InternalsVisibleTo` for `GreenSwamp.Alpaca.MountControl.Tests`, so `internal` for test access is the existing project convention.
- Which members actually need to be `internal` for production code: only `ValidateSlewAgainstHardwareLimits` (called from `SlewController.cs:394-399`, a different class). `GetHardwareLimits`, `GetHardwarePenetration`, `UpdateHardwareLimitStatus`, `IsTargetWithinHardwareLimits` and `CheckHardwareLimits` are called only inside `Mount` partial files and could be private. `GetHomeAxes` was changed from `private` to `internal` (`Mount.cs:1589`) and is used only by a test (`HardwareLimitTests.cs:286`).
- Tests also use reflection on private fields (`HardwareLimitTests.cs:328-330`, `_actualAxisX/_actualAxisY`), so visibility is not the only test-access mechanism in use.
- **DECISION D8**: (a) keep `internal` for tests (convention, no design change), or (b) make them private and test through the static helper in 9.6 (deferred). Whichever is chosen, `GetHomeAxes` should be reverted to `private` unless (a).

- 

### 9.4 Stage 2 motion-source gating: outline design

Current state (code): the limit check runs on the update tick (`CheckAxisLimits` from `SkyGetRate`, `Mount.Tracking.cs:267`, and the serial timer, `Mount.Serial.cs:772`) using the previous tick's position (`CheckAxisLimits` runs before `UpdateSteps`). A slew target is validated at set-up (`SlewController.cs:394`). MoveAxis, HC, pulse guide and tracking have no start-time gate. Each stop calls `CancelAllAsync`, which sleeps 50 ms when any CTS exists (`Mount.Lifecycle.cs:293-308`), on the same tick thread.

Motion sources and entry points found in the code:
- Slew: `SlewController.SetupPhaseAsync`.
- MoveAxis: `RateMovePrimaryAxis` / `RateMoveSecondaryAxis` (`Mount.cs:743-796`).
- Hand controller: `SendHcMove*` (`Mount.HandController.cs`, around 690-757).
- Pulse guide: `Mount.Tracking.cs` around 540-660.
- Tracking: `ApplyTrackingCore` / `SetTracking` / `SkyGetRate` (`Mount.Tracking.cs:100-270`).

Proposed design:
1. One gate object, `MotionGate`, held by `Mount`, owned by a single place (a new small class or the `Mount.HardwareLimits.cs` partial). State per axis: blocked direction (`None`, `Positive`, `Negative`) derived from the current limit flags (`_limitStatus`). For hardware limits it is derived from the physical raw axes; for motion limits (Stage 3) from the same structure.
2. Admission check at every entry point above, before commands are queued: convert the request to a signed raw rate (or, for a slew, test the target), ask the gate, and refuse or clamp the outward component. A refusal uses the existing failure surfaces (Alpaca `DriverException`, `InvalidOperationException` for sync, snackbar); no new exception types.
3. Enforcement on the tick: keep the existing stop on first detection; after it, the gate must reject outward requests (R4) and let inward requests through.
4. Retreat: when a request moves towards the permitted zone the gate clears the blocked direction only when the flag clears. Tracking is not restored (R2).
5. Direction knowledge: depends on D9. Until D9 is decided, the gate may use the current observed-motion test as a backstop.
6. Compose with actions: the action configured for a motion limit (R1) runs once per entry into the limit (reuse `LimitTriggered` / debounce; hardware limits stay immediate).
- **DECISION D10**: approve the single-gate approach, or restrict Stage 2 to the entry points that are cheap (MoveAxis, HC, pulse guide) and leave tracking to the tick check.

### 9.5 Complexity items

**Duplication of IsTargetWithinLimits (item 16): proposal.**
- Current: `IsTargetWithinHardwareLimits` (`Mount.HardwareLimits.cs:73-78`) is the implementation; private `IsTargetWithinLimits` (`Mount.Position.cs:182-185`) is a one-line wrapper. Callers of the wrapper: `Mount.Position.cs:120-121` (`GetAlternatePositionPolar`) and `Mount.cs:1261` (`IsTargetReachable`).
- Proposal: delete the wrapper and call `IsTargetWithinHardwareLimits` at those three sites. No behaviour change.
- Behaviour differences introduced by Stage 2 that the wrapper hides: the old check used a 1-arc-second tolerance on X only and no tolerance on Y, and was always centred on 0; the new one adds the tolerance on Y and centres on `AxisIndexX`. Both were intended; note them in the commit message.
- Related duplication: `IsTargetReachable` (`Mount.cs:1253-1269`) returns true for GEM and false for every slew type other than RaDec/AltAz, while `ValidateSlewAgainstHardwareLimits` accepts all slew types for all mounts. `Telescope.CheckReachable` calls `IsTargetReachable` (`Telescope.cs:2061-2071`). **DECISION D11**: make `IsTargetReachable` delegate to the same core as the slew validation so there is one rule, which would also make GEM subject to the Alpaca reachability check.

**Reflection-based tests (item 17): note, deferred.**
- Tests set private fields by reflection (`HardwareLimitTests.cs:328-330`) because a `Mount` cannot be started in a test (section 6 NRE; `QueueMigrationTests.cs` skipped test) and the hardware-limit logic is entangled with `Mount` state.
- Rationale for a static helper: a pure static class (for example `HardwareLimitMath`) taking explicit inputs (limits, index, raw position, previous penetration, enabled flag) and returning penetration, flags and the stop/retreat decision has no `Mount` dependency, needs no reflection and no `internal` members on `Mount`, is cheap to test exhaustively, and can be reused for Stage 3 (flip, tracking and Polar reachability margin from 9.2).
- Status: **deferred**. Do not refactor in Stage 2. Revisit with D8.

### 9.6 Open decisions (summary)

| ID | Decision |
|---|---|
| D1 | Definition of `Stop` and `TrackingOff` (does `Stop` imply tracking off?) |
| D2 | Migration of stored `"StopTracking"` values |
| D3 | Horizon: refuse vs run the action for a slew |
| D4 | Physical-target value for the slew target check (R5 gap) |
| D5 | Polar flip reference: one or two (HA +/-90) |
| D6 | Remove public `EffectiveAxisUpperLimitY`; wrapper getter raw or adjusted |
| D7 | Keep, trim or defer `LimitSettingsValidator` |
| D8 | `internal` for tests vs private plus static helper |
| D9 | Scope of the motion gate in Stage 2 |
| D10 | Single rule for `IsTargetReachable` and slew validation |
|  |  |

### 9.7 Stage plan changes

- Stage 2 is open until R2, R4, R5 (target check) and the gate (9.5) are decided and coded, plus the dead-code removal and wrapper removal (9.3, 9.6).
- Stage 3 now also includes R1 (enumeration), R3 (horizon action for every motion type) and R4 for motion limits; the Polar reference needs D5 first.
- Section 6 items superseded by this update: the Simulator verification gap (accepted, out of scope), the GEM false-trip risk (accepted, R5), the "MountButtonBar.razor ... confirm" note (required, 9.3), `LimitType.Hardware` (remove).

Review Findings
Blocking gaps
1.	Tracking can be restored after a hardware stop.   applies TrackingAfterSlew during cancellation handling, even after   disables tracking. This contradicts Section 9 R2.
2.	Slew target validation uses wrapped converted coordinates.   calls MapSlewTargetToAxes, where RA/Alt conversions can wrap. It does not validate the physical commanded rotation, as required by Section 9 R5.
3.	No motion-source gate exists. MoveAxis properties at   and pulse-guide/HC paths accept commands without a limit-direction admission check.
Stage status
•	Stage 1: Implemented.
•	Stage 2: Partially implemented. Hardware detection and stop/reactive retreat exist, but R2, R4, and the physical-target part of R5 remain open.
•	Stage 3: Not implemented. Horizon actions, flip model, tracking limits, and AltAz/Polar motion limits are absent.
•	Stage 4: Not implemented.
•	Stage 5: Not complete.
The   status is accurate overall, but it incorrectly states that implementation is uncommitted. The current working tree has no implementation-file modifications; only the handoff document is modified.
The   still lacks Stop and TrackingOff, and motion-limit handlers still use StopTracking.
Validation
•	Solution build: successful, 0 errors
•	MountControl tests: 196 passed, 3 skipped, 0 failed
•	No code was changed during this review.

## 10. Update 2026-12-28 09:52

Source: code read of the working tree on this date (`git status` clean; the "uncommitted" statements above no longer hold). No build or tests were run for this update.

### 10.1 Decisions

- **Tracking after a limit stop (R2):** when a limit action stops motion, tracking does not resume. It resumes only on an explicit user or client request. Applies to hardware limits and to the `Stop`, `TrackingOff` and `Park` motion-limit actions.
- **Abort slew (Alpaca/ASCOM):** `AbortSlew` may resume tracking if it was on before the slew. This existing behaviour (`AbortSlewInProgress` path in `SlewController.HandleCancellation`) must be kept.
- **Horizon target checks (D3):** carried out before a slew starts; a target below the horizon limit is refused. This is the whole response for slews; the configured action applies to motion already under way.

### 10.2 Coded and complete (verified in code)

- R1 enumeration: `LimitAction` is `None, Stop, TrackingOff, Park` (`Enums.cs:79`); `HandleLimitAction` handles all four (`Mount.Lifecycle.cs:118-134`); no `"StopTracking"` string remains in code or JSON.
- Horizon target check before slew: `IsTargetWithinHorizonLimit` and `ValidateSlewAgainstMotionLimits` (`Mount.HardwareLimits.cs:106-143`); `IsTargetReachable` calls the horizon check (`Mount.cs:1255`).
- Stage 1 and the Stage 2 hardware detection, stop, latch and reactive retreat, as described in sections 3 and 9.3 (accepted items).
- Limit warning text reaches the UI through `TelescopeStateModel.LimitWarningMessage` and `MountNotificationService`.

### 10.3 Still open (as at 09:52; superseded by 10.4 where marked)

- R2 check: confirm that `SlewController.HandleCancellation` / `MarkComplete` do not restore tracking after a limit-initiated stop, while the Alpaca abort path keeps its behaviour. Add a test for both.
- R5 physical-target check (D4): `ValidateSlewAgainstHardwareLimits` (`Mount.HardwareLimits.cs:94`) still tests wrapped `MapSlewTargetToAxes` output.
- R4 / D9 motion-source gate: not present (MoveAxis, hand controller, pulse guide).
- R3: horizon action for motion already under way (MoveAxis, hand controller, pulse guide, tracking). `HorizonLimitAction` is used by no handler.
- Stage 3: horizon tracking limit is still Normal-pier GEM only (`Mount.Lifecycle.cs:61-70`); flip model still duplicated (`Axes.cs:30`, `Mount.Position.cs:168`); tracking limit, AltAz/Polar motion limits; Polar reference needs D5.
- Stage 2 clean-up: `LimitType.Hardware` (`Enums.cs:223`); `IsTargetWithinLimits` wrapper (`Mount.Position.cs:182`); public `EffectiveAxisUpperLimitY` (`SkySettings.cs:1449`, D6); `GetHomeAxes` visibility (D8); `MountButtonBar.razor` indentation.
- Not checked: resx keys and remaining schema files for old action names; `LimitSettingsValidator` against R1/R5 (D7); D2 migration of stored values.
- Stage 4 (limit flags and `HardwareLimitActive` in the UI) and Stage 5 (docs) not started.
- Decision table in 9.6 lists D1-D10 but the text uses D1-D11; renumber.

## 10.4 Update 2026-12-28 09:59 - Stage 2 clean-up, R2 and D4

Build after the edits: successful. Tests were NOT run (per Andy); the new tests below are written but unrun. Nothing committed.

### Coded this session
- **R2 confirmed and fixed.** Before: a limit stop (`StopForHardwareLimit`, `HandleLimitAction`) cancelled the slew, and `SlewController.HandleCancellation` then called `ApplyTracking(TrackingAfterSlew)` because only `AbortSlewInProgress` was exempt, so tracking could come back on. Also `MarkComplete` and the AltAz `CompleteRaDecSlewAsync` could enable tracking for a retreat slew.
  - New `Mount._trackingLockedByLimit` / `TrackingLockedByLimit` and `ApplyTrackingAfterSlew(bool)` (`Mount.Lifecycle.cs`). The lock is set by every hardware-limit stop and by the `Stop`, `TrackingOff` and `Park` motion-limit actions (not `None`).
  - `SlewController.MarkComplete` and `HandleCancellation` use `ApplyTrackingAfterSlew`; `CompleteRaDecSlewAsync` returns before enabling AltAz tracking while locked.
  - The lock clears only on an explicit request: `ApplyTrackingAndWait(true)` (Alpaca `Tracking` setter, `Telescope.cs:1077`) and `CycleOnTracking`. Retreating or releasing the hardware latch does not clear it.
  - **Abort path unchanged:** `AbortSlewAsync` captures the pre-abort tracking state and restores it with `ApplyTracking(tracking)` (`Mount.cs:962`); `HandleCancellation` still returns early while `AbortSlewInProgress`. Alpaca abort therefore still resumes tracking that was on before the slew.
  - Not covered: `Telescope.cs:1726` (tracking after unpark) uses `ApplyTracking` and does not clear the lock; it also does not resume a tracking state through the slew path. Decide whether unpark should clear the lock.
- **Stage 2 clean-up:** removed `LimitType.Hardware`; removed the `IsTargetWithinLimits` wrapper (3 call sites now call `IsTargetWithinHardwareLimits`; behaviour unchanged).
- **Tests added** (`HardwareLimitTests.cs`, unrun): lock false initially; hardware stop locks tracking and `ApplyTrackingAfterSlew(true)` leaves `Tracking` false; retreat/latch release does not unlock; `Stop`/`TrackingOff`/`Park` lock via `HandleLimitAction`; `None` does not lock. **The abort path itself is not unit tested**: `AbortSlewAsync` returns at once on an unconnected mount (`IsMountRunning` false), and the existing tests cannot start a mount. The tests only assert that a limit stop does not set `AbortSlewInProgress`.

### D4 finding (no code change)
- Both goto paths send the mapped target straight to the driver as an absolute axis position: `SimGoTo` -> `CmdAxisGoToTarget` (`Mount.Motion.cs:~100`, simulator `gototarget` stores `_gotoX/_gotoY`), `SkyGoTo` -> `SkyAxisGoToTarget` (`Mount.Motion.cs:~493`; `SkyWatcher.AxisGoToTarget` uses `target - current` with no shortest-path wrap). So the commanded physical endpoint is the `MapSlewTargetToAxes` value, and `ValidateSlewAgainstHardwareLimits` compares that same value against the unwrapped limits. The R5 concern (wrapped value hiding a different physical target) is not supported by the code; the wrapped value is what is commanded, and the interval limits are convex so the straight path stays inside if both ends are.
- Residual gaps, not fixed: (a) the RA drift pre-correction adds `raAdv`/`raCorrection` to the axis 1 target after validation (`Mount.Motion.cs:~70` and `~470`), up to the sidereal motion over the estimated slew time; (b) the precision loops re-map targets (`Mount.Motion.cs:328-337`, `833-837`) without re-validating. Both are caught only by the tick check. Advanced SkyWatcher command set path (`AxisSlewTo_Advanced`) was not read.
- D4 can be closed as "direct path, mapped value is the physical target" unless Andy wants (a) and (b) validated too.

### Not done
- D8 (`internal` visibility, `GetHomeAxes`) left alone: decision pending. D6 is closed in 10.5 except the wrapper getter choice.
- R4 / D9 motion-source gate, R3 for motion under way, Stage 3, 4, 5 unchanged (see 10.3).

## 10.5 Update 2026-12-28 11:00 - MountButtonBar and EffectiveAxisUpperLimitY

Build after the edits: successful. Tests NOT run. Nothing committed.

- **`MountButtonBar.razor` indentation: done.** Edits made through the edit tool had gone only into the open Visual Studio buffer and never reached disk (the tools cannot save an open document). The Flip SOP block (lines 63-73) was written to disk directly; BOM and CRLF verified; whitespace-only change.
- **D6 (part 1) done: public `EffectiveAxisUpperLimitY` removed** from the MountControl `SkySettings`. `Mount.GetHardwareLimits()` (`Mount.HardwareLimits.cs`) now adds `|Latitude|` to `AxisUpperLimitY` privately for Polar only, then applies the Left mirror as before. `HardwareLimitTests.cs` reads `GetHardwareLimits().UpperY` instead (latitude test and the home-within-limits message).
- **D6 (part 2) still open:** the wrapper getter `AxisUpperLimitY` returns the raw value (as after Stage 1), not the adjusted value HEAD returned.
- The stale items in 10.3 for `EffectiveAxisUpperLimitY`, `LimitType.Hardware`, the `IsTargetWithinLimits` wrapper and `MountButtonBar.razor` are closed; `GetHomeAxes` visibility (D8) remains.
- Lesson for next session: for any file open in Visual Studio, check the disk (`git status`, last write time) after an edit tool reports success.
