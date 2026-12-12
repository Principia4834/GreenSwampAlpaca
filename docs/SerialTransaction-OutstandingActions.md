# Serial Transaction - Outstanding Actions (handover for a new session)

Date: 2026-12-11 09:25
Branch: `master` (repo `T:\source\repos\GreenSwampAlpacaServer`)
Owner: Andy. Co-worker on the comparison: Rob Morgan (GS.Mounts, https://github.com/rmorgan001/GS.Mounts).

Purpose: this document replaces a long working session. A new session should be able to start from it
without the earlier conversation. It records what is finished, what is outstanding (P1, P2, E5), the
baud-rate latency design agreed for P1, and the scope boundary for the larger items (E2, E3, P3).
Everything here is evidence-based; items that were not verified are marked **Unverified**.

---

## 1. Ground rules that still apply

- GS.Mounts stays focused on ASCOM COM; Green Swamp Server stays focused on ASCOM Alpaca. We port ideas, not the host.
- No telemetry. Latency samples, if any are ever kept, stay in memory only.
- `SerialOverUdpPort` (the WiFi/UDP transport) must not be changed (design doc §10 item 8).
- No filters on advanced-command-set mounts for position data. Any new plausibility work applies to basic mounts only.
- Hard-coded timings are accepted (like `ThreadLockTimeout` and `ReplySpinTime`). No new user settings unless Andy asks.
- A rejected command stops the mount, as before (Andy's decision on E1).
- Use "Andy" when addressing the user. Do not edit during analysis turns unless asked. Commit only when asked, with the trailer
  `Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>`.
- Build and test with `dotnet build` / `dotnet test` from PowerShell. The `run_build` tool prints a "being debugged" message in this environment.
- Known baseline test failure, not ours: `CarouselSettingsServiceTests.FirstRun_SeedsDefaultFile` (also fails before our changes).
  Last full run: 116 passed, 1 failed, 3 skipped.

## 2. Baseline: what is already committed

| Commit | Item | Content |
|---|---|---|
| `041a870` | E1 | `ErrCommandRejected = 106`, `ErrBadReply = 107`; failure type reaches `MountErrorClassifier`/handler instead of collapsing to `ErrNoResponseAxisN` |
| `318953a` | E4 | `TransactionResult` carries send/reply stamps; the mount-timer `accept` check runs under the serial lock; host window starts at the successful write |
| `365aeab` | polling + lock | Goto status polling uses per-axis slew-time estimates with a 1 s quiet check; `ThreadLockTimeout` 50 -> 75 ms; `AtHome` waits up to 500 ms for a fresh position |

Working tree at the time of writing: clean except Rob's untracked `docs\Comparison GS.Mounts vs Alpaca Server.md`
(not ours; leave it alone).

Hardware evidence so far (NEQ6 Pro, firmware 3.47, advanced-capable): four clean runs after the changes
(advanced and standard command sets, 9600 and 115,200 baud). No rejected or bad replies, no `Error` entries and no lock timeouts.
The only fault seen was four `AtHome` position-wait timeouts in the standard-set 9600 run, which the 500 ms wait is expected to remove
(**not yet re-run on hardware**).

**Never exercised on hardware:** the E1 fault paths, the E4 reject path, and the goto quiet-period stall detection (1 s).

## 3. Measurements the outstanding work relies on

Request-to-reply latency (monitor logs in `C:\Users\Andy\Documents\GreenSwamp\AlpacaServer\`, files `GSMonitorLog2026-12-08-*.txt`):

| Command | 115,200 baud | 9600 baud |
|---|---|---|
| `:X10F` (advanced position, 14 request + 34 reply chars) | median 6 ms | median 53 ms (max 79-85) |
| Advanced status | 2 ms | 19 ms |
| `:j1` / `:j2` (standard position) | 1-2 ms | 13 ms |
| `:f` (standard status) | 1 ms | 10 ms |
| `:K` | 1 ms | 7 ms |

Slow outliers (cause not determined): `:X10504` 52 and 79 ms at 115,200; `:K1`/`:K2` 31-57 ms during slew cancels.

Position-read cadence is about 260 ms in all four runs, plus read time at 9600 (median 283 ms standard, 303 ms advanced).
It comes from `TelescopeStateService` (`Task.Delay(250)` loop, `GreenSwamp.Alpaca.Server\Services\TelescopeStateService.cs:84`)
whose `BuildSnapshot` calls the RA/Dec/Alt/Az/Steps getters while a UI page is subscribed. It is **not** the 2000 ms `CheckInterval` timer.
**Unverified:** that a UI page was open in every run (consistent with 474 getter calls in the standard 9600 run, but not checked against SignalR connects).

---

## 4. Outstanding action A - P1: reply wait derived from the line speed

### 4.1 Problem

`ReceiveResponse()` (`Commands.cs:2301`) waits the full `_serial.ReadTimeout` (1000 ms in `appsettings.json:203`, `Settings\Templates\common.json:146`
and the profiles). A lost or partial reply therefore costs at least 1000 ms per attempt, plus up to 100 ms in `DrainUntilQuiet`
(`Commands.cs:2092`, quiet time 100 ms, cap 500 ms). Sunny-day timing is unchanged by this work; the gain is faster failure detection.

### 4.2 Agreed design: a static line-time model (replaces the earlier learned-latency proposal)

Andy rejected the learned p99 / per-command sample-buffer design as too complex for the gain. The model below needs no sample state.

```
charTime  = 10 / baud                       (seconds; 1 start + 8 data + 1 stop bit)
wireChars = (cmdData.Length + 1) + (replyDigits + 2)      request incl. CR, reply = '=' + digits + CR
wait      = clamp(BaseTime + 2 * wireChars * charTime, WaitFloor, ReadTimeout)
```

- Starting values: `BaseTime` = 50 ms, `WaitFloor` = 100 ms. Both hard-coded constants next to `ReplySpinTime`. **These are proposals; confirm with Andy.**
- `replyDigits` comes from the existing `TryGetReplyShape` (`Commands.cs:1979`). A command with no defined shape keeps the full `ReadTimeout`.
- Applies only to inquiries and stops, the commands `Transact` (`Commands.cs:2132`) resends. A set command is sent once, so a falsely short wait
  would turn a slow but valid reply into a failure and, by E1's rule, stop the mount. Set commands keep `ReadTimeout`.
- `ReadTimeout` stays the ceiling and keeps its meaning. The host-stall test at `Commands.cs:2192` (`ReadTimeout * 1.5`) stays on the configured value.
- Late replies after a shortened wait are already handled by `Resync` and the stale-data checks. The cost of a false timeout on an inquiry is one resend.
- Partial-reply gap timeout: if some bytes have arrived and the line then goes quiet for a gap, abandon that attempt early. Starting value 50 ms
  (**guess, needs Andy's decision**). This is the only P1 part that changes the receive loop.

### 4.3 Evidence that the model fits (checked against the logs)

| Command | Chars (request + reply) | Wire time at 9600 | Measured median at 9600 |
|---|---|---|---|
| `:X10F` | 14 + 34 = 48 | 50 ms | 53 ms |
| `:j1` | 4 + 8 = 12 | 12.5 ms | 13 ms |
| `:f1` | 4 + 5 = 9 | 9.4 ms | 10 ms |
| `:K` | 4 + 2 = 6 | 6.3 ms | 7 ms |

At 115,200 baud `:X10F` is 48 x 0.087 = 4.2 ms of wire time against a 6 ms median. So mount and USB overhead is roughly 1-3 ms and the
latency is essentially deterministic line time. The measured value includes the request's wire time because `sentAt` is taken after `Write` returns.
Worked waits: `:X10F` at 9600 = 50 + 2 x 50 = 150 ms; `:j1` at 9600 = 75 ms, raised to the 100 ms floor; everything at 115,200 = 100 ms floor.

The 2x margin covers the largest outliers seen (79-85 ms on `:X10F` at 9600, which is below 150 ms). A 52-79 ms `:X10504` at 115,200 is under the 100 ms floor.
**Unverified:** behaviour with other USB-serial adapters or hubs. Evidence so far is one NEQ6 Pro with one adapter.

### 4.4 How the code gets the baud rate (the one real design question)

- `ISerialPort` (`GreenSwamp.Alpaca.Shared\Transport\ISerialPort.cs`) has only `ReadTimeout`, `IsOpen`, `Open`, `Write`, `ReadExisting`,
  `DiscardInBuffer`, `DiscardOutBuffer`. `Commands` has no baud value.
- `GsSerialPort` derives from `System.IO.Ports.SerialPort` (`GSSerialPort.cs:15`) and sets `BaudRate` (`GSSerialPort.cs:30`).
- The baud setting is available to the Mount layer (`Settings.BaudRate`, `Mount.Serial.cs:176`), and the port reaches `Commands` through
  `SkyQueueImplementation.Start(_serial, ...)` (`Mount.Serial.cs:~600`) -> `SkyWatcher.cs:177` -> `Commands.Initialize(serial)` (`Commands.cs:144`).
- **Recommended:** add an `internal int LineBitRate` to `Commands`, defaulting in `Initialize` to
  `serial is System.IO.Ports.SerialPort sp ? sp.BaudRate : 0`, overridable by tests. A value of 0 (UDP/WiFi transport, unknown port, test fakes)
  means "use the full `ReadTimeout`". This changes neither `ISerialPort` nor `SerialOverUdpPort`.
- Rejected alternative: adding `BaudRate` to `ISerialPort` (would force changes to `SerialOverUdpPort` and every test fake).
- Not yet checked: the basic-set port path for the `Wifi` connect type, which stays at 0 by design.

### 4.5 Tests needed

Use the existing `FaultInjectingSerialPort` (tests in `GreenSwamp.Alpaca.MountControl.Tests`, e.g. `CommandsTransactionTests.cs:19`):
a silent inquiry times out near the computed wait; `LineBitRate = 0` uses `ReadTimeout`; set commands keep `ReadTimeout`;
a slow-but-valid reply is retried and succeeds; a partial reply abandons at the gap timeout; the wait never exceeds `ReadTimeout`
and never drops below the floor; the host-stall rule is unchanged.

---

## 5. Outstanding action B - P2: how long a dead link holds the serial lock

**Status (2026-12-11, not committed):** P1 and P2 are implemented. Andy's decisions: inquiry and stop attempts both 5 (one constant, `MaxCommandAttempts`), `ConErrMax` 10, `BaseTime` 50 ms, `WaitFloor` 100 ms, gap 50 ms (applies to all commands). The test expecting 11 writes was changed to 5. With P1 the dead-link figures in 5.2 become about 1.1-1.3 s per inquiry and about 11-13 s to `ErrTooManyRetries` (arithmetic, not measured). Sections 5.1-5.4 below are the original proposal.

### 5.1 Current behaviour (arithmetic from the constants, not measured on a dead link)

- `MaxCommandAttempts = 11` (`Commands.cs:57`). Inquiries and stops get all 11 attempts; each failed attempt costs about
  `ReadTimeout` (1000 ms) + drain (about 100 ms) + 10 ms pause, so roughly 12 s of lock hold per command on a dead link.
- Other threads wait `ThreadLockTimeout` (75 ms) up to six times with 3 ms pauses (`Commands.cs:1890-1941`), about 0.47 s, then fail with `LockTimeout`.
- `_conErrCnt` counts failed commands, not attempts. `ConErrMax = 50` (`Commands.cs:56`), so `ErrTooManyRetries` arrives after about 50 x 12 s (roughly 10 minutes).
- `MountErrorHandler` (`Mount.Tasks.cs:79`) sends every code, including 501, to `MountStop()`.
- The position poll already uses one attempt (`ReadAtomicRaw(1, ...)`, `Commands.cs:891` and `915`), so it is unaffected.
  Multi-attempt callers: status reads, `ReadAtomicRaw(MaxCommandAttempts, ...)` at lines 827, 980, 1247, `TryReadPair(MaxCommandAttempts, ...)` at 989, and the default `CmdToMount`.

### 5.2 Proposal

- Inquiries: 11 -> 3 attempts.
- Stops: a **separate** attempts constant (proposed 5), because a stop that fails to reach the mount is the dangerous case.
- `ConErrMax`: 50 -> about 10.
- Keep `MaxStallRetries = 3` and the stall rule unchanged.
- With P1 in place a dead link then holds the lock for about 0.4 s per inquiry instead of about 12 s, and `ErrTooManyRetries` arrives after
  about 4 s instead of about 10 minutes. With P2 alone (no P1) the cost is still about 3.3 s per command.

### 5.3 Risks

- A lower `ConErrMax` stops the mount sooner on a flaky link, because 501 maps to `MountStop()`.
- Existing unit tests may assert 11 attempts or the 50-failure limit. **Not yet checked which ones.**

### 5.4 Open decisions for Andy (P1 + P2)

1. Stop attempts: 5 or keep 11?
2. New `ConErrMax`: 10 or another value?
3. Gap timeout for a stalled partial reply: 50 ms or another value?
4. Confirm `BaseTime` 50 ms and `WaitFloor` 100 ms.

Order: P1 first, then P2 (P2's benefit relies on P1's shorter waits). Neither can be validated on a sunny-day run;
both need a fault test on the mount (for example unplugging the USB lead mid-poll). Andy has said he will set up hardware tests once code is changed and tested.

---

## 6. Outstanding action C - E5: plausibility check on basic-set position reads

**Status: not yet designed.** The facts below are from the code and the earlier comparison review.

### 6.1 The gap

- The existing T3 guard (`SkyWatcher.cs:908-933`, applied at `:957`) is only on the advanced `:X10F` path. It requires `timerUs >= 0`, and `:j`/`:X10003`
  reads carry no mount timer, so nothing checks basic-set positions (`PositionSource.Basic` and `SingleAxis`, `Commands.cs:75`).
- T3's tolerance is also very loose: `MaxPlausibleDegPerSecond = 15` and a 1.0 deg margin, so about 31 deg over a 2 s interval.
- GS.Mounts runs its `PositionFilter` for every command set. Per the earlier review of `MountStateService.Judge`: expected rate = commanded rate x 1.5 + 0.5 deg,
  roughly 0.51 deg at sidereal over a 2 s tick (about 60x tighter than T3); a jump is accepted only after 3 agreeing reads; limits are acted on only for good reads.
  **Unverified this session:** re-read `PositionFilter`/`MountStateService` in GS.Mounts before designing.

### 6.2 Constraints and placement

- Basic mounts only, meaning any time `EffectivePositionSource != Atomic`. Advanced mounts must not get a new filter.
- The commanded rate lives in the Mount layer, so the filter belongs in `Mount.ReceiveSteps` (`Mount.cs:1577`, which calls `SetSteps`, records health and signals
  `_mountPositionUpdatedEvent`), not in `SkyWatcher.UpdateSteps` (`SkyWatcher.cs:948`).
- Use host timestamps for the interval. Actual sample spacing is about 260-300 ms while a UI is open and 2000 ms otherwise, so the allowed jump must scale with the elapsed time.
  The `sentAt`/`repliedAt` stamps added for E4 are the source.

### 6.3 Questions the design must answer (each needs code evidence first)

1. Which rate bounds the allowed movement during a goto? `Settings.MaxSlewRate` (`SkySettings.cs:990`, default 3.5 deg/s) is a declared value only;
   on advanced firmware the mount picks the actual goto speed. Check what the basic set actually does before trusting it as a bound.
2. A hand controller can move the mount without the host commanding it (`Mount.HandController.cs`), and a stop or MoveAxis ramp changes rate within a tick.
   How does the filter avoid false rejections, and what is the failure action (discard and re-read, then publish the last good value, as T3 does)?
3. Jump confirmation: require N agreeing reads before accepting a large move (GS.Mounts uses 3)? How does that interact with `PositionRejectLimit = 3`
   (`Commands.cs:77`) and `StepDownPositionSource` (`Commands.cs:1123`)?
4. Does a rejected position count towards `_positionHealth` (`PositionFreshnessMonitor`, `Mount.cs:107`)?
5. Tests: reuse `FaultInjectingSerialPort`; include a normal slew, a stop, and a corrupt jump.

Value judgement: no corrupt position was seen in any of the four hardware runs, so E5 is protective rather than fixing an observed problem.

---

## 7. Scope of the larger items (separate projects, not to be started in the P1/P2/E5 session)

### 7.1 E3 - partial and garbled replies cannot be told apart (small; could follow P1)

- Current behaviour: `ReceiveResponse()` (`Commands.cs:2301-2340`) silently drops bytes before the first `=`, `!` or CR, and cannot distinguish "no reply"
  from "reply cut short". `HasExtraData()` already detects bytes after a complete reply, and `HasValidShape()` detects wrong length or non-hex digits.
- GS.Mounts separates `BadChars`, `Partial`, `BadLength`, `Overrun` and `MissingTerminator` (`ReplyReader.cs`). **Unverified this session:** re-read before designing.
- Proposed scope:
  - Count or log bytes dropped before the first marker instead of discarding them silently.
  - Report "bytes received, no terminator by timeout" as a distinct failure (a new `TransactionStatus` mapped to the existing `ErrBadReply` = 107 from E1).
  - Retry behaviour stays as it is. Only classification and reporting change.
  - The early abandonment of a stalled partial reply belongs to P1 (section 4.2), not E3.
- Value: reporting precision only. No bad or partial reply occurred in the four hardware runs.

### 7.2 E2 - recovery after a link failure (large; own design document first)

- Current: a stop that cannot reach the mount is only reported (design doc §10 lists COM/USB recovery and safe stop as unbuilt).
  `MountErrorHandler` calls `MountStop()`, which itself needs the link. `TryCmdToMount` sets `MountConnected = false` on an `IOException` (`Commands.cs:1912-1925`).
- GS.Mounts `MountLink.RecoverLine` (earlier review, **unverified this session**): stops the mount in rounds, reopens the transport with doubling backoff
  (3 attempts), confirms the mount is at rest, checks whether the mount lost power, and re-sends stops every 5 s until the mount confirms (`StopUntilConfirmed`).
- Required capabilities that Green Swamp does not have: a stop path outside the command queue and the serial lock; a way to close and reopen the port
  and rebuild the queue (today `MountStart` does `CloseSerial()` then `OpenSerial()` then `sqImpl.Start(_serial, ...)`, `Mount.Serial.cs:~548-600`);
  a "mount at rest" confirmation; power-loss detection.
- Constraint: `SerialOverUdpPort` is off limits, so recovery must reopen through the Mount layer's own port creation rather than a new transport API,
  or be limited to COM connections.
- Output of that project should be a design document with the failure-state machine, the reopen sequence, and the safe-stop rules.
  Depends on P2 (so a dead link is declared quickly) and overlaps P3.

### 7.3 P3 - a stop must not wait behind a slow read (large; same project as E2)

- Current: a stop waits behind the consumer's current command and the serial lock (design doc §9.8). P1/P2 shorten the wait on a failing link but do not preempt it.
- GS.Mounts has an express lane, and stops preempt a read that is more than 50 ms overdue (`StopOverdue`). **Unverified this session.**
- Real preemption needs a queue redesign (a priority lane in `SkyQueueImplementation` and cancellation of an in-flight read). Treat with E2.

---

## 8. Recommended order for the next session

1. P1 (static line-time wait, `LineBitRate`, gap timeout) with tests; commit.
2. P2 (attempt counts, `ConErrMax`) with test updates; commit.
3. Andy runs a fault test on the mount (USB unplug mid-poll, plus a rerun of the standard 9600 case for the `AtHome` fix).
4. E5 design, then implementation, basic-set mounts only.
5. E3 if wanted, as a small follow-up to P1.
6. E2 and P3: open a separate design session and document.

## 9. Housekeeping and discrepancies still open

- Rob's comparison document has unresolved discrepancies: the README says the code has never run on a real mount versus his document's claim;
  the "not yet committed" clock check is in fact committed; GS.Mounts polls with three exchanges per tick versus one `:X10F` here.
- Prior-session caveat: how exceptions cross `SkyQueue.GetCommandResult(...).Result` is unverified (the classifier matches `MountControlException` directly).
- `SkyPulseGoto` loops (`Mount.Motion.cs`) and `AxesStopValidate` (`Mount.Tasks.cs` 466-530) also poll status but are short; `SimGoTo` has its own loop and was left alone.
- Related documents: `docs\SerialTransaction-PositionReads-DesignDocument.md` (§4 transaction layer, §9 latency, §10 known gaps, §11 parameter reference),
  `docs\SerialTransaction-PositionReads-ImplementationPlan.md`, `docs\SerialTransaction-Sequences.md`.
  Update the design document's §11 parameter reference when P1/P2 constants change.
