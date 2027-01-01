# Serial Transaction and Position Reads - Design of the Changes on Branch `SerialFix`

Last updated: 2027-01-01 13:55

> **Superseded:** the MoveAxis velocity stop confirmation (`ConfirmMoveAxisStopAsync`, `ReadMoveAxisPosition`, `MoveAxisStopConfirmSeconds`) described below has been removed and replaced by the GSServer stop handling. See section C5 of `SerialTransaction-Sequences.md`.

Prepared for Andy. This document describes what the branch changed (commits `98237a8` to `be0ff9a`), layer by layer, and what it means for latency. It is a description of the code as it stands, not a plan. The phased plan and its per-phase status and deviations are in `SerialTransaction-PositionReads-ImplementationPlan.md`.

Sources used: the four GSServer documents in `T:\GSS Support\Mount Motion\` (1 current workflow, 2 ideal workflow, 3 comparison R1-R10, 4 new plan), the Skywatcher Extended Command Set v1.17, the earlier GSServer assessments, the session history (decisions by Andy), and the code on this branch. Sequence diagrams for both command sets are in `SerialTransaction-Sequences.md`.

## 1. Scope, constraints and status

Constraints that shaped every design decision (set by Andy):

| Constraint | Consequence in the code |
|---|---|
| No telemetry | No counters, histograms or quality-flagged snapshots. Evidence is the existing `MonitorType.Data` and `Warning` log entries only. |
| WiFi code untouched | `SerialOverUdpPort` is unchanged. The drain, resync and extra-data logic use `ISerialPort.ReadExisting` only, so they work on any port. |
| No position filters on advanced-command-set (`:X10F`) mounts | Advanced mounts get correct reads (one atomic transaction plus reply validation), not value filters. Basic mounts have no filter either; a filter remains a measured fallback only if real basic-mount tests need one. |
| Clean separation of layers | Each layer handles only its own failures. A lower layer never makes a Motion or Safety decision. |
| Hard-coded timings | New timings are constants (no settings, no UI), accepted by Andy for now. |

Status: Phases 0, 1, 2, 3, 3b, 4 (items 1-6) and 5 (items 2-5) are implemented. **Not implemented:** Phase 4 item 7 (COM/USB recovery, deferred by Andy pending an assessment of the GSServer strategies), Phase 4b (safe stop), Phase 5 item 1 (hardware measurement, Andy's), Phase 6 (thread priority, link-derived timeouts) and the hand-controller and pulse-guide items in plan section 4A that are listed in section 9 below.

Scale of the change: 20 source files, about 1,970 lines added and 130 removed, in `Commands.cs`, `SkyWatcher.cs`, a new `LowVoltageEventArgs.cs`, a new `PositionHealth.cs`, five `Mount.*` partial files, two csproj files and a new test project area.

## 2. Architectural layered view

Dependency direction is one way: the Alpaca entry calls Mount, Mount queues commands, the queue consumer calls Device, Device calls Adapter, Adapter calls Transaction, Transaction calls Transport. Failures travel upward as typed results or as exceptions captured by the queue; nothing travels downward except commands.

```mermaid
flowchart TB
	subgraph ALP["Alpaca entry"]
		T["Telescope.cs - SlewToCoordinatesAsync, MoveAxis, AbortSlew"]
	end
	subgraph MNT["Mount layer"]
		M["Mount / SlewController / SkyGoTo"]
		TK["OnUpdateServerEvent poll tick<br/>CheckPositionHealth, CheckAxisLimits, voltage gate 5 s"]
		PH["PositionFreshnessMonitor, LimitDebouncer"]
	end
	subgraph QUE["Queue"]
		Q["SkyQueue - one consumer task<br/>SkyAxisGoToTarget, SkyUpdateSteps, SkyIsAxisFullStop"]
	end
	subgraph DEV["Device layer - SkyWatcher.cs"]
		D["AxisGoToTarget, AxisStop, UpdateSteps (T3)<br/>RunWithStatusCheck"]
	end
	subgraph ADP["Adapter layer - Commands.cs"]
		A["ReadAtomicRaw, TryReadPair, GetAxisStatus<br/>AxisSlewTo_Advanced, SetMotionMode, SetGotoTargetIncrement<br/>position source step-down"]
	end
	subgraph TXN["Transaction layer - Commands.cs"]
		X["CmdToMount (throws) / TryCmdToMount (status)<br/>Transact: Resync, SendRequest, ReceiveResponse, retry"]
	end
	subgraph TRN["Transport"]
		P["ISerialPort - GsSerialPort"]
	end
	T --> M
	TK --> Q
	M --> Q
	Q --> D
	D --> A
	A --> X
	X --> P
	P -. "bytes / timeout" .-> X
	X -. "TransactionStatus or MountControlException" .-> A
	A -. "steps, status, or exception" .-> D
	D -. "callback or exception" .-> Q
	Q -. "Successful / Exception" .-> M
	PH --- TK
```

Solid arrows are calls going down; dotted arrows are results coming back up. Errors travel upwards as `TransactionStatus` (non-throwing reads), as `MountControlException` (`ErrNoResponseAxis1/2`, `ErrTooManyRetries`, `ErrNotConnected`) on throwing calls, then as `Successful=false` plus `Exception` at the Queue; the Mount layer classifies them with `MountErrorClassifier.IsTransient`. The sunny-day and fault sequences for a status read (diagrams B1-B5) and a move command (C1-C5), for both command sets, are in `SerialTransaction-Sequences.md`; per-layer ownership is in section 2.1.

Note on the Transaction and Adapter layers: they live in the same class (`Commands`) and file, as in the original code. The separation is by method and by rule (what each method may decide), not by assembly. The plan's idea of extracting a separate `SerialTransaction` helper was not carried out.

### 2.1 Error ownership

| Failure | Owning layer | Handled by | What goes up |
|---|---|---|---|
| Late, missing or extra bytes; reply for an earlier command; host stall | Transaction | Final read, read-based drain, one outstanding command, stall retry | Nothing unless retries are exhausted |
| Wrong reply length or shape | Transaction | Shape table; drain and resend (inquiries) | Nothing unless retries are exhausted |
| Mount `!` reply, lock timeout, retries exhausted | Transaction | Typed status; no `K`, no sleep | The typed status from `TryCmdToMount`. The throwing wrapper `CmdToMount` turns `Timeout`, `Rejected` and `BadShape` into `MountControlException(ErrNoResponseAxisN)` (and sets `MountConnected=false`), returns null on `LockTimeout`, and an `IOException` becomes `ErrNotConnected`. More than `ConErrMax` (10) failed commands raises `ErrTooManyRetries` |
| Timer reply inconsistent (not newer, wrong interval) | Transaction | T1/T2/T5; one immediate re-read when more attempts are allowed | `TimerReject` (not a position-source step-down) |
| A queued command throws | Queue | `CommandBase.Execute` catches it; the caller waits on the result (40 s limit) | `Successful=false` plus `Exception`; `Queue Read Timeout` after 40 s. Fire-and-forget commands (`SkyUpdateSteps`) report nothing, so the Mount layer infers the failure from the missing position |
| Command may or may not have taken effect | Device | One status read, accept if visible, else resend once | Confirmed success or the failure |
| Gross corruption in a position value (advanced path only) | Device | T3 plausibility; one re-read; keep last accepted | Nothing published (appears as a missed poll) |
| Basic-set pair built across a resync | Adapter | Bracketed pair restarts from axis 1 | A good pair or `PairGap` |
| Missed polls, stale position, link down | Mount | Miss counter, freshness watchdog, classifier | `MountStop` or a stop of the axes |
| Slew fails | Mount (`SlewController`) | Force stop of the axes, slew and mount exceptions set, tracking left off | The slew exception, read by the next client call |
| Slew aborted by the client | Mount (`AbortSlewAsync`) | Tracking off, cancel, stop; a tail task waits up to 10 s for the slew task to finish, then restores the remembered tracking state | Nothing (a timeout is logged and tracking is not restored) |
| Limit reached | Mount | Debounce on two distinct positions | Stop, park or log |

Rule used in review: an upper layer never compensates for a lower-layer fault by inspecting values on an advanced mount. The one value check (T3) lives in the Device layer because it judges a value, not a reply, and it is a coarse gross-corruption guard, not a tracker. The Adapter never owns a retry policy or stops the mount. The Transaction layer never sends `K`, sleeps for motion or changes the position source on a timeout.

## 3. Transport layer

No code change. Two properties are relied on and one is deliberately not: `ReadExisting` and `Write` are used; `DiscardInBuffer` is still called but is not trusted (it is a no-op on `SerialOverUdpPort`), so correctness never depends on it.

## 4. Transaction layer (`Commands.cs`)

### 4.1 Flow of one transaction

```mermaid
flowchart TD
	S([TryCmdToMount]) --> L{"lock _syncObject<br/>TryEnter 50 ms, up to 6 tries,<br/>3 ms sleeps"}
	L -- not acquired --> LT[/LockTimeout/]
	L -- acquired --> R["Resync<br/>ReadExisting; if reply outstanding or stray data:<br/>DrainUntilQuiet (quiet 100 ms, cap 500 ms);<br/>then DiscardIn/OutBuffer"]
	R --> W["SendRequest<br/>stamp Last*RunTime, write, mark reply outstanding"]
	W --> RX["ReceiveResponse<br/>read to CR or ReadTimeout, then one final read"]
	RX --> C{classify}
	C -- "elapsed well above ReadTimeout<br/>(host stall)" --> R
	C -- "no reply / bad shape / extra data<br/>and attempts left (inquiry or stop only)" --> R
	C -- "!n reply" --> RJ[/Rejected/]
	C -- "attempts exhausted" --> F[/Timeout, BadReply or BadShape/]
	C -- "valid reply" --> OK[/Ok/]
```

A host stall is retried without using up an attempt (up to 3 free retries). Commands that are not inquiries or stops are sent once, so only the "valid reply", "`!n` reply" and "attempts exhausted" exits apply to them.

### 4.2 Behaviours added

| Item | Behaviour |
|---|---|
| One outstanding command | `_replyOutstanding` is set on send and cleared when the CR is read. An abandoned reply forces a read-based drain before the next send. |
| Final read | After the timeout loop one more `ReadExisting`, so a reply that arrived during a host stall is not lost and then misread as the next command's reply. |
| Host-stall awareness | Stopwatch ticks around write and reply. A stall is retried (up to 3 free retries) and does not count as a mount failure. |
| Reply-shape table | `TryGetReplyShape` (`Commands.cs` 1951). Strict (a mismatch is `BadShape`: drained and resent, never decoded): inquiries `a b c d e h i j m q s D` = 6 hex, `g` = 2, `f` = 3, `X0001 X0002 X0003 X0005 X0006 X0007 X000B X000E` = 8 hex, `X0F` = 32 hex. Every strict shape was confirmed on a real mount (COM3, 115,200 baud, firmware 3.2F, 2026-12-06). Advisory (logged once, reply accepted, because they are sent once): set and action commands `E F G H I J K L M O P S T U V W`, `X01 X02 X04 X05`. `W` accepts the synthetic `=000000` built from the EQ6-R `!0` reply. `:k` is not in the table (that mount replies `!0`). Commands with no entry are accepted and logged once. |
| Inquiry-only resend | `IsInquiry` (a-j, q, s, D, `X00xx`, `X0F`) and stops (`K`, `L`, `X0504`) are resent; every other command is sent once, so a lost reply can no longer repeat a move. |
| `!` replies | A `!0`-`!9` reply ends the transaction as `Rejected`. The field-proven workarounds (EQ6-R `q`/`W`, `O`, `!8`) are kept. |
| Extra data | After a valid reply the line is checked for stray data. Data in the same read as the reply, or one non-blocking `ReadExisting`, is always checked. The `ExtraDataWindow` (3 ms) wait is used only inside a basic-set pair read (nothing else tells axis 1 from axis 2) and for `SuspectLineTime` (2 s) after a resync, retry or stall. For an inquiry, extra data discards the reply and the attempt fails. For a set command the reply is kept and a warning is logged, because a resend could repeat the change; the Device-layer status check confirms the effect. A clean line pays no wait; a late stray frame is caught by the next send's resync. |
| Reply wait | `ReceiveResponse` spins with `Thread.Yield()` for `ReplySpinTime` (20 ms), then falls back to `Thread.Sleep(1)`. `Sleep(1)` can sleep a whole 15.6 ms Windows timer tick, which put a floor under every reply however fast the link. |
| Poll attempts | The position poll makes one attempt; the next timer tick is the retry. |
| Failure counting | `_conErrCnt` counts failed commands, not attempts. |
| Side effects removed | The `K` to both axes on a failed command and the `K` plus 500 ms sleep on `!2` are gone. |

### 4.3 Mount-timer reply validation (Phase 5)

The `:X10F` reply is `=` + axis 1 (8 hex) + axis 2 (8 hex) + a 64-bit timer (16 hex), in microseconds, counting from 0 at power-up (Extended Command Set v1.17, sections 2.8 and 2.11). `ReadAtomicRaw` decodes it and `AcceptTimer` checks it against the last accepted reading under `_timerLock`:

| Check | Rule |
|---|---|
| T2 | The timer must be strictly newer than the last accepted reading. |
| T5 | A step back of more than 60 s is a clock reset (power cycle or `0B`): logged, baseline replaced, sample accepted. |
| T1 | The mount interval must lie between (send of this read minus reply of the last read) and (reply of this read minus send of the last read), plus 20 ms and 0.1% slack. This binds a reply to its request without needing a host-to-mount clock offset. |
| Rebaseline | Three consecutive rejects replace the baseline (forward `0B` jump or a stuck state). |

Andy's decision: all timer uses are differences between two readings, so clock drift is ignored (the 0.1% allowance keeps it irrelevant over long gaps). A failure is `TransactionStatus.TimerReject`, which does not step the position source down. When more than one attempt is allowed a rejected timer is read once more at once.

```mermaid
flowchart TD
    A([:X10F reply decoded: axis1, axis2, timer]) --> T5{"timer stepped back<br/>by more than 60 s?"}
    T5 -- yes --> RB1["log clock reset<br/>replace baseline<br/>accept sample"]
    T5 -- no --> T2{"timer strictly newer<br/>than last accepted?"}
    T2 -- no --> RJ
    T2 -- yes --> T1{"mount interval inside host window<br/>[send_k - reply_k-1, reply_k - send_k-1]<br/>+ 20 ms + 0.1%?"}
    T1 -- yes --> OK[/"accept: update baseline, Ok"/]
    T1 -- no --> RJ["reject: TimerReject<br/>count consecutive rejects"]
    RJ --> N{"3 consecutive rejects?"}
    N -- yes --> RB2["replace baseline"]
    N -- no --> RR["one immediate re-read<br/>only if maxAttempts > 1"]
```

Known limitation (found while writing this document): `AcceptTimer` runs after the serial lock is released. If two threads sample at once (for example the timer poll and the pulse-guide thread's `UpdateSteps`), the later transaction can be accepted first and the earlier one then looks like a step back and is rejected as `TimerReject`. The poll uses one attempt, so that sample is a missed poll; three consecutive rejects are needed to rebaseline, so one occurrence is harmless, but it can add noise to the log. Moving the accept inside the lock would remove it. This is not fixed on the branch.

## 5. Command-set adapter layer (`Commands.cs`)

### 5.1 Position source ladder

`PositionSource` is `Atomic` (`:X10F`), `SingleAxis` (`:X10003`/`:X20003`) or `Basic` (`:j`). Mounts without the advanced set always read `:j`.

- A connect-time probe (`ProbePositionSource`, called from `LoadMountDefaults`) reads `:X10F`. A rejected, malformed or wrong-shape reply steps down. A silent mount does not (that is a link problem).
- At run time, three consecutive rejected, malformed or wrong-shape samples step down one level. Timeouts and `TimerReject` do not count.
- Only the position source changes, never the command set. The ladder goes Atomic to SingleAxis first (the previous advanced-mount behaviour) rather than straight to `:j`.

```mermaid
stateDiagram-v2
    [*] --> Probe: connect (LoadMountDefaults)
    Probe --> Atomic: :X10F valid and advanced set present
    Probe --> SingleAxis: :X10F rejected, malformed or wrong shape
    Probe --> Basic: no advanced command set
    Atomic --> SingleAxis: 3 consecutive Rejected / BadShape / BadReply
    SingleAxis --> Basic: 3 consecutive Rejected / BadShape / BadReply
    Atomic --> Atomic: Timeout or TimerReject (no step-down)
    SingleAxis --> SingleAxis: Timeout (no step-down)
```

### 5.2 Atomic read

One `:X10F` per sample returns both axes and the timer. Raw values are signed 32-bit divided by the resolution factor. `TryGetSteps`, `GetAxisPositionsNaN`, `GetAxisPosition`, `GetAxisPositionNaN`, `GetAxisPositionCounter`, `GetStartupPosition` and `TryGetAxisSteps` use it on the Atomic source. `TryGetSteps` has an overload that also returns the timer (`-1` on the per-axis sources).

### 5.3 Bracketed pair (basic and single-axis sources)

Axis 1 then axis 2 are read under one hold of the serial lock so nothing is interleaved. The pair restarts from axis 1 if either read fails, if a resync/drain/failed attempt/stall retry happens between the two replies (`_lineEvents`), if the source changes mid-pair, or if the span exceeds the fixed `PairSpanLimitMs` (250 ms, sized for USB hub load; it is not measured or adjusted at run time). A pair that never qualifies is `PairGap` with both axes NaN. No quality flag is published and no filter is used. Replies inside a pair always get the 3 ms extra-data window, because the basic reply carries no axis identity.

### 5.4 Status and other reads

`GetAxisStatus` and the basic `GetAxisPositionCounter` throw `ErrNoResponseAxisN` on a missing reply instead of indexing or parsing null. `TryGetAxisSteps` returns a typed status and `GetAxisStepsNaN` wraps it, so the poll no longer swallows serial exceptions.

## 6. Device layer (`SkyWatcher.cs`)

| Change | Detail |
|---|---|
| Status confirmation (R7) | `RunWithStatusCheck` wraps `AxisStop`, `AxisStopInstant` and `StartMotion`. After a no-reply failure it reads axis status once. If the effect is visible (full stop for a stop; not full stop for `J`) it accepts; otherwise it resends once; then the failure propagates. The two direct pulse-guide `StartMotion` sites are not wrapped. |
| Single atomic read for both axes | `GetPositionsInDegrees`, `GetSteps` and `UpdateSteps` take both axes from one transaction. The six discarded "read for plotting" position reads were removed. |
| T3 plausibility | In `UpdateSteps`, on the advanced path only, each axis step change since the last accepted sample must fit `15 deg/s x mount-timer interval + 1 deg`. On failure one re-read; if that also fails the last accepted position is kept and a warning is logged. On by default (`PlausibilityCheckEnabled`, an `internal` property with no setting or UI). |
| `UpdateSteps` failures | A `PairGap` is read once more. An exception inside `UpdateSteps` is logged at Information level and swallowed, so a failed poll publishes nothing and the Mount layer sees it as a missed poll. |
| Low-voltage event | `OnLowVoltageEvent(bool state)` raises `LowVoltageEvent` with `LowVoltageEventArgs.State`, so the flag can clear as well as set. |
| MoveAxis time base | `GetAxisPositionDate` on the advanced set returns one `:X10F` and the mount timer (as `DateTime` ticks, 10 per microsecond) as the sample time. The basic set keeps host send time. |

## 7. Mount, safety and consumer layer (`GreenSwamp.Alpaca.MountControl`)

New helpers in `PositionHealth.cs` (clock-injectable, unit tested):

| Helper | Role |
|---|---|
| `PositionFreshnessMonitor` | Counts missed polls. Fatal needs 3 consecutive misses and a position at least 3 s old. Stale limit while moving is `max(3000 ms, 2 x timer period)`. |
| `LimitDebouncer` | A limit counts only when seen on two distinct positions (keyed to the position sequence, not ticks). |
| `PeriodicGate` | 5 s cadence for the voltage and Axis-1 status read. |
| `MountErrorClassifier` | `ErrNoResponseAxis1/2` and `TimeoutException` are transient; everything else is fatal. |

Wiring:

- **Tick (`Mount.Serial.cs`):** `ReceiveSteps` records each stored position. A poll issued on the previous tick with no position since counts as a miss. One miss is logged only. Transient exceptions in the tick are logged and counted; fatal ones keep the `MountStop` path. The monitor resets before the timer starts. Poll failures are inferred from missing positions because `UpdateSteps` is fire and forget.
- **Freshness watchdog:** while slewing, moving an axis or pulse guiding, a position older than the stale limit stops the axes once per episode (`MountStopAxes`).
- **Limits (`Mount.Lifecycle.cs`):** `CheckAxisLimits` acts only on the debounced condition; `ClearLimitWarningState` resets the evidence.
- **Ignored waits handled:** `AtHome` keeps the last known state, `SyncToAltAz` throws `TimeoutException` like `SyncToTargetRaDec`, and the alt-az tracking-rate update keeps the current rate and retries next interval (`Mount.Tracking.cs`).
- **Voltage:** read every 5 s (was every tick) with an Axis-1 status read on the same cadence; failures keep the last value; the low-voltage latch now clears.
- **MoveAxis stop confirmation:** a transient read failure skips that 200 ms sample; the 5 s window (`MoveAxisStopConfirmSeconds`, was 15 s) bounds the wait; a fatal error ends it as before.
- **Slew settle and visibility:** the settle wait is applied by `SlewController` (`Task.Delay` after `CompleteAsync`, so tracking is already restored), not inside `SkyGoTo` or `SimGoTo`. `Slewing` stays true through the settle, and Alpaca `Tracking` stays true during RA/Dec slews that end with tracking on (`TrackingVisibleDuringSlew`). An abort during the settle takes the normal cancellation path.
- **Not done:** COM/USB recovery (item 7) and safe stop (Phase 4b). A fatal error still calls `MountStop()`, and a failed stop is not retried in the background.

## 8. Test support

| Item | Purpose |
|---|---|
| `FaultInjectingSerialPort` | Scripted replies per command with delay, drop, truncate, noise, swap, throw on write and a stall injector. |
| `InternalsVisibleTo` | `Mount.SkyWatcher` and `MountControl` expose internals to `MountControl.Tests`. |
| Test classes | `CommandsTransactionTests`, `CommandsAtomicPositionTests`, `CommandsBracketedPairTests`, `CommandsMountTimerTests`, `SkyWatcherStatusCheckTests`, `PositionHealthTests`. |
| Results at the last run | MountControl.Tests 96 passed, 3 skipped, 1 existing failure (`CarouselSettingsServiceTests.FirstRun_SeedsDefaultFile`). Server.Tests 128 passed, 1 existing failure (`TelescopeDriverTests.AsyncEquatorialSlew_WhenNotTracking_RejectsWithoutMotion`). |
| Hardware | Andy tested Phases 1-3b with his harness and ConformU (all passed). Phases 4 and 5 have unit tests only; they have not been run on a real mount. |

## 9. Latency implications

### 9.1 How to read this section

The estimates below are derived from the code constants and from the wire-time table in GSServer document 2 (8N1, 10 bits per character; appsettings default 9600 baud, `ReadTimeout` 1000 ms). Real-mount figures exist only for 115,200 baud: the monitor log of 2026-12-06 20:30-20:43 (advanced set, COM3, 23 slews, about 9,000 transactions) gives `:X10F` 6.4 ms average (3,744 reads, maximum 51 ms), `:X0001` status 2.1-2.2 ms, set and goto commands 2-4 ms, `:q` voltage 1.9 ms. Only about 0.2% of replies took 17 ms or more, none caused a retry, and Andy attributes them to Windows and USB variance. No 9600 baud log exists for this build, so every 9600 figure here is an estimate.

**Recommended link speed (Andy, 2026-12-06):** run at 115,200 baud wherever the connection allows it. All timing constants were tuned and tested at 115,200. The code is also correct at 9600, but a `:X10F` exchange is about 50 ms on the wire there, longer than the 20 ms `ReplySpinTime`, so the last part of the wait is polled with `Thread.Sleep(1)` and a reply can be noticed up to one timer tick (15.6 ms) late. A baud-derived spin time was considered and deferred until a 9600 session log shows it matters. Some users run 9600 on both command sets, so this is advice, not a requirement.

| Wire time (doc 2) | 9600 baud | 115200 baud |
|---|---|---|
| `:X10F` (both axes) | 49 ms | 4.1 ms |
| `:X10003` + `:X20003` | 37 ms | 3.1 ms |
| `:j1` + `:j2` | 25 ms | 2.1 ms |

### 9.2 Per-transaction cost components (all commands)

| Component | Healthy line | Fault path |
|---|---|---|
| Lock wait | Normally 0 | 50 ms x up to 6 tries plus 3 ms sleeps, about 320 ms, then `LockTimeout` (unchanged constants) |
| Resync before send | One `ReadExisting`, no wait | `DrainUntilQuiet`: at least 100 ms quiet, capped at 500 ms, only if a reply was abandoned or stray data is present |
| Extra-data check after a valid reply | One non-blocking `ReadExisting` on a clean line. Inside a basic-set pair, or within 2 s of a fault, up to 3 ms (a busy yield loop) | Extra data fails the attempt and forces the drain above |
| Reply wait | Spins for up to 20 ms, so a reply is seen within about its wire time | After 20 ms falls back to `Thread.Sleep(1)`, which can quantise to a 15.6 ms tick |
| Final read after timeout | None | One `ReadExisting` (negligible) |
| Resend | None | Inquiries and stops only, up to 5 attempts each (`MaxCommandAttempts`, was 11; P2, 2026-12-11), each bounded by the reply wait (`ReplyWait`, at most `ReadTimeout`; P1) |

At 115200 baud the 3 ms extra-data window would be comparable to the whole wire time of a read, so it is no longer paid on a clean line, except inside a basic-set pair where it is the only guard against an axis mix-up. The spin-then-sleep reply wait removes the timer-tick floor. At 9600 baud the extra-data window is not large against 49 ms (one character is about 1 ms, so 3 ms is about three characters), but a reply longer than the 20 ms spin falls back to `Thread.Sleep(1)` and can be noticed up to 15.6 ms late (see the recommended link speed above).

### 9.3 Position reads (the poll and every position consumer)

- **Advanced mount:** one `:X10F` replaces two single-axis reads. This removes one request/reply turnaround, one lock acquisition, and one resync and extra-data check per sample. Wire time is slightly longer than one `:X10003` (49 ms against about 18 ms per axis at 9600 baud) but shorter than two reads plus overhead is likely, so net latency is expected to be equal or better at 9600 baud (not measured). At 115,200 baud the real-mount log shows 6.4 ms per `:X10F` on average. The timer checks add only arithmetic under a lock (microseconds).
- **Advanced mount fault cases:** a `TimerReject` costs one extra transaction when more than one attempt is allowed (not on the poll). A T3 rejection costs one extra read inside the queued `SkyUpdateSteps` command.
- **Basic mount:** the bracketed pair holds the serial lock for both reads, so another thread can wait up to about two round trips for the line (it already retries the lock six times over 50 ms). A pair restart costs a further pair. This path adds no filter.
- **Poll cadence:** the timer period is unchanged (default 2000 ms). Voltage is read every 5 s instead of every tick, which removes one transaction from most ticks and adds one status read every 5 s.
- **Position age:** the position seen by consumers is unchanged in age for the same poll period. A failed poll still leaves the previous position; the age now grows visibly, and the watchdog (3 s minimum) acts on it.

### 9.4 Slews (GoTo, precision GoTo, pulse GoTo)

- **Start of slew:** `AxisMoveSteps` on the advanced path reads the position (`GetAxisPositionCounter`, now an atomic `:X10F`) before `AxisSlewTo_Advanced`; latency is one read, as before. The `J` start is wrapped by `RunWithStatusCheck`: a lost reply now costs one extra status read (and at most one resend) instead of the previous repeated sends and `K` to both axes. A healthy start is unchanged.
- **Slew start reads (2026-12-06):** on the advanced set `SkyWatcher.AxisGoToTarget` no longer reads the axis position, because it was only written to the log (`AxisSlewTo_Advanced` sends an absolute target). A slew start now sends two `:X10F` reads instead of four (measured in the 2026-12-06 20:30 log). The position is logged by the callers from values they already hold: `SkyGoTo` (`RaPreCorr|Pos:`), `SkyPrecisionGoto` and the pulse goto (`Pos|Target|Delta`). The basic set still reads the position in `AxisGoToTarget` because it needs it to compute the move. The origin of the two remaining reads at slew start has not been traced.
- **Precision GoTo loop (up to 5 iterations):** each iteration still takes a fresh `GetRawDegrees()` after `WaitUpdateMountPosition`. Andy rejected the cached-position alternative on freshness grounds (cached sample older by a round trip plus the queue hop, mostly on Axis 1). With the atomic read each iteration's fresh read is one transaction instead of two, and the two goto commands no longer each read the position, so the loop is shorter by about three transactions per iteration.
- **`WaitUpdateMountPosition`:** default wait is now 250 ms (500 ms or 5000 ms in callers). Because a rejected or failed read publishes nothing, a waiter in that window now times out instead of being released; `SkyWatcher.UpdateSteps` reads once more when a pair is discarded (`PairGap`) to make that rare. The callers now handle a `false` result (transient, logged, skip) instead of ignoring it, so stale data is not used, but a slew step can wait the full timeout (up to 5 s in precision GoTo) when a poll fails.
- **Watchdog during a slew:** if no position arrives for `max(3 s, 2 x timer period)` the axes are stopped. With the default 2 s timer period that is 4 s.
- **Fatal path:** three missed polls and a 3 s-old position raise a fatal error; at the default 2 s period that is about 6 s from the last good position to `MountStop`.

### 9.5 Pulse guiding

- The pulse start time is still the host time stamped in `SendRequest` for the `:I` command (`LastI1RunTime`), and the duration wait still uses `Thread.Sleep(10)` steps, so guide-pulse timing is not changed by this branch.
- After a pulse, `UpdateSteps()` is now one `:X10F` instead of two reads, which shortens the post-pulse tail by one turnaround.
- The pulse thread still runs on `Task.Run` and calls `Commands` directly, so it contends for the serial lock with the queue and the poll. Lock waits are unchanged (up to about 320 ms before a `LockTimeout`). A transaction that takes longer than before is the main risk to pulse timing: the drain (100-500 ms) and the 3 ms extra-data check only apply on the fault path and per transaction respectively. A `StartMotion` or `:I` delayed by a draining poll would lengthen the actual pulse; this is the same exposure as before but with a longer fault-path drain.
- Not changed: the pulse-start `LockTimeout` policy, the tracking-rate restore retry in the `finally` block and the pulse-thread priority. Plan section 4A proposes them; they remain open. In `finally`, `AxisStop` now goes through `RunWithStatusCheck`.
- Concurrency note: the post-pulse `UpdateSteps` can overlap the timer poll, which is the situation for the timer-validation limitation in section 4.3.

### 9.6 Axis movement (`MoveAxis`)

- Starting or changing a MoveAxis rate uses `AxisSlew` and the status-confirm wrapper described above. On the advanced set a rate change is `AxisSlew_Advanced` (no stop and wait); on the basic set a direction or speed-mode change still stops, then polls status every 25 ms for up to 3.5 s. These loops are unchanged.
- **Stop confirmation (`ConfirmMoveAxisStopAsync`):** samples every 200 ms and needs three stable velocity samples inside 5 s (`MoveAxisStopConfirmSeconds`; it was 15 s until 2026-12-06), so a normal confirmation takes at least about 600-800 ms. Measured: six confirmations in the 2026-12-06 20:30 log each took 1.24 s from the stop request, with no timeouts. On advanced mounts each sample is one `:X10F` and uses the mount timer as the time base, so timestamp jitter from host send time and queueing no longer adds velocity error and a non-increasing timestamp cannot occur. A transient failed read now delays confirmation by one sample (200 ms) instead of ending it with an error; confirmation can therefore take longer on a noisy link but no longer fails on a single miss.
- The "stopping stays pending" behaviour on a timeout is unchanged; only the window was shortened from 15 s to 5 s, about four times the measured time.

### 9.7 Hand controller actions

- `GetRawSteps` calls use the atomic read on advanced mounts, so each anti-lash step sample is one transaction (the same number of transactions as before for a single axis, with the added timer validation).
- **Not changed:** the anti-lash wait loops in `SendHcMoveSkyWatcher` still poll `SkyIsAxisFullStop` with no delay between transactions for up to 2 s per axis. The plan proposed a short delay (about 50 ms), but it is not implemented on this branch. The loop therefore saturates the serial line during a Dec or RA move as before, and any lost status reply is now handled by the transaction layer rather than by `K` to both axes.
- The HC slew-rate application and the `SkyAxisMoveSteps` path are as before. Failures during an HC move are reported as typed failures to the queue consumer; there is no HC-specific recovery.

### 9.8 Stop and abort

| Path | Latency effect |
|---|---|
| `AxisStop` / `AxisStopInstant` (Device) | A healthy stop is unchanged (one transaction). On a lost reply: one status read (an inquiry, resent up to 5 times, each bounded by the reply wait) and, if the axis has not stopped, one resend of the stop. Before the branch the transaction layer sent `K` to both axes and resent the stop up to 11 times. Worst case is about as long, but now the second axis is no longer stopped as a side effect of the first axis's failure. |
| Stop commands in the Transaction layer | `K`, `L`, `X0504` are still resent, now up to 5 times (was 11). Each failed attempt waits the `ReplyWait` value (about 100 ms at 115,200 baud, about 150 ms for `:X10F` at 9600; `ReadTimeout` if the baud rate is unknown) plus up to 100 ms drain and a 10 ms pause. By arithmetic, not measured on a dead link, a dead link holds the serial lock for about 1.1-1.3 s per inquiry. P1/P2, 2026-12-11. |
| `AbortSlewAsync` / `AbortSlewCore` | Unchanged control flow: tracking off, cancellation request, then `SkyTasks(StopAxes)`; it returns at once. The cancelled slew task force-stops the axes and does not restore tracking while an abort is in progress; a tail task then restores the remembered tracking state, or logs a warning if the slew has not finished after 10 s (sequence diagram C4). The stop goes through the command queue, so it waits behind whatever command the consumer is running (including a poll or status loop) and behind the serial lock. The 100 ms status polling and 5 s limit in `AxesStopValidate`, and the 10 s wait for slew cancellation, are unchanged. |
| `MountStopAxes` | Calls `AxesStopValidate` (100 ms sleep, status loop to 5 s). Unchanged. |
| Freshness-watchdog stop | New: during commanded motion a position older than `max(3 s, 2 x timer period)` triggers `MountStopAxes`. Time to first stop is the staleness limit plus the next timer tick (up to about 4-6 s at the default 2 s period). It is not a fast stop. Shortening it means a shorter timer period or a dedicated check. |
| Fatal error | Three misses and 3 s of position age, then `MountStop`. Slower than the original GSServer plan's 2 s stale-motion stop at the default timer period. |

What the branch does not give: a confirmed multi-round stop (safe stop, Phase 4b), a stop that bypasses the command queue and a serial lock held by another thread, or any recovery after the link fails. Until Phase 4b and item 7 exist, a stop that cannot reach the mount is reported but not retried in the background.

### 9.9 Summary table

| Operation | Expected effect on latency | Confidence |
|---|---|---|
| Advanced position sample | Same or lower (one transaction instead of two); no fixed extra-data wait on a clean line | Medium; needs measurement |
| Basic position sample | Slightly higher on retries (pair restart); lock held for both reads | Medium |
| Precision GoTo loop | Lower by about one turnaround per iteration; longer worst case if a poll fails (up to 5 s wait) | Medium |
| Slew start | Unchanged when healthy; shorter and safer on a lost reply | High |
| Pulse guide | Timing unchanged; post-pulse read shorter; lock contention exposure unchanged | Medium |
| MoveAxis stop confirmation | Longer by 200 ms per transient miss, but no longer fails on one miss; no timestamp jitter | Medium |
| Hand controller | Unchanged (no delay added); transport fixes only | High |
| Stop and abort | Healthy path unchanged; lost-reply path now confirms by status; stale-motion stop is 3-6 s at default timer | Medium |

## 10. Known gaps and follow-up decisions

1. Phase 4 item 7: COM and USB recovery (deferred). A fatal error still stops the mount via `MountStop()`.
2. Phase 4b: safe stop with confirmation, background retry and tracking restore (agreed in principle; design needed first).
3. Plan section 4A items not implemented: the hand-controller 50 ms status-loop delay, the pulse tracking-rate restore retry and typed pulse-start `LockTimeout`, the pulse `StartMotion` status check, and Phase 6 thread priority and link-derived timeouts.
4. Timer validation accepted outside the serial lock (section 4.3): a possible spurious `TimerReject` under concurrent sampling.
5. Hard-coded constants: the Phase 1 timings, the bracketed-pair limits, the 15 deg/s and 1 deg T3 values and the `PlausibilityCheckEnabled` switch have no setting. T3 uses constants, not the configured `MaxSlewRate`.
6. Phase 5 item 1: measure `:X10F` timer accuracy, `:X10006` frequency and clock reset behaviour on real mounts, and verify the T1 slack (20 ms plus 0.1%).
7. Basic mounts: whether a measured position filter is needed remains open until a real basic-mount session.
8. An optional `TryReadUntil` on `ISerialPort` would shorten the extra-data check and the drain, but it touches the WiFi class and has not been approved.
9. Baud-derived reply spin time (deferred, Andy 2026-12-06): at 9600 baud a `:X10F` reply is longer than the 20 ms spin. Build it (spin = wire time of request plus expected reply from the shape table, plus margin, capped) only if a 9600 session log shows late replies. It needs the link speed passed to `Commands`; `ISerialPort` has no baud property and the WiFi class is not to be touched.
10. The comment on `ExtraDataWindow` (`Commands.cs` line 60) still ties 3 ms to 9600 baud; the value is unchanged and is safe at both speeds.
11. The connect-time position source probe logs `Position source probe :X10F|Ok` at Warning (`Commands.cs` line 1093, `ProbePositionSource`) even when it succeeds. Information for `Ok` is suggested; not changed.
12. Two of the four `:X10F` reads at slew start remain and their callers have not been traced.
13. Hard-coded MoveAxis stop-confirmation window: now a local constant (`MoveAxisStopConfirmSeconds` = 5), not a setting.

## 11. Parameter reference

Every value that controls the behaviour described above. Line numbers are from the working tree at commit `bcffbe1` (checked 2026-12-06 21:33); they will drift as the files change. File paths are relative to the repository root `T:\source\repos\GreenSwampAlpacaServer`.

Only the settings in section 11.6 can be changed without a rebuild. Everything else is a hard-coded constant (accepted by Andy) and has no setting or UI. Constants shown as "Phase" were added by that phase of the plan; "existing" means present before the branch.

### 11.1 Transaction layer

File: `GreenSwamp.Alpaca.Mount.SkyWatcher\Commands.cs`

| Parameter | Value | Line | Description |
|---|---|---|---|
| `ThreadLockTimeout` | 50 ms | 53 (used 1869) | Time one `Monitor.TryEnter` waits for the serial lock. Existing. |
| Lock tries | 6 (`i <= 5`) | 1864 | Number of lock attempts in `TryCmdToMount` before `LockTimeout`. Existing. |
| Lock retry sleep | 3 ms | 1913 | Sleep between lock attempts. Together with the above, about 320 ms worst case. Existing. |
| `ConErrMax` | 10 | 56 | Continuous failed commands allowed before the connection is treated as lost. Was 50; changed by P2, 2026-12-11. |
| `MaxCommandAttempts` | 5 | 57 | Attempts for an inquiry or stop command (one constant for both). Every other command is sent once. Default value of the `maxAttempts` argument. Was 11; changed by P2, 2026-12-11. |
| `ResyncQuietTime` | 100 ms | 58 (used 2074) | Time the line must be quiet before the drain after an abandoned reply is considered finished. Phase 1. |
| `ResyncMaxTime` | 500 ms | 59 (used 2068) | Upper cap on one `DrainUntilQuiet`. Phase 1. |
| `ExtraDataWindow` | 3 ms | 60 (used 2091) | Time watched for extra bytes after a valid reply. Applied only inside a basic-set pair and while the line is suspect. The comment on the constant still mentions 9600 baud. Phase 1, narrowed 2026-12-06. |
| `ReplySpinTime` | 20 ms | 66 (used 2301) | How long `ReceiveResponse` spins with `Thread.Yield()` before falling back to `Thread.Sleep(1)`. Not baud-dependent; see the recommended link speed in section 9.1. 2026-12-06. |
| `BaseTime` | 50 ms | 67 | Added to twice the line time of the request and reply (10 bits per character) to give the `ReplyWait` of an inquiry or stop; clamped to `WaitFloor`..`ReadTimeout`. Set commands, an unknown baud rate (`LineBitRate` 0) and commands with no reply shape keep `ReadTimeout`. P1, 2026-12-11. |
| `WaitFloor` | 100 ms | 68 | Minimum `ReplyWait` (never above `ReadTimeout`). P1, 2026-12-11. |
| `ReplyGapTime` | 50 ms | 69 | Silence after some reply bytes have arrived before `ReceiveResponse` abandons the attempt. Applies to every command, including set commands, which are sent once. P1, 2026-12-11. |
| `LineBitRate` | `SerialPort.BaudRate`, else 0 | 132 | `internal` property set by `Initialize`; 0 means use the full `ReadTimeout`. P1, 2026-12-11. |
| `SuspectLineTime` | 2000 ms | 67 (used 2061) | Time after a resync, retry or stall during which every reply gets the extra-data window (`_suspectUntilTicks`, line 68, set by `MarkLineEvent`). 2026-12-06. |
| `MaxStallRetries` | 3 | 61 (used 2157) | Free retries per command after a host stall (an attempt that took longer than 1.5 x `ReadTimeout` with no reply). Phase 1. |
| Stall factor | 1.5 x `ReadTimeout` | 2158 | Elapsed time above which a no-reply attempt is classed as a host stall. Hard-coded literal. Phase 1. |
| Poll attempts | 1 | 914, 922 | `maxAttempts` passed by `TryGetSteps` and the poll path, so the next timer tick is the retry. Position reads for other callers use `MaxCommandAttempts` (826, 979, 988, 1222). Phase 1/3. |

### 11.2 Command-set adapter layer

File: `GreenSwamp.Alpaca.Mount.SkyWatcher\Commands.cs`

| Parameter | Value | Line | Description |
|---|---|---|---|
| `PositionRejectLimit` | 3 | 77 (used 1117) | Consecutive rejected, malformed or wrong-shape position replies before the source steps down (Atomic to SingleAxis to Basic). Timeouts and `TimerReject` do not count. Phase 3. |
| `PairSpanLimitMs` | 250 ms | 65 (used 953) | Fixed limit on the span of a per-axis pair; a longer pair is read again. Replaces the earlier `max(20 ms, 4 x axis-1 round trip)` rule, which was too tight under timer quantisation and risked drift if adapted. Not a setting yet. Phase 3b, changed 2026-12-06. |
| `AzgTiAdvancedSetSupportedVersion` | 3.40 | 516 (used 565) | For mount model 165 (AZ-GTi) only: firmware below this version has `SupportAdvancedCommandSet` set to false, so it reads `:j`. Existing. |

### 11.3 Mount-timer validation (Transaction layer, advanced mounts)

File: `GreenSwamp.Alpaca.Mount.SkyWatcher\Commands.cs`

| Parameter | Value | Line | Description |
|---|---|---|---|
| `TimerResetUs` | 60,000,000 us (60 s) | 80 (used 1181) | T5: a timer step back larger than this is treated as a clock reset, logged and rebaselined. Smaller step backs are rejected by T2. Phase 5. |
| `TimerToleranceMs` | 20 ms | 81 (used 1189) | T1: fixed slack on the host-side interval window. Phase 5. |
| `TimerToleranceFraction` | 0.001 (0.1%) | 82 (used 1189) | T1: proportional slack, covers clock-rate difference over long gaps. Phase 5. |
| `TimerRejectLimit` | 3 | 83 (used 1192) | Consecutive timer rejects before the baseline is replaced. Phase 5. |

### 11.4 Device layer (T3 plausibility)

File: `GreenSwamp.Alpaca.Mount.SkyWatcher\SkyWatcher.cs`

| Parameter | Value | Line | Description |
|---|---|---|---|
| `PlausibilityCheckEnabled` | `true` | 911 (used 957) | Switch for the T3 check. `internal` property: it can be set from tests (via `InternalsVisibleTo`) but has no setting or UI. Applies only to the advanced `:X10F` path. Phase 5. |
| `MaxPlausibleDegPerSecond` | 15.0 deg/s | 913 (used 940) | Largest axis rate allowed between two accepted samples, multiplied by the mount-timer interval. Well above any SkyWatcher slew rate. Phase 5. |
| `PlausibleMarginDeg` | 1.0 deg | 914 (used 940) | Fixed margin added to the T3 limit per axis. Phase 5. |
| T3 re-read | 1 | 957-962 | Number of immediate re-reads after a T3 violation before the last accepted position is kept. Hard-coded. Phase 5. |

### 11.5 Mount, safety and consumer layer

Files: `GreenSwamp.Alpaca.MountControl\PositionHealth.cs`, `Mount.cs`, `Mount.Serial.cs`, `Mount.Lifecycle.cs`

| Parameter | Value | File and line | Description |
|---|---|---|---|
| `DefaultMaxConsecutiveMisses` | 3 | `PositionHealth.cs` 41 (used 100) | Consecutive missed polls needed (together with the age below) for a fatal position error. Phase 4. |
| `DefaultStaleLimitMs` | 3000 ms | `PositionHealth.cs` 42 (used 100, 107) | Minimum position age for a fatal error, and the minimum stale limit while moving. Phase 4. |
| Stale limit factor | `Math.Max(3000, 2 x tick period)` | `PositionHealth.cs` 107 | Age above which a moving mount (slew, MoveAxis or pulse guide) triggers one automatic `MountStopAxes` per episode. Phase 4. |
| Monitor instance | defaults | `Mount.cs` 107 | `PositionFreshnessMonitor` created with the two defaults above and `Environment.TickCount64`. Reset on connect at `Mount.Serial.cs` 628. Phase 4. |
| `LimitDebouncer` required hits | 2 distinct positions | `PositionHealth.cs` 128; instance `Mount.cs` 108; used `Mount.Lifecycle.cs` 89 | Number of distinct positions on which a limit must be seen before the limit action runs. Reset at `Mount.Serial.cs` 630 and `Mount.Lifecycle.cs` 108. Phase 4. |
| Voltage / Axis-1 status interval | 5000 ms | `Mount.cs` 109; used `Mount.Serial.cs` 772 | `PeriodicGate` interval for the voltage read and the Axis-1 status read (was every tick). Reset at `Mount.Serial.cs` 629. Phase 4. |
| Transient error classes | `TimeoutException`, `ErrNoResponseAxis1`, `ErrNoResponseAxis2` | `PositionHealth.cs` 186-188; used `Mount.Serial.cs` 791, `Mount.Lifecycle.cs` 415 | Errors on the timer tick treated as transient (log and count). Everything else is fatal (`MountStop`). Phase 4. |
| MoveAxis stop sample interval | 200 ms | `Mount.Lifecycle.cs` 409 | Delay between velocity samples in `ConfirmMoveAxisStopAsync`. Existing. |
| MoveAxis stable samples | 3 | `Mount.Lifecycle.cs` 437 | Consecutive stable velocity samples needed to confirm. Existing. |
| MoveAxis confirmation window | 5 s (`MoveAxisStopConfirmSeconds`) | `Mount.Lifecycle.cs` 406 (used 407, 421, 460) | Time allowed for confirmation; also bounds the time a skipped transient read can delay it. Changed 2026-12-06 from 15 s; six real confirmations took 1.24 s. |
| MoveAxis velocity tolerance | `360 / stepsPerRev / elapsed + 1 arcsec` | `Mount.Lifecycle.cs` 432 | Tolerance in deg/s on the velocity comparison. Existing. |
| `WaitUpdateMountPosition` timeout | 250 ms default | `Mount.cs` 1459 | Default wait for a fresh position (was 100 ms; raised 2026-12-06 because `AtHome` timed out when a pair was discarded). |
| Position wait in callers | 500 ms / 5000 ms | `Mount.Tracking.cs` 389 (500); `Mount.cs` 1133, 1172; `Mount.Motion.cs` 638, 805 (5000) | Longer waits for tracking-rate update, sync and goto. A `false` result is now handled by the callers (Phase 4); the values are existing. |

### 11.6 Settings that act on these changes (changeable without a rebuild)

| Setting | Value | File and line | Description |
|---|---|---|---|
| `ReadTimeout` | 1000 ms in `appsettings.json` | `GreenSwamp.Alpaca.Server\appsettings.json` 203, 349, 487 | Serial read timeout per attempt. It scales the worst-case time of every retried command and the host-stall threshold (1.5 x). Model class `GreenSwamp.Alpaca.Settings\Models\SkySettings.cs` 48. |
| `ReadTimeout` fallback | 5000 ms | `GreenSwamp.Alpaca.MountControl\SkySettings.cs` 56, 1786 | Used when the configured value is 0 or negative. |
| `CheckInterval` | fallback 2000 ms | `Mount.Serial.cs` 627 (applied 632) | Timer period for the position poll. Sets the poll cadence and, through `2 x period`, the stale limit. |
| `BaudRate` | 9600 in `appsettings.json` | `GreenSwamp.Alpaca.Server\appsettings.json` 86, 232, 378 | Link speed. It sets the wire time of every command (see section 9.1). Recommended: 115,200 wherever the hardware allows; 9600 works on both command sets but is slower. The file default is a template value; an existing device keeps the value in its per-device settings file. No code constant or test depends on it. |
| `AltAzTrackingUpdateInterval` | 2500 ms | `appsettings.json` 73, 219, 365; `SkySettings.cs` 98 | Interval of the alt-az tracking-rate update that now waits for a fresh position. Existing. |

Not parameters of this change: WiFi/UDP settings (not touched), and any telemetry (none implemented).
