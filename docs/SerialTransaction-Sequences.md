# Serial Transaction Layer - Sequence and Layer Diagrams

Generated: 2026-12-07 16:45 (DRAFT 1: diagrams A, B1-B5, C1-C5; review before publishing)

Companion to `SerialTransaction-PositionReads-DesignDocument.md`. Diagrams are Mermaid and render on GitHub and in Visual Studio Code.
Both command sets are shown. "Advanced" is the extended `:X` set (`:X10F` atomic position, `:X0001` status, `:X04` goto). "Basic" is the legacy set (`:j` position, `:f` status, `:G :H :M :J` goto).
Positions are measured at 115,200 baud on COM3: `:X10F` 6.4 ms, `:X0001` about 2.1 ms, `:q` 1.9 ms, set commands 2-4 ms.

## Legend

| Layer | Code | Sees | Handles |
|-------|------|------|---------|
| Mount | `Mount*.cs`, `SlewController.cs`, `PositionHealth.cs` | exceptions from queue results, position age | transient vs fatal, freshness, limit debounce, `MountStop`, slew cancel/error |
| Queue | `CommandQueueBase`, `CommandBase` | exceptions thrown by commands | catches, sets `Successful=false`, 40 s result timeout |
| Device | `SkyWatcher.cs` | `TransactionStatus`, `MountControlException` | T3 plausibility, `PairGap` retry, `RunWithStatusCheck` resend |
| Adapter | `Commands.cs` (`ReadAtomicRaw`, `TryReadPair`, `AxisSlewTo_Advanced`) | `TransactionStatus`, replies | position source step-down, timer checks T1/T2/T5, throwing vs non-throwing wrappers |
| Transaction | `Commands.cs` (`TryCmdToMount`, `Transact`) | serial results | lock, resync, send, reply shape, retry, `ConErrMax` |
| Transport | `ISerialPort` (`GsSerialPort`; the WiFi port is out of scope) | bytes, timeouts | write/read |

`TransactionStatus`: `Ok, Timeout, Rejected, LockTimeout, BadReply, BadShape, PairGap, TimerReject`.

## A. Layered architecture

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

Errors travel upwards as: `TransactionStatus` (Transaction to Adapter/Device on non-throwing reads), `MountControlException` (`ErrNoResponseAxis1/2`, `ErrTooManyRetries`, `ErrNotConnected`) on throwing calls, then `Successful=false` plus `Exception` at the Queue, then the Mount layer classifies with `MountErrorClassifier.IsTransient`.

## B. Status read (axis positions)

Position polling is fire-and-forget: the timer tick queues `SkyUpdateSteps`; the Device layer delivers the result through a callback to `Mount.ReceiveSteps`. No caller waits on it.

### B1. Sunny day (advanced `:X10F`, with the basic `:j` pair alternative)

Code: `Mount.OnUpdateServerEvent` (Mount.Serial.cs), `Mount.UpdateSteps` (Mount.cs), `SkyUpdateSteps` (SkyCommands.cs), `SkyWatcher.UpdateSteps`, `Commands.TryGetSteps` / `ReadAtomicRaw` / `TryReadPair`, `TryCmdToMount`, `Transact`.

```mermaid
sequenceDiagram
	autonumber
	participant TK as Mount (poll tick)
	participant Q as Queue
	participant D as Device (SkyWatcher)
	participant A as Adapter (Commands)
	participant X as Transaction
	participant P as Transport
	participant H as Mount hardware

	TK->>TK: CheckPositionHealth (Evaluate: previous poll answered?)
	TK->>Q: new SkyUpdateSteps (fire and forget)
	TK->>TK: CheckAxisLimits (debounced)
	Q->>D: UpdateSteps()
	D->>A: TryGetSteps(out x, out y, out timerUs)
	alt Advanced set and source = Atomic
		A->>X: TryCmdToMount(Axis1, X, 0F00000000, attempts 1)
		X->>X: Monitor.TryEnter(lock, 50 ms)
		X->>P: Resync (drain stray bytes, discard buffers)
		X->>P: Write ":X10F00000000" CR
		P->>H: bytes
		H-->>P: "=" + 32 hex + CR
		P-->>X: reply
		X->>X: shape check (32 hex), extra-data check
		X-->>A: Ok + reply
		A->>A: parse axis1, axis2, timer
		A->>A: AcceptTimer: T2 newer, T5 clock reset, T1 delta in window
		A-->>D: Ok, steps, timerUs
	else Basic set (or SingleAxis source)
		A->>X: TryReadPair: hold lock, mark pair active
		A->>X: TryCmdToMount(Axis1, j) 
		X->>P: ":j1" CR
		H-->>P: "=" + 6 hex + CR
		X-->>A: Ok
		A->>X: TryCmdToMount(Axis2, j)
		X-->>A: Ok
		A->>A: pair span under 250 ms, no line event between reads
		A-->>D: Ok, steps (no timer)
	end
	D->>D: T3 IsPlausible (15 deg/s x timer interval + 1 deg)
	D->>TK: _stepsCallback = Mount.ReceiveSteps(steps)
	TK->>TK: SetSteps, _positionHealth.RecordPosition, CheckHomeState
```

### B2. Transaction-layer faults (status read)

Code: `Transact`, `ReceiveResponse` (both overloads), `Resync`, `MarkLineEvent`, `TryCmdToMount`.

```mermaid
sequenceDiagram
	autonumber
	participant A as Adapter
	participant X as Transaction
	participant P as Transport
	participant H as Mount hardware

	A->>X: TryCmdToMount(inquiry, maxAttempts)
	alt Lock busy
		X->>X: up to 6 x TryEnter 50 ms, Sleep 3 ms between
		X-->>A: LockTimeout (warning logged, no exception)
	else Reply timeout (no bytes)
		X->>P: Write
		P--xX: ReadTimeout
		X->>X: elapsed over 1.5 x ReadTimeout? host stall: free retry, max 3, MarkLineEvent
		X->>X: otherwise failedAttempts++, Sleep 10 ms, Resync, resend (inquiry only)
		X->>X: attempts exhausted: _conErrCnt++
		X-->>A: Timeout (MountConnected=false unless ignoreWarnings)
	else Reply is !n (command rejected)
		H-->>X: !0 to !9
		X->>X: _conErrCnt reset, no retry
		X-->>A: Rejected
	else Bare ! or !A (noise)
		X->>X: treated as no reply, retry path
	else Wrong shape (length or non-hex)
		X->>X: discard, _replyOutstanding, MarkLineEvent, retry
		X-->>A: BadShape (after attempts)
	else Extra bytes after the CR
		X->>X: inquiry: discard and retry. Set command: keep reply, log accepted
	else Too many consecutive failures
		X->>X: _conErrCnt over ConErrMax (50)
		X--)A: throws MountControlException(ErrTooManyRetries), count reset
	else Port IOException
		X--)A: throws MountControlException(ErrNotConnected, "IO Error")
	end
```

### B3. Adapter-layer faults (status read)

Code: `ReadAtomicRaw`, `AcceptTimer`, `NotePositionOutcome`, `StepDownPositionSource`, `ProbePositionSource`, `TryReadPair`.

```mermaid
sequenceDiagram
	autonumber
	participant D as Device
	participant A as Adapter
	participant X as Transaction

	D->>A: TryGetSteps
	A->>X: TryCmdToMount(X10F)
	alt Timeout or LockTimeout
		X-->>A: status
		A-->>D: status (not counted towards step-down)
	else Rejected, BadShape or BadReply (3 in a row)
		X-->>A: status
		A->>A: NotePositionOutcome: count, PositionRejectLimit = 3
		A->>A: StepDownPositionSource: Atomic to SingleAxis to Basic (never below Basic)
		A-->>D: status, next call uses the new source
	else Timer not newer (T2) or delta outside window (T1)
		A->>A: AcceptTimer rejects
		A->>X: read again at once (only when maxAttempts over 1)
		A-->>D: TimerReject
		A->>A: 3 consecutive T1 rejects: baseline replaced
	else Timer stepped back over 60 s (T5)
		A->>A: log clock reset, rebaseline
	else Basic pair spans over 250 ms, source changed, or line event between reads
		A-->>D: PairGap
	end
	Note over A: Connect time: ProbePositionSource does ReadAtomicRaw(3). Rejected, BadShape, BadReply step down. Logged at Warning even when Ok.
```

### B4. Device-layer faults (status read)

Code: `SkyWatcher.UpdateSteps` (about line 949).

```mermaid
sequenceDiagram
	autonumber
	participant Q as Queue
	participant D as Device
	participant A as Adapter
	participant M as Mount

	Q->>D: UpdateSteps()
	D->>A: TryGetSteps
	alt PairGap
		A-->>D: PairGap
		D->>A: TryGetSteps once more
	end
	alt Status not Ok (NaN)
		A-->>D: NaN
		D-->>Q: return, nothing published (Mount freshness monitor will see no new position)
	else Ok but T3 implausible
		D->>D: IsPlausible fails
		D->>A: read once more
		alt Second read plausible
			D->>M: _stepsCallback(steps)
		else Still implausible
			D->>D: keep last accepted position, log "Position implausible"
		end
	else Exception
		A--)D: MountControlException
		D->>D: log at Information, swallow
	end
```

### B5. Mount-layer faults (status read)

Code: `Mount.OnUpdateServerEvent`, `CheckPositionHealth`, `PositionFreshnessMonitor.Evaluate`, `LimitDebouncer`, `MountErrorClassifier`, `MountErrorHandler`, `MountStop` (Mount.Serial.cs, Mount.Tasks.cs, PositionHealth.cs).

```mermaid
sequenceDiagram
	autonumber
	participant TK as Mount poll tick
	participant PH as PositionFreshnessMonitor
	participant Q as Queue
	participant EH as MountErrorHandler

	TK->>PH: Evaluate(moving, period) at start of tick
	alt Previous poll outstanding (no position since)
		PH-->>TK: Missed (misses++), logged only
		alt misses at least 3 and age at least 3000 ms
			PH-->>TK: Fatal
			TK--)EH: MountControlException(ErrTooManyRetries)
			EH->>EH: MountStop, _mountError set
		end
	end
	alt Moving and age over max(3000 ms, 2 x period), once per episode
		PH-->>TK: Stale
		TK->>TK: MountStopAxes (axes only)
	end
	TK->>Q: queue SkyUpdateSteps
	TK->>TK: CheckAxisLimits: limit must be seen on 2 distinct positions (LimitDebouncer)
	opt Every 5 s (_voltageGate)
		TK->>Q: SkyGetControllerVoltage, then SkyIsAxisFullStop(Axis1) for the low-voltage bit
		Q--)TK: exceptions swallowed, last voltage kept
	end
	alt Exception in tick: TimeoutException or ErrNoResponseAxis1/2
		TK->>TK: MountErrorClassifier.IsTransient, log warning, _transientTickErrors++
	else Any other exception
		TK->>EH: MountErrorHandler(ex)
		EH->>EH: MountStop (cancel slews, stop timers, AxesStopValidate, close serial)
	end
```

## C. Move command (goto to a step position)

Full leg for an Alpaca `SlewToCoordinatesAsync`. Goto axis commands are queued and each axis is then polled for full stop. The settle delay and tracking restore are applied by `SlewController` after `SkyGoTo` returns.

### C1. Sunny day (advanced `:X04` and basic `:G :H :M :J`)

Code: `Telescope.SlewToCoordinatesAsync` (Telescope.cs 1548), `Mount.SlewAsync` (Mount.Motion.cs 941), `SlewController.ExecuteSlewAsync` (SlewController.cs 149), `Mount.SkyGoTo` (Mount.Motion.cs), `SkyAxisGoToTarget` (SkyCommands.cs), `SkyWatcher.AxisGoToTarget`, `Commands.AxisSlewTo_Advanced`, `SetMotionMode`, `SetGotoTargetIncrement`, `SetBreakPointIncrement`, `StartMotion`.

```mermaid
sequenceDiagram
	autonumber
	participant C as Alpaca client
	participant T as Telescope
	participant SC as Mount / SlewController
	participant Q as Queue
	participant D as Device (SkyWatcher)
	participant A as Adapter (Commands)
	participant X as Transaction
	participant P as Transport

	C->>T: PUT slewtocoordinatesasync
	T->>T: checks (capability, range, parked, tracking, reachable)
	T->>SC: SlewRaDecAsync(ra, dec, tracking true)
	SC->>SC: ExecuteSlewAsync: Prepare (stop tracking), Slewing = true, tracking mask set
	SC-->>T: CanProceed (before movement completes)
	T-->>C: 200 OK (Slewing visible as true)
	SC->>SC: Task.Run ExecuteMovementAndCompletionAsync, then SkyGoTo
	SC->>Q: SkyTasks(StopAxes): SkyAxisStop x2
	SC->>Q: SkyAxisGoToTarget Axis1, Axis2 (queued)
	Q->>D: AxisGoToTarget(axis, targetRad)
	alt Advanced set
		D->>A: AxisSlewTo_Advanced(axis, target, rate)
		A->>X: CmdToMount(axis, X, "04" + 8 hex target + 16 hex rate)
		X->>P: Write, send once (set command)
		P-->>X: "=" CR
		X-->>A: reply
	else Basic set
		D->>A: GetAxisPosition (:j), compute steps, GetAxisStatus (:f)
		D->>A: SetMotionMode (:G), SetGotoTargetIncrement (:H), SetBreakPointIncrement (:M)
		D->>A: StartMotionChecked (:J)
		Note over A,X: each is CmdToMount, sent once
	end
	D->>D: SetSlewingTo
	loop every 125 ms per axis, 240 s watchdog
		SC->>Q: SkyIsAxisFullStop(axis) and GetCommandResult
		Q->>D: GetAxisStatus
		D->>A: X0001 (advanced) or f (basic)
		A-->>SC: full stop true/false
	end
	SC->>SC: SkyPrecisionGoto (max 5 tries), then SkyTasks(StopAxes)
	SC->>SC: CompleteAsync: MarkComplete restores tracking
	SC->>SC: settle wait (Task.Delay SlewSettleTime), Slewing stays true
	SC->>SC: mask cleared, Slewing = false
```

### C2. Transaction-layer faults (move command)

Code: `Transact` (set commands attempt once; stop commands `K`, `L`, `X0504` retry like inquiries), `CmdToMount`, `TryCmdToMount`.

```mermaid
sequenceDiagram
	autonumber
	participant A as Adapter
	participant X as Transaction
	participant P as Transport

	A->>X: CmdToMount(axis, X, 04...) set command
	X->>P: Write once (never resent: could double-apply)
	alt No reply (Timeout)
		X-->>X: TryCmdToMount returns Timeout, MountConnected = false
		X--)A: CmdToMount throws MountControlException(ErrNoResponseAxis1/2)
	else Reply "!n" (Rejected)
		X--)A: CmdToMount throws ErrNoResponseAxisN (no retry)
	else Wrong reply shape on a set command
		X->>X: advisory only: logged once and accepted
	else Stall on host (no reply, elapsed over 1.5 x ReadTimeout)
		X->>X: free retries, max 3, MarkLineEvent
	else Stop command (K, L, X0504) fails
		X->>X: retried as an inquiry, maxAttempts, Sleep 10 ms
	else Lock timeout
		X-->>A: LockTimeout: CmdToMount returns null silently
		Note over A: caller sees null: GetAxisStatus and similar throw NoResponse
	else Over ConErrMax (50)
		X--)A: ErrTooManyRetries
	end
```

### C3. Adapter and Device faults (move command)

Code: `SkyWatcher.RunWithStatusCheck` (about line 632), `AxisStop`, `StartMotionChecked` (about line 1282), `AxisGoToTarget`.

```mermaid
sequenceDiagram
	autonumber
	participant Q as Queue
	participant D as Device
	participant A as Adapter

	Q->>D: AxisStop / StartMotionChecked
	D->>A: send command
	alt Ok
		A-->>D: done
	else ErrNoResponseAxis1/2
		A--)D: MountControlException
		D->>A: GetAxisStatus once
		alt Effect visible (stopped, or moving)
			D-->>Q: accept as done
		else Effect not visible
			D->>A: resend once
			alt Second attempt fails
				A--)D: exception
				D--)Q: propagates
			end
		end
	end
	Note over D,A: AxisGoToTarget (:X04, or G H M J) has no resend: a failure propagates to the Queue. Basic path waits up to 3.5 s for full stop first.
```

### C4. Mount-layer faults (move command)

Code: `Telescope.AbortSlew` (Telescope.cs 1217), `Mount.AbortSlewAsync` and `AbortSlewCore` (Mount.cs 907-1011), `SlewController.RequestCancellation`, `ExecuteMovementAndCompletionAsync`, `HandleCancellationAsync`, `HandleErrorAsync`, `CleanupOperation`, `ForceStopAxesAsync` (SlewController.cs), `SlewOperation.HandleCancellation` and `HandleError` (SlewController.cs 804-845), `MountErrorHandler` (Mount.Tasks.cs 42), `Mount.MountStop` (Mount.Serial.cs).

```mermaid
sequenceDiagram
	autonumber
	participant C as Alpaca client
	participant M as Mount
	participant SC as SlewController (slew task)
	participant Q as Queue
	participant EH as MountErrorHandler

	Note over C,EH: Path 1 - client abort (also interrupts the settle wait)
	C->>M: AbortSlew
	M->>M: AbortSlewAsync: set _abortSlewInProgress, remember Tracking
	M->>M: AbortSlewCore: ApplyTracking(false)
	M->>SC: RequestCancellation (cts.Cancel)
	M->>Q: SkyTasks(StopAxes) after CancelAllAsync, rates cleared
	M-->>C: returns at once
	SC->>SC: OperationCanceledException in SkyGoTo wait or settle Task.Delay
	SC->>SC: HandleCancellationAsync: tracking mask cleared
	SC->>Q: ForceStopAxesAsync = MountStopAxes
	SC->>SC: operation.HandleCancellation: rates and _moveAxisActive cleared, _slewState = None
	SC->>SC: abort in progress, so tracking is NOT restored here
	SC->>SC: CleanupOperation: IsSlewing = false
	M->>M: tail task polls IsSlewing, up to 10 s
	alt Slew task finished in time
		M->>M: ApplyTracking(remembered state), _slewState = None, StartMoveAxisStopChecks
	else Still slewing after 10 s
		M->>M: log warning, tracking not restored
	end

	Note over C,EH: Path 2 - error during the slew
	Q-->>SC: command failed, status query unsuccessful, or exception
	SC->>SC: SkyGoTo throws, HandleErrorAsync: tracking mask cleared
	SC->>Q: ForceStopAxesAsync = MountStopAxes
	SC->>SC: operation.HandleError: _slewException and _mountError set, _slewState = None, ApplyTracking(false)
	SC->>SC: CleanupOperation: IsSlewing = false
	C->>M: next client call reads the slew exception
	Note over SC: Tracking is left OFF after an error. A failure in the tracking restore inside CompleteAsync also takes this path.

	Note over C,EH: Path 3 - fatal error outside the slew (for example the poll tick)
	EH->>M: MountErrorHandler logs the error then calls MountStop
	M->>M: MountStop: cancel slews and pulse guides, stop timers, AxesStopValidate, stop queue, close serial
	M->>SC: Dispose cancels the active operation
```

### C5. MoveAxis stop confirmation

Code: `ConfirmMoveAxisStopAsync` (Mount.Lifecycle.cs 398-478): 200 ms samples, 5 s window (`MoveAxisStopConfirmSeconds`), 3 stable samples.

```mermaid
sequenceDiagram
	autonumber
	participant C as Alpaca client
	participant M as Mount
	participant Q as Queue
	participant D as Device

	C->>M: MoveAxis(axis, 0)
	M->>M: MoveAxisStopPending = true (Slewing stays true)
	loop every 200 ms, window 5 s
		M->>Q: read position (SkyGetAxisPositionDate)
		Q->>D: position read
		alt Read Ok
			D-->>M: position + seconds
			M->>M: velocity vs expected rate within tolerance? stableSamples++ else reset
			Note over M: 3 stable samples: clear pending, SetRateMoveSlewState, Slewing may clear
		else Transient error (TimeoutException, ErrNoResponseAxisN)
			M->>M: log, skip sample, continue
		else Non-transient, non-finite data, or non-increasing timestamp
			M->>M: _slewException = ex, pending kept, logged at Error
		end
	end
	M->>M: window elapsed: TimeoutException into _slewException, pending kept (never reports success without evidence)
```

## Source gaps and follow-ups (found while drawing)

1. Hand-controller motion, pulse guiding and `GoToHome` are not diagrammed in this draft.
