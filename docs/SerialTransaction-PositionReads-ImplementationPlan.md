# Serial Transaction and Position Reads - Implementation Plan

Last updated: 2027-01-01 13:55

> **Superseded:** the MoveAxis velocity stop confirmation (`ConfirmMoveAxisStopAsync`, `ReadMoveAxisPosition`, `MoveAxisStopConfirmSeconds`) described below has been removed and replaced by the GSServer stop handling. See section C5 of `SerialTransaction-Sequences.md`.

Prepared for Andy. Status: **PLAN ONLY - nothing implemented, nothing committed.**

Sources:
- `GSServer-serial-misalignment-review-2026-12-05.md`
- `GSServer-position-reads-docs-assessment-2026-12-05.md`
- Tagged GSServer docs `3-GSServer-CompareReadsWorkflow.md` and `4-GSServer-PositionReadsNewPlan.md` (headings and the R-table only)

## 1. Scope and constraints

| Constraint | Effect on this plan |
|---|---|
| No telemetry | No `LinkStats`, KPI histograms, transaction ids or quality-flagged snapshots. Evidence comes only from the existing `MonitorType.Data` log entries. |
| Do not touch the WiFi code | `SerialOverUdpPort`, WiFi recovery and UDP tuning are untouched. Its `DiscardInBuffer` is a no-op, so drain logic must use `ISerialPort.ReadExisting` only and work with any `ISerialPort`. |
| No position filters for advanced-command-set mounts | No `PositionFilter`, jump or confirm-by-agreement logic. Advanced mounts get correct *reads* (one atomic `:X10F`) instead of filtered ones. |
| Clean separation of concerns | See the layer map in section 3. Each phase changes one layer and does not push policy down into a lower layer. |
| No commits as part of this planning task | Implementation phases will each be committed later, per the workspace rule. |

## 2. Key finding: Alpaca is a pre-fix port

The Alpaca code has none of the GSServer fixes. There is no `DrainUntilQuiet`, no reply-outstanding tracking, no reply-shape validation, no combined `:X10F` poll, no limit debounce, no poll-failure counter and no serial recovery. The job is therefore to **build the Transaction layer correctly**, not to remove a filter. No filter is added.

### Gap analysis (Alpaca file references)

| Assessment item | Alpaca today | Gap |
|---|---|---|
| Final read after reply timeout | `Commands.ReceiveResponse()` (~1670) loops on `ReadExisting` until `readTimeout`, then gives up with no last read. | A complete reply can be lost to a host stall, then arrives as the late reply of the next command. |
| Drain before send | `CmdToMount` (~1479) calls `DiscardInBuffer`/`DiscardOutBuffer` each attempt. | Not read-based and not reliable on all ports. Late replies survive. |
| Host-stall awareness | None. Timeouts count into `_conErrCnt` (limit 50) and send `:K` to both axes. | A PC stall is treated as mount failure. |
| Reply shape validation | None. | A misplaced reply is accepted as data. |
| Dangerous side effects in transport | `CmdToMount` sends `K` to both axes and throws on a null reply when `ignoreWarnings` is false. The `!2` parser path sends `K` and sleeps 500 ms. | Transaction layer makes Motion decisions. A status read timeout stops the mount. |
| Combined position read | Advanced set uses single-axis `:X10003`/`:X20003`. `UpdateSteps`, `GetSteps`, `GetRawDegrees` and `GetPositionsInDegrees` do two reads. `GetPositionsAndTime` (`:X10F`, ~984) exists but is unused in the poll or motion paths. | Two reads per sample allow a reply swap. |
| Reads used only for "plotting" | `SkyWatcher.cs` ~281, 325, 628, 639, 716, 842 call `GetAxisPositionCounter` and discard the result. | A full transaction each time. On timeout they send `K` to both axes. |
| Stale or swapped base for slew | `AxisMoveSteps` (647) uses `GetAxisPositionCounter(axis) + movingSteps` in advanced mode. | A wrong reply gives a wrong slew target. |
| Precision GoTo read | `SkyPrecisionGoto` (`Mount.Motion.cs` ~670) re-reads `GetRawDegrees()` after the poll. A null read just breaks. | Redundant, per-axis, unhandled null. |
| Limit debounce | `CheckAxisLimits` (`Mount.Lifecycle.cs` 40) acts on a single sample. | One bad sample can stop tracking or park. |
| Poll failure handling | `UpdateSteps` (`SkyWatcher.cs` ~910) returns silently on NaN. `GetAxisStepsNaN` swallows every exception. `MountErrorHandler` (`Mount.Tasks.cs` 42) calls `MountStop()` for every error. | No counter, no staleness, no recovery, and every error is effectively a disconnect. |
| Position freshness | None. | A slew can be commanded from stale data. |
| Unbounded waits | `WaitUpdateMountPosition` (`Mount.cs` 1455) is already bounded. Return value ignored at `Mount.cs` 369, 1129 and `Mount.Tracking.cs` 389. | Small. |
| Extra serial traffic | `OnUpdateServerEvent` (`Mount.Serial.cs` ~748) reads controller voltage on every tick. | Alpaca-specific extra transaction per tick. |
| Test seam | No fake or delayed-reply serial port. `Commands` methods are internal and there is no `InternalsVisibleTo`. | Cannot test any of the above without a mount. |

Alpaca-specific differences from the assessment: `ReadTimeout` is 1000 in `appsettings.json` but `SkySettings.cs` (~1785) defaults to 5000 when the value is <= 0. Mounts are per-device instances (not static `SkyServer`). A Simulator queue (`SimQueue`) must remain unaffected. Assessment line numbers refer to GSServer, not Alpaca.

## 3. Layer ownership

| Layer | Owner | Responsibility | Must not |
|---|---|---|---|
| Transport | `ISerialPort`, `GsSerialPort` (`SerialOverUdpPort` untouched) | Bytes in and out. | Know commands. |
| Transaction | `Commands.CmdToMount`, `SendRequest`, `ReceiveResponse` (and a new `SerialTransaction` helper extracted from `Commands.cs`) | One outstanding command. Drain, send, receive, shape check, typed result. Host-stall classification. | Send `K`, sleep for motion, or decide to stop the mount. |
| Command-set adapter | `Commands` position, status and motion methods | Basic (`:j`) versus advanced (`:X10F`) selection, encode and decode. | Retry policy. |
| Device | `SkyWatcher` | Axis operations, cached steps callback. | Safety policy. |
| Mount, Safety and Consumers | `Mount.*` | Freshness, limit debounce, failure counting, recovery, stop decisions, goto logic. | Parse serial replies. |

Dependency direction is one-way: Mount -> Device -> Adapter -> Transaction -> Transport.

### 3.1 Error ownership per layer

The assessment's imperative: each layer handles only its own failure modes, and accurate lower-layer data means errors do not propagate upward. Fixing a fault at a higher layer than where it arises (as `PositionFilter` and `K`-on-timeout do) is the thing to avoid. Failures are assigned as follows, and every phase below is tagged with the layer it works in.

| Failure mode | Owning layer | Handled by | What goes up |
|---|---|---|---|
| Late, missing or extra bytes; reply belonging to an earlier command; host stall | Transport and Transaction | Final read, read-based drain, one outstanding command, stall-aware timeout (Phase 1) | Nothing, unless retries are exhausted |
| Wrong reply length or shape | Transaction | Shape table, drain and resend (Phase 1) | Nothing, unless retries are exhausted |
| Retries exhausted, mount `!` code, lock timeout | Transaction | Typed result (Ok, Timeout, Rejected, LinkDown, LockTimeout). No `K`, no sleep, no `MountConnected` change (Phases 1-2) | The typed result only |
| Command may or may not have taken effect | Device (using Adapter status read) | Status confirmation where the command has a checkable effect (Phase 2) | Confirmed success or a failure |
| Basic-set pair built across a resync | Adapter | Bracketed pair restarts from axis 1 on any retry (Phase 3) | One good pair or a failure |
| Position-read failure | Device | Returns a typed failure instead of NaN (Phase 2) | Failure to Mount |
| Consecutive poll failures, stale position, link considered down | Mount (safety and link policy) | Failure counter, freshness watchdog, error classification (Phase 4) | Server-visible error or disconnect |
| Limit reached | Mount (safety) | Debounce keyed to new positions (Phase 4) | Stop, park or log |

Rule for reviewers: a lower layer never makes a Motion or Safety decision, and an upper layer never compensates for a lower-layer fault by inspecting values (no value filters on advanced mounts).

## 4. Phases

Each phase should be a separate commit. Baseline `run_build` must pass before every phase and again after.

### Phase 0 - Test seam and fault-injection serial port

Goal: make every later behaviour testable without a mount.

1. Add a `FaultInjectingSerialPort : ISerialPort` in `GreenSwamp.Alpaca.MountControl.Tests` (scripted replies; delay, drop, truncate, noise, swap replies for two commands; throw on `Write`; host-stall injector that blocks the reader for N ms).
2. Add `InternalsVisibleTo` (decided, Q5) from `GreenSwamp.Alpaca.Mount.SkyWatcher` and `GreenSwamp.Alpaca.Shared` (where needed) to `GreenSwamp.Alpaca.MountControl.Tests`, so tests can inject the fake `ISerialPort` into `Commands` and call its internal methods. Note the SkyWatcher assembly is strong-named (`SignAssembly`), so the attribute needs the test assembly's public key, which means the test project must be signed too. Check this at the start of the phase.
3. Seed tests that document **current** behaviour (late reply misattributed, `K` on timeout) so later phases flip them.

Acceptance: tests run in the existing xunit project against `Commands` with no hardware; Simulator tests unaffected.

### Phase 1 - Transaction-layer correctness (Transaction layer only)

Files: `Commands.cs` (`CmdToMount`, `SendRequest`, `ReceiveResponse`).

1. **Final read** after the timeout loop in `ReceiveResponse` (assessment R1).
2. **Read-based drain** before each send: loop `ReadExisting` until quiet for a short window, capped. Uses `ISerialPort` only, so it is independent of the transport (WiFi untouched). Keep `DiscardInBuffer`/`DiscardOutBuffer` as an extra, not as the mechanism.
3. **One outstanding command**: mark reply outstanding on send, clear when the `\r` is read, and force a drain if a previous reply was abandoned.
4. **Stall-aware timeout**: take `Stopwatch` ticks before `Write` and after `\r`. If elapsed is well above `ReadTimeout` (about 1.5x), classify it as a host stall: do a final read, then retry without incrementing `_conErrCnt`.
5. **Reply shape validation**: per-command table (`j`, `X`+sub-command, status, etc.) of expected `=` or `=`+N hex digits. `!` replies are always valid. Unknown commands are accepted and logged once per session. Mismatch means drain and resend, not an accepted value.
6. **Typed result** (Ok, Timeout, Rejected, LinkDown, LockTimeout) returned from an internal `TryCmdToMount`. The existing `CmdToMount` wrapper maps it to today's null or exception so callers can migrate gradually.
7. Count `_conErrCnt` per failed command, not per attempt.
8. **Retry rule: inquiries only** (docs 1-3, `IsInquiry`). Verified gap: `CmdToMount` resends *every* command up to 11 times when the reply is empty, including motion and set commands (`J`, `G`, `I`, `S` and others), so a lost reply can repeat a move. Add an `IsInquiry` list (status, version, position, voltage, `X` reads) in the Adapter. Inquiries are resent. Non-inquiry commands are sent once; after a failure the result is a typed failure, with the status check in Phase 2. Stop commands (`K`, `L`, `X0504`) are always safe to resend.
9. **`!` replies are complete replies, not empty ones.** Verified gap: `ReceiveResponse(axis, command, data)` returns null for a `!` reply (except the workarounds), so `CmdToMount` treats it as no reply and resends the command up to 11 times (for `!2` that means a `K` and a 500 ms sleep on each repeat). A `!` reply ends the transaction with a typed Rejected(code). Keep the field-proven workarounds exactly as they are: `!` and `!0` for `q` and `W` return `=000000` (EQ6-R), `!0` for `O` returns `!0`, `!8` returns `!8`.
10. **Extra data after a valid reply** (doc 2, doc 1 step 8): after a valid reply, read for about one character time plus 2 ms. Extra data means the reply may belong to an earlier command, so discard it and treat it as a failed attempt (inquiries only are resent, per item 8).
11. **Poll uses one attempt** (doc 1, `PollAttempts = 1`): the position poll must not loop 11 times; the next timer tick is the retry. Confirm the current `UpdateSteps` path and set the attempt count to 1 for the poll. Stop replies are read like any other reply, so the reply-outstanding state is never left set after a stop.

Tests: delayed reply, stall, swapped replies, truncated or noisy reply, reply arriving after timeout.

Acceptance: no late reply is ever returned for a different command in the fault-port tests. Basic-set `:j` swap is prevented by the quiet line and one-reply-per-command guarantee, with no position filter.

Risk: stricter drain adds latency. Measure on the Simulator and a real mount.

### Phase 2 - Remove dangerous side effects

Goal: Transaction layer no longer makes Motion decisions.

1. Remove the `K` to both axes in `CmdToMount` on a null reply. Replace with a typed failure that the caller or Mount layer handles.
2. Remove the `K` plus 500 ms sleep from the `!2` branch in the reply parser. Return a typed Rejected(`NotStopped`) and let `SkyWatcher` (Device layer) decide (stop then retry) where the command semantics require it.
3. `GetAxisStatus`: make status reads retry once and not stop the mount. Null-check `response[2]` on the basic path. `SkyIsAxisFullStop` returns a "unknown" result on a transient failure instead of throwing.
4. `GetAxisPositionCounter` basic path: after 3 failures throw `ErrNoResponseAxisN`, not `StringToLong(null)`.
5. `GetAxisStepsNaN`: stop swallowing every exception. Return a typed failure so the caller can count it (used in Phase 4).
6. Null-safe `GetRawDegrees()` in `SkyPrecisionGoto` and the `MountConnect` position loops.
7. **Status check after a failed non-inquiry command** (assessment first group, doc 3 `R7`). In the Device layer, after a typed failure from a command with a checkable effect, read axis status once: stop (`K`, `L`, `X0504`) expects full stop, start motion (`J`) expects running, slew-to expects slewing. If the status shows the command took effect, return success. Otherwise resend once (never for motion beyond one resend), then fail. A failed stop is reported to the Mount layer as a typed failure, not retried inside the Transaction layer. This replaces the `K` that `CmdToMount` sends today.

Acceptance: a single dropped status reply no longer sends `K` or stops a slew. Existing stop paths (`AxisStop`, `AxisStopInstant`) are unchanged.

Risk: callers that relied on `K` on failure. Review each of the `ignoreWarnings == false` call sites before removal.

### Phase 3 - Atomic position reads for advanced mounts

Applies only when `SupportAdvancedCommandSet && AllowAdvancedCommandSet`. The basic path stays `:j` and is untouched except for Phase 1.

1. Add one adapter read built on `GetPositionsAndTime`'s `:X10F` (single transaction, both axes, 33-char reply `=RRRRRRRRDDDDDDDDTTTTTTTTTTTTTTTT`). Validate shape in Phase 1's table.
2. Route **every** advanced-mode position read through it: `UpdateSteps`, `GetSteps`, `GetPositionsInDegrees`, `GetAxisPositionCounter`, `GetAxisPosition`, `GetAxisPositionNaN`, `GetAxisPositionDate`, `GetStartupPosition`, and the `AxisMoveSteps` pre-read.
3. Remove the "read for plotting" calls (`SkyWatcher.cs` ~281, 325, 628, 639, 716, 842) or replace them with the last cached poll value. If they only exist to set `LastJ1RunTime`/`LastJ2ARunTime`, check each consumer first.
4. `SkyPrecisionGoto`: use the position the poll just produced (`_actualAxisX/Y`) after `WaitUpdateMountPosition`, not a fresh `GetRawDegrees()`.
5. `SkyGoTo` RA pre-correction read (`Mount.Motion.cs` ~446) uses the atomic read.
6. **No filter, no jump rejection, no confirm-by-agreement** on any of these.
7. **Capability probe and runtime fallback** (doc 2, doc 4 `4.5`). Alpaca sets `SupportAdvancedCommandSet` from the `:e` reply only. At connect, after that rule selects advanced, send one `:X10F` and require a valid 33-character reply; a `!0` or invalid reply downgrades to basic and is logged. Three consecutive `!0` or invalid-shape `:X10F` replies in a session step the poll to per-axis `:X10003` and then to basic, logging each step. Keep the existing capability rules (3.22 threshold, AZ-GTi below 3.40, `0x038207` exclusion) unchanged.

Tests: fault port swapping the `:X10F` reply with another reply (shape rejected, never accepted), and a test that an advanced mount never issues two separate single-axis position reads per sample.

Acceptance: one serial transaction per position sample on advanced mounts.

Risk: firmware that does not support `:X10F`. Keep the existing capability gate and the basic path as fallback.

#### Phase 3b - Basic command set (`:j`), mounts without `:X10F`

What the documents say (checked): the assessment (sections 5.3, 9.2, 9.3 and `R4`) does **not** require a filter. It states the preferred fix for the basic set is at the Transaction layer: one outstanding command, a quiet line before each send, and the bracketed pair from `2-Ideal-PositionReadsWorkflow.md` ("Basic set: bracketed pair"). It says the confirm-by-agreement filter is only worth keeping "for the basic set only ... if the bracketed pair is not implemented", and `R4` says that if any filter is retained it must (a) run only on the classic or single-axis path, (b) use the max slew rate as its limit, (c) confirm on 2 samples and (d) never leave position waiters unreleased on a rejection. Your instruction (no filters for advanced-capable mounts) is consistent with this, because the filter is only ever a basic-set candidate.

1. **Bracketed pair** in the Adapter (`GetAxisStepsNaN` basic branch and the other `:j` pair reads): read axis 1 then axis 2, each stamped with `Stopwatch` ticks. A retry of either read restarts the pair from axis 1, so a pair never spans a resync. If the gap between the two reads exceeds about two round trips, re-read the pair once and otherwise return a typed failure. No quality flag is published.
2. Rely on Phase 1 (quiet line, one outstanding command, shape validation) as the primary swap defence. The basic path gets the same transaction guarantees as the advanced path.
3. **Decision gate for a filter:** add nothing in this phase. After Phases 1 and 3b are in, run the fault-port swap tests and a real basic-mount session. Only if swaps still get through, add a basic-set-only filter in the Device layer, constrained to `R4`: classic path only (gated on `!(SupportAdvancedCommandSet && AllowAdvancedCommandSet)`), limit from the configured max slew rate times elapsed time plus margin, confirm on 2 samples, and always release `WaitUpdateMountPosition` waiters on rejection. It must not be reachable from the advanced path. See open question Q7.
4. A mount that supports the advanced set but has `AllowAdvancedCommandSet` off is treated as basic (same gate as the existing command selection).
5. If the advanced path ever falls back at runtime to single-axis or basic reads (Phase 3 item 7), the fallback uses the bracketed pair and does not enable a filter.

Tests: fault port swaps the `:j1` and `:j2` replies (never accepted as a pair), a retry mid-pair (pair restarts), a long gap between reads (re-read).

### Phase 4 - Mount-layer consumers: failure handling, freshness, debounce

Files: `Mount.cs`, `Mount.Serial.cs`, `Mount.Lifecycle.cs`, `Mount.Tasks.cs`, `SkyWatcher.cs` (`UpdateSteps`).

1. **Poll failure counter** in `UpdateSteps`/`OnUpdateServerEvent`: consecutive failures only (host stalls and shape rejections from Phase 1 do not count). After N consecutive failures raise a Mount-layer error. Do not call `MountStop` on the first.
2. **Freshness watchdog**: record the time of the last accepted position. If a slew or axis move is in progress and the position is older than about 2-3 s, stop the axes (Mount layer decides, using the existing stop commands).
3. **`CheckAxisLimits` debounce** (decided, Q3): require the limit condition on consecutive *new* position updates (keyed to `ReceiveSteps`, not timer ticks) before `HandleLimitAction`. Two samples is the GSServer precedent. A debounce keyed to ticks would count the same stale position twice.
4. **`MountErrorHandler` transient/fatal handling** (decided, Q4): classify errors from the Transaction layer's typed result.
   - **Transient** (log, count, retry on the next tick, no `MountStop`): Timeout, Rejected, LockTimeout, a host stall, and any single failed poll. Retries are bounded by the consecutive-failure counter in item 1.
   - **Fatal** (recovery, item 7, is DEFERRED so these go to `MountStop()` for now): port closed or I/O exception, the consecutive-failure limit reached, `ErrTooManyRetries`, or a stale position beyond the watchdog limit.
   - If recovery is not possible or fails, the existing `MountStop()` path runs as today. Map each existing `MountErrorHandler` case to one of these classes when implementing, and keep today's behaviour for any case not clearly transient.
5. Check the ignored return value of `WaitUpdateMountPosition` at `Mount.cs` 369, 1129 and `Mount.Tracking.cs` 389. Handle `false` explicitly (log and skip, do not use stale data).
6. **Controller voltage every 5 seconds** (decided, Q2). Finding: the low-voltage flag is **not** read on each tick today. The per-tick call in `OnUpdateServerEvent` (`Mount.Serial.cs` ~771) is only the `:q` voltage query (`SkyGetControllerVoltage`). The flag comes from the axis status word (`Commands.cs` 591 advanced, 618 basic), is copied by `SkyWatcher.GetAxisStatus` (line 973), and is therefore refreshed only when something calls `GetAxisStatus` (goto, pulse and stop-confirmation status loops). Between slews it can be stale indefinitely.
   - Replace the per-tick `:q` read with a `Stopwatch`-based 5 s cadence in the Mount layer.
   - On the same cadence, add one status read of Axis1 (ignore-warnings style, typed failure, no `K`) so the flag is genuinely refreshed. A failure on either read is transient and keeps the last known value.
   - Pre-existing issue to fix with this item: `SkyWatcher.LowVoltageEventState` raises the event on any change (including true to false) and `Mount.OnLowVoltageEvent` (`Mount.Init.cs` 85) always sets the flag true and never clears it. The flag should follow the status bit.
7. **DEFERRED by Andy (2026-12-05 19:00): not implemented in Phase 4.** The close/reopen, USB disconnect/reconnect and queue pause/restart choices are too large to settle here. The legacy GSServer recovery strategies must first be assessed, and then partially ported, as a separate piece of work with its own design. Until then a fatal error keeps today's `MountStop()` behaviour. The text below is the original outline (decided, Q6), kept as input to that assessment, not as an agreed design. **Minimal serial recovery**, COM ports only, in the Mount layer (it owns the link and the policy):
   - Trigger: fatal class from item 4 on a `GsSerialPort` connection. WiFi/`SerialOverUdpPort` connections skip recovery and behave as today (clean disconnect), so the WiFi code is not touched.
   - Steps: one best-effort stop of both axes using the existing stop commands (no retry loop, no SafeStop rounds), close the port, reopen the same port (up to 3 tries, about 1 s apart, reusing the `OpenSerial` path), re-initialise the `Commands` transport, and validate with one `:X10F` or `:j` position read plus a controller version query. Re-run the Phase 3 capability probe, and apply the doc 1 power-loss check: fail the recovery if either axis reports not initialised (the `Initialized` status bit, `Commands.cs` 590/616) or both step counts are exactly 0, with a "mount lost power, reconnect" message.
   - On success: resume polling. Any slew or goto that was in progress is reported as aborted (as the Mount layer does for a stop today). Tracking restore is left to the existing tracking logic, and no GSServer-style recovery ladder, background stop retries or power-check is added.
   - On failure: `MountStop()` as today.
   - Design detail to settle at implementation time: the queue holds the port, so the command queue must be paused or restarted around the reopen.

Acceptance: single bad sample cannot stop tracking. Tests with the fault port show a stale position triggers the watchdog. Transient failures do not disconnect. A simulated COM failure recovers without user action, and a WiFi failure still disconnects cleanly. The low-voltage flag is refreshed at least every 5 s and clears when the status bit clears.

### Phase 5 - Measurement and optional mount-timer checks

Prerequisite: use existing `MonitorType.Data` logging only (no new telemetry).

1. Measurement exercise on real advanced mounts: 1000+ `:X10F` replies, check clock drift, `:X10006` (PP `06`) frequency, and a power-cycle for clock reset behaviour.
   - Protocol facts (Extended Command Set v1.17, sections 2.8 and 2.11): the `:X10F` timer is 64 bit, in microseconds, most significant byte first, starting at 0 at power-up. `0B` can set it and PP `06` reports the frequency (normally 1 MHz).
   - Decision (Andy, 2026-12-05): every timer use is a difference between two readings, so absolute clock drift does not matter. Drift over many hours is very small and is ignored. T1 uses a 0.1% allowance on the host interval so drift stays irrelevant over long gaps.
2. If the data supports it, add Transaction-level reply validators using the mount timer: T1 reply sampled after the send (needs host to mount offset estimate), T2 strictly newer than the last accepted, T5 clock not stepping backwards. These bind a reply to its request and are not position filters.
3. `ConfirmMoveAxisStopAsync` / `ReadMoveAxisPosition` (`Mount.Lifecycle.cs` ~355-460): use the mount timestamp as the time base for the velocity check instead of host send times (see section 4A).
4. **T3 velocity plausibility** (approved, Q1), advanced `:X10F` path only. Placed in the Device layer (`SkyWatcher.UpdateSteps`), not in Transaction, because it judges a value, not a reply.
   - Check each axis against the mount-timer delta-t between consecutive accepted samples, using a coarse limit: the configured maximum slew rate times the mount delta-t plus a margin. This is a gross-corruption guard, not a tight tracker.
   - On failure: re-read once. If the re-read also fails, return a typed failure (a transient poll failure under Phase 4) and keep the last accepted position. No confirm-by-agreement, no baseline reset and no source tagging.
   - A rejection must release `WaitUpdateMountPosition` waiters (the GSServer stall) and must not count towards the freshness watchdog beyond the normal staleness age.
   - On by default (decided). The measurement in item 1 is used to confirm the margin and the mount-timer reliability before release, and a setting allows it to be switched off.

Acceptance: validators reject replies in the fault port without false rejects over the recorded real data.

### Phase 6 - Tuning and review

1. Experiment with `AboveNormal` priority on the `CommandQueueBase` consumer thread, and on the pulse-guide worker (`SkyWatcher.AxisPulse` runs on a default-priority `Task.Run`; GSServer's pulse worker is `AboveNormal`). Measure before keeping either.
2. Link-derived timeouts (wire time at baud plus measured latency, capped at `ReadTimeout`) as an opt-in, and review the 1000 versus 5000 ms `ReadTimeout` default mismatch. Deferred (Andy, 2026-12-06): the recommended link speed is 115,200 baud, where all current constants were measured; build a baud-derived `ReplySpinTime` only if a 9600 session log shows late replies.
3. Document environment mitigations (USB latency timer, separate controller, cable) in the user guide.
4. Re-assess a single I/O owner thread only if Phase 0-4 field results still show misalignment.

## 4A. Motion touch points

The documents name pulse guiding, MoveAxis, `SkyPrecisionGoto` and the hand controller as places where a bad or late reply becomes a motion error. The first draft covered `SkyPrecisionGoto` fully but only touched the others indirectly. Each is reviewed below against the Alpaca code, with the layer that owns the fix.

| Touch point | What the code does today | Risk | Fix and phase | Layer |
|---|---|---|---|---|
| **Pulse guiding** (`SkyWatcher.AxisPulse`, `Mount.Tracking.cs` 506-661, `Mount.HandController.cs` `HcPulseMove`) | `SkyAxisPulse` is queued, but `AxisPulse` then runs on `Task.Run` and calls `_commands.*` directly, outside the queue consumer. It contends with the queue for the `Commands` lock (6 tries of 50 ms, then a null "Thread Lock Timeout"). On the basic set it calls `GetAxisStatus` (non-ignore-warnings), so a timeout sends `K` to both axes mid-guide. The `finally` block restores the tracking rate, and a lost restore leaves the mount at the guide rate. `UpdateSteps()` is called from the pulse thread. Pulse start time is `LastI1RunTime`, a host time stamped in `SendRequest`. | Wrong guide duration, mount left at guide rate, both axes stopped by a status timeout. | **P1:** typed LockTimeout, and `LastI1RunTime` stamped immediately before `Write`. **P2:** basic-set status read in the pulse path no longer sends `K`. The tracking-rate restore in `finally` retries once and, if it still fails, reports a typed failure to the Mount layer (which re-applies tracking). A LockTimeout on the pulse *start* aborts that pulse and is logged. **P3:** the post-pulse `UpdateSteps()` uses the atomic read. **P6:** pulse thread priority experiment. The pulse architecture is not changed (no guide lane, no single I/O thread). | Transaction (P1), Device (P2, P3), Mount (restore failure policy) |
| **MoveAxis stop confirmation** (`Mount.Lifecycle.cs` 380-460, `SkyAxisSlew` at `Mount.cs` 747/777) | Samples one axis every 200 ms through `SkyGetAxisPositionDate`, a single-axis read stamped with the host send time. Needs 3 stable velocity samples inside 5 s (was 15 s; changed 2026-12-06, `MoveAxisStopConfirmSeconds`, measured 1.24 s). **Any** failed read, a non-increasing timestamp, or a 5 s timeout throws and sets `_slewException` while keeping stopping pending. | A single transient failed read, or two host timestamps that tie or go backwards under load, ends confirmation with an error. Host send times include queueing and logging jitter, which adds velocity error. | **P2/P4:** tolerate transient read failures inside the 5 s window (count them, abort only on the fatal class). **P3:** read both axes with one `:X10F` and take the time from the same reply. **P5:** use the mount timer as the time base (this removes the non-increasing-timestamp case). Basic set keeps the host time from the bracketed pair midpoint. | Mount (policy), Adapter (read and time) |
| **`SkyPrecisionGoto` / `SkyPulseGoto`** (`Mount.Motion.cs` ~580-860) | Both wait for a poll with `WaitUpdateMountPosition(5000)` (bounded, throws on timeout), then re-read with `GetRawDegrees()` (lines 670 and 819). Corrections use the read value. | The re-read is a second, unfiltered, per-axis read outside the poll. A null read breaks silently in precision goto. | **P3:** use the position the poll just produced (cached `_actualAxisX/Y`) instead of `GetRawDegrees()`. **P2:** null-safe handling where a read is still needed. **P4:** treat a `false` wait as a transient failure with a logged skip, not use of stale data. | Mount |
| **Hand controller** (`Mount.HandController.cs` 222-256, 505-615, 685-760) | `GetRawSteps(0/1)` single-axis reads record `StepStart`/`StepEnd`. Their difference (`StepDiff`) feeds the Dec anti-lash history (`_hcPrevMovesDec`) which sizes the next `SkyAxisMoveSteps`. The anti-lash waits spin on `SkyIsAxisFullStop` for up to 2 s with no delay between transactions. A status timeout sends `K` to both axes. | A late or swapped reply gives a wrong `StepDiff`, so wrong anti-lash steps on the next move. The tight status loop floods the serial line during the move. | **P3:** `GetRawSteps(axis)` on advanced mounts returns the axis from an atomic `:X10F` read (or the cached poll value where it is fresh). **P2:** status loop uses ignore-warnings status, no `K`. **P4:** add a short delay (for example 50 ms) between status polls in the anti-lash loops, and treat a failed position read as "no anti-lash sample" rather than recording a bad `StepDiff`. | Adapter (P3), Device (P2), Mount (P4) |
| **Hand controller pulse moves** (`HcPulseMove`, `Mount.HandController.cs` ~450-490) | Loop calls `PulseGuide(...)` repeatedly, then cancels the RA and Dec pulse tokens. | Same pulse path as above. | Covered by the pulse guiding row. No separate change. | Device |

No position filter is added at any of these touch points on advanced mounts.

## 5. Explicitly not doing

- Telemetry, KPI histograms, transaction ids, quality-flagged snapshots, source-tagged samples.
- Any change to `SerialOverUdpPort` or WiFi recovery.
- `PositionFilter`, jump limits or confirm-by-agreement for advanced-capable mounts. For basic-set mounts a filter is not planned either; it is only a conditional fallback after measurement (Phase 3b, step 3), subject to Q7.
- Value-based compensation for Transaction-layer faults at any higher layer.
- GSServer SafeStop rounds, background stop retries, tracking restore after recovery, a recovery ladder or power-check, and the pulse-guide lane (from doc 4). Phase 4 item 7 (COM reopen) is DEFERRED by Andy (2026-12-05) pending an assessment of the GSServer recovery strategies.
- Changes to the Simulator queue.

## 6. Decisions and open questions

### Decided by Andy

| # | Question | Decision | Where applied |
|---|---|---|---|
| 1 | T3 plausibility check | Acceptable under the no-position-filter rule | Phase 5 item 4 |
| 2 | Voltage read | Every 5 s. Confirm the error flag is read per tick: **it is not** (see Phase 4 item 6) | Phase 4 item 6 |
| 3 | Limit debounce | Add | Phase 4 item 3 |
| 4 | `MountErrorHandler` | Transient/fatal handling with retry | Phase 4 item 4 |
| 5 | Test seam | `InternalsVisibleTo` | Phase 0 item 2 |
| 6 | Serial recovery | Minimal, COM only (DEFERRED 2026-12-05, see Phase 4 item 7) | Phase 4 item 7 |
| 7 | Basic-set filter | Stays as a measured fallback only | Phase 3b item 3 |
| 8 | Extra Axis1 status read every 5 s with the voltage read | Acceptable | Phase 4 item 6 |
| 9 | Low-voltage latch | Fix it | Phase 4 item 6 |
| 10 | T3 default | On by default, with a setting to disable | Phase 5 item 4 |
| 11 | 50 ms delay in hand-controller anti-lash status loops | Acceptable | Section 4A |

### Remaining questions for Andy

None open. Items still to verify against the code at implementation time are listed in the phases (for example the `MountErrorHandler` case mapping and the queue pause around a port reopen).

## 7. Order and dependencies

Phase 0 -> 1 -> 2 -> 3 -> 4 -> 5 -> 6. Phase 3 depends on the shape table from Phase 1. Phase 4 depends on the typed failures from Phase 2. Phase 5 depends on Phase 3 and on field measurement.

## 8. Review against the source documents

This section records a full read of the tagged documents `1-` to `4-` (all four read in full) and both assessments, checked against the Alpaca code. Status: **Covered** (in a phase), **Excluded** (by Andy's constraints), **Deferred** (assessment advises later), **Added** (found missing in this review and now in a phase), **Question** (needs Andy).

### 8.1 Recommendations R1-R10 (doc 3)

| R | Recommendation | Status | Note |
|---|---|---|---|
| R1 | Safe stop with confirmation, including on recovery failure | **Question (Q-A)** | Not excluded by Andy. Docs rank it first and call safety the priority. I had left it out following the assessment's advice to do it after Transaction-layer fixes. Phase 2 item 7 and Phase 4 item 7 cover the pieces that avoid false stops, but no confirmed multi-round stop exists in this plan. |
| R2 | Link-derived timeouts | Covered (Phase 6), COM only | WiFi/UDP floor excluded. Assessment 10 warns derived timeouts must be stall-aware, which Phase 1 item 4 provides. |
| R3 | WiFi reconnect | **Excluded** | Andy: do not touch WiFi code. |
| R4 | Precision GoTo reads | Covered (Phase 3, section 4A) | Uses the poll's data instead of a filtered re-read, per the assessment. |
| R5 | Expected-reply table | Covered (Phase 1 item 5) | |
| R6 | Small fixes (`_conErrCnt`, typed lock timeout, no null to `StringToLong`) | Covered (Phase 1 items 6-7, Phase 2 item 4) | |
| R7 | Status check after failed non-inquiry command | **Added** (Phase 2 item 7) | Was missing from the earlier draft. |
| R8 | KPI telemetry and fault port | Fault port covered (Phase 0); telemetry **Excluded** | Existing `Data` monitor entries only. |
| R9 | Single I/O owner with stop and guide lanes | Deferred (Phase 6 item 4) | Assessment: not justified until measured. Pulse guiding keeps its current thread model. |
| R10 | Immutable snapshot with quality flag | Deferred / not planned | Assessment: contrary to the layering imperative. The Mount layer keeps its existing update path. |

### 8.2 Other items found in the documents

| Item (source) | Status | Where |
|---|---|---|
| Retry inquiries only; non-inquiry never blindly resent (docs 1-3) | **Added** | Phase 1 item 8. Verified Alpaca resends everything. |
| `!` replies are complete, handled by code (docs 1, 2) | **Added** | Phase 1 item 9. Verified Alpaca turns `!` into null and retries. Workarounds preserved. |
| Extra data after a valid reply (doc 2) | **Added** | Phase 1 item 10 |
| Poll uses one attempt (doc 1) | **Added** | Phase 1 item 11 |
| Read stop replies (doc 3 weakness) | **Added** | Phase 1 item 11 |
| Capability probe with `:X10F`, runtime fallback X0F to X0003 to basic (docs 2, 4 `4.5`) | **Added** | Phase 3 item 7 |
| Power-loss check on recovery (doc 1) | **Added, but DEFERRED with Phase 4 item 7** | Phase 4 item 7 |
| Stale position during commanded motion stops axes after about 2 s (docs 2, 4) | Covered | Phase 4 item 2 |
| Limit debounce, one sample while slewing (docs 1, 3) | Covered (Q3 decided) | Phase 4 item 3. Confirm the one-sample-while-slewing rule is kept when implementing. |
| Plausibility from commanded motion (doc 4 `4.4`) | Covered in part | T3 (Phase 5 item 4) uses a coarse limit. It may use the commanded rate where known, which is an implementation refinement. |
| Fault-injection tests per fault-table row (doc 2) | Covered | Phase 0, and tests listed per phase |
| Fallback settings as escape hatches; hardware matrix; safety drills; tester log replay (doc 4 verification rules) | **Added** | Section 9 |
| `GsSerialPort.Write` reopen-once (doc 3 keep-list) | Gap | Not in Alpaca (`GsSerialPort` is a plain `SerialPort` subclass). Not added to the transport; a Mount-layer reopen (Phase 4 item 7, DEFERRED) would cover it, which keeps transport free of recovery policy. |
| PC sleep or hibernate stop (`ThrowIfPowerSuspended`, `TrySendSuspendStop`) (docs 1, 3) | **Question (Q-B)** | No equivalent exists in Alpaca. |
| Reset-read agreement after a filter reset (doc 4 `4.6`) | Not applicable | Depends on `PositionFilter`. |
| Link state in the UI, retry count 11 to 3, baud auto-detect (doc 4 `4.6`) | Not planned | Optional items. Retry count change would need field data, which needs the telemetry that is excluded. |
| IsValidReply shapes and `IsInquiry`, capability rules, `!` table, monitor log format (doc 3 keep-list) | Covered | Kept or extended in Phases 1 and 3. The monitor format is unchanged. |

### 8.3 Questions arising from this review

- **Q-A (decided: include safe stop):** Andy: "A include safe stop". Safe stop (R1) is added as a new Phase 4b, after Phase 4: on fatal link failure or stale position during commanded motion, send stop to both axes in rounds, confirm with a status read, then continue after a COM reopen. The detailed design (round timing, owner layer, interaction with the queue) is written and agreed before Phase 4b starts. It replaces the best-effort stop in Phase 4 item 7.
- **Q-B (decided: not included):** Andy: "B do not include sleep or hibernate". No suspend handling is planned.

### 8.4 Implementation status

- **Phase 0: done** (committed). `FaultInjectingSerialPort`, `InternalsVisibleTo` from SkyWatcher to the test project (test project now signed with the SkyWatcher `ASCOM.snk`), and three seed tests in `CommandsTransactionCharacterisationTests` (current behaviour: motion commands resent 11 times then `K` to both axes; a late reply is accepted by the next attempt). The `CarouselSettingsServiceTests.FirstRun_SeedsDefaultFile` test fails with and without these changes and is unrelated.

- **Phase 1: done** (committed). All in `Commands.cs` (Transaction layer): `TryCmdToMount` returns a typed result (Ok, Timeout, Rejected, LockTimeout) and `CmdToMount` maps it to the old null or exception; final read after the timeout; `_replyOutstanding` with a read-based quiet-line drain (100 ms quiet, 500 ms cap) before a resend; stray data before a send also triggers the drain; reply-shape check for `j` (6 hex), `X0003` (8 hex) and `X0F` (32 hex), the shapes documented in doc 1, and other commands accepted and logged once; `IsInquiry` (a-j, q, s, D, X00xx, X0F) and stops resent, every other command sent once; `!0` to `!9` end the transaction as Rejected, a bare `!` or `!A` is treated as line noise; extra data after a reply discards and resends an inquiry, and is logged and accepted for a non-inquiry; host-stall retries (up to 3) do not use an attempt; `_conErrCnt` counts failed commands; `GetAxisStepsNaN` (the poll) makes one attempt. The seed tests were replaced by `CommandsTransactionTests`.
- **Phase 1 deviations and notes:** (1) `LinkDown` is not a result yet; serial exceptions still throw as before, and Phase 4 classifies them. (2) The reply-shape table holds only the three documented shapes, because other shapes need captured replies from real mounts. (3) The `K` to both axes on failure and the `!2` `K` plus 500 ms sleep are unchanged; they are Phase 2. (4) A rejected reply resets `_conErrCnt`. (5) `D` is classed as an inquiry from the Alpaca code (`GetSiderealRate`); it is not in the GSServer list. (6) The always-on part of the drain is one immediate read plus the existing discards, so there is no extra wait on a healthy line.
- **Phase 1 accepted deviation from section 9 rule 2 (decided by Andy 2026-12-05 17:01):** the timings that Phase 1 added are hard-coded constants in `Commands.cs` (`ExtraDataWindow` 3 ms, `ResyncQuietTime` 100 ms, `ResyncMaxTime` 500 ms, `MaxStallRetries` 3, `MaxCommandAttempts` 11), with no setting to restore the pre-Phase-1 behaviour. This is accepted for now. Adding settings would touch about 10 files across Settings, MountControl, SkyWatcher, the JSON templates and the schema, and the UI. Revisit if hardware testing shows a latency problem; the restore options would be `ExtraDataWindowMs` (0 = off) and `ResyncQuietTimeMs`.
- **Phase 2: done** (committed after review). Transaction layer (`Commands.cs`): the `K` to both axes on a failed command is removed; the `K` plus 500 ms sleep on `!2` is removed; `GetAxisStatus` throws `ErrNoResponseAxisN` on a missing or short reply (both command sets) instead of indexing null; `GetAxisPositionCounter` (basic) throws `ErrNoResponseAxisN` instead of parsing null; new `TryGetAxisSteps` returns a typed `TransactionStatus` (new `BadReply` value) and `GetAxisStepsNaN` wraps it, so the poll no longer swallows serial exceptions (`UpdateSteps` already catches and logs). Device layer (`SkyWatcher.cs`): `RunWithStatusCheck` implements R7 for `AxisStop`, `AxisStopInstant` and every `StartMotion` call except the two pulse-guide sites: after a no-response failure it reads axis status once, accepts the command if the effect is visible (full stop for stops, not full stop for `J`), otherwise resends once, then lets the failure propagate. Mount layer: the two slew pre-correction blocks in `Mount.Motion.cs` that read both axes now check both for NaN; the other `GetRawDegrees` callers were already null-safe.
- **Phase 2 deviations and notes:** (1) The extra status-read retry in plan item 3 is not added: inquiries (including `f` and `X0001`) already get 11 attempts in the transaction layer, so a second retry only lengthens the failure. (2) `SkyIsAxisFullStop` returning "unknown" instead of throwing is deferred to Phase 4, where the Mount layer gets transient/fatal handling; today a failed status read still throws to `MountErrorHandler` (which stops the mount). (3) `!2` is a plain Rejected like the other `!` codes; a separate NotStopped value has no consumer yet and is deferred to Phase 4. (4) Status check was not added to the two direct `_commands.AxisStop`/`StartMotion` pairs in the pulse-guide code (`SkyWatcher.cs` ~404-407 and ~458-461); pulse guiding is Phase 4A territory. (5) Slew-to (`J` after goto setup) is covered by the `StartMotion` check; `AxisMoveSteps`/`SetGotoTargetIncrement` are not separately checked. (6) After this change a failed non-inquiry command no longer stops either axis from the transaction layer; the Mount layer's existing `MountErrorHandler` `MountStop` is now the only stop on an error.
- **Phase 3: done** (committed, awaiting review). Transaction layer (`Commands.cs`): new `PositionSource` (Atomic `:X10F`, SingleAxis `:X10003`, Basic `:j`); on an advanced mount every position sample is one `:X10F` transaction decoding both axes (signed 32-bit divided by the axis resolution factor, per doc 2); `GetAxisPosition`, `GetStartupPosition`, `GetAxisPositionNaN`, `GetAxisPositionCounter`, `TryGetAxisSteps` and the new `TryGetSteps` and `GetAxisPositionsNaN` use it. A connect-time probe (`ProbePositionSource`, called from `LoadMountDefaults`) reads `:X10F` and steps down on a rejected, malformed or wrong-shape reply; at run time three consecutive rejected/malformed/wrong-shape samples step down one level. New `BadShape` transaction status, so a wrong-shape `:X10F` reply is never decoded. Device layer (`SkyWatcher.cs`): the six discarded "read for plotting" position reads are removed; `GetPositionsInDegrees`, `GetSteps` and `UpdateSteps` take both axes from one read. No filter is used anywhere. Tests: `CommandsAtomicPositionTests` (one write per sample, wrong-shape replies rejected, probe, step-down ladder, timeouts do not step down).
- **Phase 3 deviations and notes:** (1) The probe and the run-time ladder step down from Atomic to SingleAxis (`:X10003`) first, not straight to basic `:j` as doc 2 says: that is the existing advanced-mount behaviour and avoids a resolution loss; the ladder reaches Basic after three further rejections. Only the position source changes, not the command set. (2) Timeouts do not step the source down; a silent mount is a link problem handled in Phase 4. (3) Plan item 4 (`SkyPrecisionGoto`/`SkyPulseGoto` using `_actualAxisX/Y` after `WaitUpdateMountPosition` instead of a fresh `GetRawDegrees()`) is REJECTED by Andy (2026-12-05 18:11) on freshness grounds and `GetRawDegrees()` stays. Reasons: the cached sample is older than a fresh read by one serial round trip plus the queue hop, in every iteration (up to 5) and on both axes, and the convergence check must use the newest position. The effect is largest on Axis 1, which moves at sidereal rate (about 0.5-0.75 arcsec for 30-50 ms of age, comparable to the goto precision, and it feeds the feedforward target); Axis 2 is normally stationary at the loop top. The wait can also be satisfied by an older in-flight timer read, and a NaN sample times out the wait for 5 s instead of the quiet break. The saving would be one transaction per iteration, which Phase 3 already reduced to a single `:X10F`. (4) Plan item 5 needs no change: the `SkyGoTo` RA pre-correction goes through `GetRawDegrees` and is atomic automatically. (5) The basic `:j1` then `:j2` path is untouched; Phase 3b covers it. (6) `Server.Tests` could not be re-run for Phase 3 because the running debug session locks the Server output files; MountControl.Tests: 60 passed, 1 pre-existing failure, 3 skipped.
- **Phase 3b: done** (committed, awaiting review). Adapter layer (`Commands.cs`): the per-axis sources (`:j` basic, and `:X10003` single-axis after a runtime step-down) are now read as a bracketed pair by `TryReadPair`, used by `TryGetSteps` (one pair attempt, the poll) and `GetAxisPositionsNaN` (up to 11 pair attempts, as the old per-axis retries). Axis 1 then axis 2 are read under one hold of the serial lock, so no other command is interleaved. A pair is restarted from axis 1 when either read fails, when a resync drain, failed attempt or stall retry happens after the axis 1 reply (`_lineEvents` counter), when the position source changes mid-pair, or when the span exceeds `max(20 ms, 4 x axis 1 round trip)` (midpoints more than two round trips apart). A pair that never meets the rules returns the new typed `PairGap` status with both axes NaN; no quality flag is published. No filter was added (decision gate item 3 stays open until a real basic-mount session). Tests: `CommandsBracketedPairTests` (order and one transaction each, retry of axis 2 restarts from axis 1, long span read again once and a persistent gap is `PairGap`, stray data after the axis 1 reply never forms a pair).
- **Phase 3b deviations and notes:** (1) The span limit constants (`PairSpanRoundTrips` 4, `PairSpanFloorMs` 20) are hard-coded, like the Phase 1 timings. SUPERSEDED 2026-12-06: both are replaced by the single fixed `PairSpanLimitMs` of 250 ms (see the Phase 3b/1 timing follow-up below); the span limit is not measured or adapted at run time. (2) Retries in the pair are whole-pair retries: each per-axis read inside a pair makes one attempt. (3) Holding the lock for both reads means another thread can wait up to about two round trips for the line (it already retries the lock 6 times at 50 ms). (4) Other `:j` single-axis callers (`GetAxisPositionCounter`, `GetAxisPosition`, `Get_j`) read one axis only and are unchanged. (5) The pair tests use 50-150 ms read timeouts and were run three times in a row for stability. (6) Server.Tests ran this time: 128 passed and only the existing `TelescopeDriverTests` failure; MountControl.Tests: 64 passed, 1 existing failure, 3 skipped.
- **Phase 4: items 1-6 done, item 7 (COM recovery) NOT done** (committed, awaiting review). Mount layer, SkyWatcher mounts only. New `PositionHealth.cs` in MountControl holds small clock-injectable helpers: `PositionFreshnessMonitor`, `LimitDebouncer`, `PeriodicGate` and `MountErrorClassifier`. (1) Poll failures: `ReceiveSteps` records each stored position; on each tick a poll issued on the previous tick with no position since counts as a miss; one miss is logged only; three consecutive misses, and a position at least 3 s old, raise a fatal `ErrTooManyRetries` that goes to `MountErrorHandler` (`MountStop`). (2) Freshness watchdog: while slewing, moving an axis or pulse guiding, a position older than `max(3000 ms, 2 x timer period)` stops the axes once per episode (`MountStopAxes`). (3) `CheckAxisLimits` now acts only when the limit is seen on two distinct positions (keyed to the position sequence, not ticks); `ClearLimitWarningState` resets the evidence. (4) In the timer tick only, `ErrNoResponseAxis1/2` and `TimeoutException` are transient (logged and counted, no stop); everything else keeps the `MountStop` path. The connect path and `MountErrorHandler` itself are unchanged and stay fatal. (5) The ignored `WaitUpdateMountPosition` results are handled: `AtHome` returns the last known state without re-checking, `SyncToAltAz` throws `TimeoutException` like `SyncToTargetRaDec`, and `SetAltAzTrackingRates` keeps the current rate and retries next interval. (6) Voltage is read every 5 s (was every tick) with an Axis1 status read (`SkyIsAxisFullStop`) on the same cadence; failures keep the last value. Latch fixed: `SkyWatcher` now raises `LowVoltageEvent` with a new `LowVoltageEventArgs.State`, and `Mount.OnLowVoltageEvent` sets the flag from it, so it clears when the bit clears. `InternalsVisibleTo` for the test project was added to `MountControl.csproj`. Tests: `PositionHealthTests` (15).
- **Phase 4 deviations and notes:** (1) Item 7 (minimal COM recovery) is DEFERRED by Andy's decision (2026-12-05 19:00): the COM close/reopen and USB disconnect/reconnect design, including queue pause/restart, is too large for this phase. The legacy GSServer recovery strategies are to be assessed and then partially ported as separate future work; no recovery code exists today and a fatal error still stops the mount via `MountStop()`. (2) The fatal rule needs both 3 misses and a 3 s old position, so a very short timer period cannot turn three missed ticks into a fatal error within a few hundred ms. (3) The stale limit is `max(3000 ms, 2 x timer period)` because the default timer period is 2 s. (4) Classification was placed in the tick path rather than inside `MountErrorHandler`, so connect-time errors stay fatal. (5) Poll failures are inferred from missing positions because `UpdateSteps` is fire-and-forget; no queue plumbing was added. (6) The watchdog and the poll counter apply to SkyWatcher only; the simulator is unchanged. (7) The low-voltage latch fix is covered only by the event-args test; `Mount.OnLowVoltageEvent` has no unit test because `Mount` is heavy to construct. (8) MountControl.Tests: 81 passed, 1 pre-existing failure, 3 skipped; Server.Tests: 128 passed, 1 pre-existing failure.
- **Phase 5: items 2-5 done, item 1 (hardware measurement) is Andy's** (committed, awaiting review). Transaction layer (`Commands.cs`): `ReadAtomicRaw` decodes the 64 bit `:X10F` timer as microseconds (a negative value is `BadReply`) and validates it in `AcceptTimer`. T2: strictly newer than the last accepted reading. T5: a step back of more than 60 s is a clock reset, logged, and the baseline is replaced. T1: the mount interval must lie between (send of this read minus reply of the last) and (reply of this read minus send of the last), with 20 ms plus 0.1% slack, so a reply that belongs to another request is rejected without needing a host to mount offset. Three consecutive rejects replace the baseline. A failure is the new `TransactionStatus.TimerReject`, which does not count towards the position source step-down. With more than one attempt allowed, a timer reject is read once more at once. `TryGetSteps` has an overload that returns the timer. Device layer (`SkyWatcher.UpdateSteps`): T3 is on by default (`PlausibilityCheckEnabled`); each axis step change must fit 15 deg/s times the mount interval plus 1 deg; on failure one re-read, then the last accepted position is kept and a warning is logged. Mount layer: `GetAxisPositionDate` on the advanced set uses one `:X10F` and returns the mount timer as the time (`DateTime` ticks, 10 per us), so `ConfirmMoveAxisStopAsync` gets a mount time base and both axes from one read; a transient read failure there now skips the sample and the 15 s window bounds the wait (the classifier from Phase 4 decides). Tests: `CommandsMountTimerTests` (15) and one fixture change in `CommandsAtomicPositionTests` (a real clock never repeats a reading).
- **Phase 5 deviations and notes:** (1) Drift decision (Andy, 2026-12-05): all timer uses are differences, so clock drift is ignored. (2) T3 uses hard-coded constants (15 deg/s, 1 deg), not the configured `MaxSlewRate`, and the disable switch is an `internal` property with no setting or UI, to avoid about 10 files of plumbing (same trade as Phase 1). Say if you want a full setting. (3) A T3 rejection does not release `WaitUpdateMountPosition` waiters beyond Phase 4 item 5: nothing is published, so the waiter times out and is handled as a transient failure. (4) The timer is not logged separately: it is already in the `Data` log of the raw reply. (5) The basic set keeps the existing host time in `GetAxisPositionDate`; the bracketed pair midpoint was not added. (6) T1 over a very long idle gap is tolerant by design, because the allowed window grows with the host interval. (7) MountControl.Tests: 96 passed, 1 pre-existing failure, 3 skipped.
- **Phase 3b/1 timing follow-up: done 2026-12-06** (not committed, awaiting review). Prompted by a real session log (basic-command-set mount, 115,200 baud, unloaded): 5 pairs were discarded for spans of 25-108 ms against limits of 20-30 ms, and about 1 s after four of them `AtHome` timed out waiting for a position, because a discarded pair publishes nothing and so never sets the position event. Transaction layer (`Commands.cs`): (1) `PairSpanLimitMs` = 250 ms, fixed, replaces `PairSpanFloorMs` and `PairSpanRoundTrips` (Andy: an adaptive limit risks a wrong value or drift; 250 ms allows for USB hub load). Not a setting yet. (2) The reply wait in `ReceiveResponse` spins with `Thread.Yield()` for `ReplySpinTime` (20 ms) and then falls back to `Thread.Sleep(1)`; the `Sleep(1)` poll was pre-existing (at `1a6de40`) but can sleep a whole 15.6 ms Windows timer tick, which put a floor under every reply. `DrainUntilQuiet` still uses `Sleep(1)` (fault path only). (3) Lazy stale-data detection (Andy chose option B): after a valid reply the check is data in the same read plus one non-blocking `ReadExisting`; the 3 ms `ExtraDataWindow` wait is used only inside `TryReadPair` (`_pairReadActive`; the basic reply carries no axis identity, so this is the only guard against an axis mix-up) and for `SuspectLineTime` (2 s) after a resync, retry or stall (`MarkLineEvent()` replaces the three `_lineEvents++` sites and sets `_suspectUntilTicks`). A clean line no longer pays the 3 ms. Tests: `LongSpan_...` uses 300 ms delays; new `ExtraDataAfterFault_IsWatchedForAndInquiryIsResent`, `CleanLine_LateStrayFrame_IsNotWaitedForButNeverTakenAsTheNextReply` and `ReplyWait_ReturnsWithinOneTimerTick`; `ExtraDataAfterReply_InquiryIsDiscardedAndResent` and `ExtraDataAfterAxis1Reply_NeverBecomesAPair` unchanged. MountControl.Tests: three runs, 99 of 100 passing each with only the pre-existing `FirstRun_SeedsDefaultFile` failing; Server.Tests: 128 passed and the pre-existing `TelescopeDriverTests` failure.
- **Phase 3b/1 timing follow-up notes:** (1) Known blind spot (accepted, Andy 2026-12-06): on a clean line outside a pair, a stray frame still in flight when the reply completes is not waited for; it is found by the next send's resync, and the shape check and `_lineEvents` remain. (2) Two timing tests failed once each in a parallel run and passed on every rerun (`RejectedNotStopped_DoesNotSendStopOrWait`, `QueueMigrationTests.WhenGetCommandResultTimesOutThenTimedOutIsIncrementedInStatistics`); the spin loop uses CPU, so shorten `ReplySpinTime` if it recurs. (3) Done 2026-12-06 (not committed): `WaitUpdateMountPosition` default wait is 250 ms (`AtHome` is the only default caller); `SkyWatcher.UpdateSteps` reads once more when `TryGetSteps` returns `PairGap` (not on `Timeout`); the reply-shape table `TryGetReplyShape` in `Commands.cs`; the `:W`/`:q` `!0` abnormal-response line is at Debug level (other abnormal responses stay Warning). Shape table, updated after read-only probes of a real mount (COM3, 115,200 baud, firmware 3.2F, 2026-12-06): every inquiry shape is confirmed and strict (`a b c d e h i j m q s D` 6 hex, `g` 2, `f` 3, `X0001 X0002 X0003 X0005 X0006 X0007 X000B X000E` 8, `X0F` 32); set and action commands are advisory (logged once, accepted; `W` accepts the synthetic `=000000`); `:k` is not in the table because that mount replies `!0`. The `SkyWatcherStatusCheckTests` fixtures now reply with the real 3-digit `:f` form. Set and action shapes come from the documents only. The `AtHome` timeout warning is kept, because once pairs are no longer wrongly discarded a timeout is a real fault. Tests added: `SetCommand_WithUnexpectedReplyDigits_IsAcceptedAndSentOnce`, `StatusInquiry_WithSixDigitReply_IsNotAccepted_AndThreeDigitReplyIs`; the retry has no dedicated test. MountControl.Tests: 101 passed, 1 pre-existing failure, 3 skipped (three runs; one earlier run flaked `CleanLine_LateStrayFrame_IsNotWaitedForButNeverTakenAsTheNextReply` once); Server.Tests: 128 passed and the pre-existing `TelescopeDriverTests` failure.
- Pre-existing failures, identical with and without these changes: `CarouselSettingsServiceTests.FirstRun_SeedsDefaultFile` and `TelescopeDriverTests.AsyncEquatorialSlew_WhenNotTracking_RejectsWithoutMotion`.
- **Real-mount review, advanced set, 115,200 baud: 2026-12-06 20:30 log.** No errors or serial faults in 23 slews and about 9,000 transactions. `:X10F` 6.4 ms average (max 51 ms), `:X0001` about 2.1 ms, `:q` 1.9 ms; 0.2% of replies at 17 ms or more, put down to Windows and USB variance (Andy); no action. `SkyWatcher.AxisGoToTarget` no longer reads the position on the advanced set (committed `bcffbe1`); slew start sends two `:X10F` reads instead of four, and callers log `Pos|Target|Delta`. The MoveAxis stop-confirmation window is 5 s (Andy). Advice (Andy): run at 115,200 baud where possible; 9600 is supported but slower, and a baud-derived spin time waits for a 9600 log. Open and not changed: the two remaining slew-start reads are untraced; the connect probe logs Warning on `Ok`; `:W1060100` is still sent at connect and rejected with `!0`.

## 9. Verification rules (from doc 4)

1. Every step lands with its fault-port tests. A step without a test does not merge.
2. Behaviour that changes timing (stricter drain, T3, the 5 s voltage cadence, link-derived timeouts) has a setting that restores the previous behaviour, so a tester's problem can be ruled in or out without a new build.
3. Hardware matrix per release, excluding WiFi: COM 9600 and COM 115200; an advanced-firmware mount, the same mount with `AllowAdvancedCommandSet` off, and a basic-only mount if available. Each cell runs about 1 hour of tracking, 20 GoTos and pulse guiding at 1 Hz.
4. Recovery drills on a real mount: unplug and replug USB during tracking and during a slew, and power-cycle the mount. The result is recorded from the existing monitor log.
5. Tester session logs that showed misreads are replayed through the fault port before and after the change where possible.
6. Update the Alpaca developer documentation after each phase ships.
