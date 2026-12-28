/* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

    This program is free software: you can redistribute it and/or modify
    it under the terms of the GNU General Public License as published
    by the Free Software Foundation, either version 3 of the License, or
    (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program.  If not, see <https://www.gnu.org/licenses/>.
 */

// ============================================================================
// SlewController.cs - Thread-safe Asynchronous Slew Operation Controller
// ============================================================================
// This class implements ASCOM ITelescopeV4 asynchronous slew operations with:
// - 3-phase execution (Setup < 1s, Movement, Completion)
// - Thread-safe cancellation via CancellationToken
// - Re-entrancy protection via SemaphoreSlim
// - Clean cancellation by AbortSlew or new slew commands
// - Proper state machine with validation
// 
// NOTE: This class is internal and designed to be used ONLY by SkyServer.
// It accesses internal SkyServer state and methods.
// ============================================================================

using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Shared;
using System.Diagnostics;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>
    /// Manages telescope slew operations with thread-safe cancellation and state management.
    /// Implements ASCOM ITelescopeV4 async operation semantics.
    /// Internal class - accesses internal SkyServer methods via direct calls.
    /// </summary>
    internal sealed class SlewController : IDisposable
    {
        #region Private Fields

        private readonly SemaphoreSlim _operationLock = new(1, 1);
        private readonly object _stateLock = new();
        
        private CancellationTokenSource? _currentOperationCts;
        private Task? _movementTask;
        private SlewOperation? _currentOperation;
        private string _slewClientKeyId = string.Empty;
        
        private bool _isSlewing;
        private volatile bool _trackingMask;
        private SlewType _currentSlewType = SlewType.SlewNone;
        private bool _disposed;

        #endregion

        #region Public Properties

        /// <summary>
        /// Gets whether a slew operation is currently in progress.
        /// Used by ASCOM clients to poll completion status.
        /// </summary>
        public bool IsSlewing
        {
            get
            {
                lock (_stateLock)
                {
                    return _isSlewing;
                }
            }
            private set
            {
                lock (_stateLock)
                {
                    _isSlewing = value;
                }
            }
        }

        /// <summary>
        /// True while a functioning Ra/Dec slew that returns to tracking owns the client-visible Tracking value.
        /// Set before setup stops the mount and cleared when the slew ends, fails or is cancelled.
        /// </summary>
        public bool TrackingVisibleDuringSlew => _trackingMask;

        /// <summary>
        /// Gets the current type of slew operation being executed.
        /// </summary>
        public SlewType CurrentSlewType
        {
            get
            {
                lock (_stateLock)
                {
                    return _currentSlewType;
                }
            }
            private set
            {
                lock (_stateLock)
                {
                    _currentSlewType = value;
                }
            }
        }

        /// <summary>
        /// Gets the current slew owner client reference ID.
        /// </summary>
        public string SlewClientKeyId
        {
            get
            {
                lock (_stateLock)
                {
                    return _slewClientKeyId;
                }
            }
            private set
            {
                lock (_stateLock)
                {
                    _slewClientKeyId = value;
                }
            }
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Executes a slew operation asynchronously.
        /// If a slew is already in progress, it will be cancelled first.
        /// Returns when setup phase completes (less than 1 second), with movement continuing in background.
        /// </summary>
        /// <param name="operation">The slew operation to execute</param>
        /// <param name="clientRefId">Client reference ID for slew ownership admission control.</param>
        /// <param name="externalCancellationToken">Optional external cancellation token</param>
        /// <returns>Result of the setup phase</returns>
        /// <exception cref="ObjectDisposedException">Controller has been disposed</exception>
        public async Task<SlewResult> ExecuteSlewAsync(
            SlewOperation operation,
            string clientRefId,
            CancellationToken externalCancellationToken = default)
        {
            ThrowIfDisposed();

            if (operation == null)
                throw new ArgumentNullException(nameof(operation));

            if (string.IsNullOrWhiteSpace(clientRefId))
            {
                clientRefId = "0:0.0.0.0:0";
            }

            // Enforce < 5 second setup timeout - allows mount time to stop from previous slew or abort
            using var setupTimeoutCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(5000));
            using var combinedCts = CancellationTokenSource.CreateLinkedTokenSource(
                externalCancellationToken,
                setupTimeoutCts.Token
            );

            // Acquire exclusive lock for setup phase
            // Use try-wait to fail fast if another setup is in progress
            var lockAcquired = await _operationLock.WaitAsync(100, combinedCts.Token);
            if (!lockAcquired)
            {
                // Another setup in progress - wait with timeout
                await _operationLock.WaitAsync(combinedCts.Token);
            }

            try
            {
                // The abort tail restores tracking and slew state once the cancelled slew has finished;
                // a new slew starting before then would have that state overwritten.
                if (operation.Mount.AbortSlewInProgress)
                {
                    return SlewResult.Failed("Abort slew in progress");
                }

                if (IsSlewing)
                {
                    var activeClientRefId = SlewClientKeyId;
                    if (!string.Equals(activeClientRefId, clientRefId, StringComparison.Ordinal))
                    {
                        return SlewResult.Failed($"Slew already in progress for another client: {activeClientRefId}");
                    }

                    // Owner-replace allowed: same client can replace an active slew.
                    await CancelCurrentSlewAsync();
                }

                SlewClientKeyId = clientRefId;
                _trackingMask = operation.SlewType == SlewType.SlewRaDec && operation.TrackingAfterSlew;

                // ===== PHASE 1: SETUP (< 1 second) =====
                var setupResult = await SetupPhaseAsync(operation, combinedCts.Token);

                if (!setupResult.CanProceed)
                {
                    _trackingMask = false;
                    SlewClientKeyId = string.Empty;
                    return setupResult;
                }

                // Signal ASCOM that operation has started (IsSlewing = true)
                IsSlewing = true;
                CurrentSlewType = operation.SlewType;
                operation.Mount._slewState = operation.SlewType;

                // Start background movement task (does NOT block ASCOM caller)
                _movementTask = Task.Run(
                    async () => await ExecuteMovementAndCompletionAsync(operation, _currentOperationCts!.Token),
                    _currentOperationCts!.Token
                );

                return setupResult;
            }
            catch (OperationCanceledException) when (setupTimeoutCts.IsCancellationRequested)
            {
                _trackingMask = false;
                SlewClientKeyId = string.Empty;
                operation.Mount.LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Warning,
                    Method = nameof(ExecuteSlewAsync),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = "Setup phase exceeded 5 second timeout"
                });
                return SlewResult.Failed("Setup phase exceeded 5 second timeout");
            }
            catch
            {
                _trackingMask = false;
                SlewClientKeyId = string.Empty;
                throw;
            }
            finally
            {
                _operationLock.Release();
            }
        }

        /// <summary>
        /// Cancels any active slew operation and waits for it to stop cleanly.
        /// Safe to call even if no slew is in progress.
        /// </summary>
        /// <param name="timeoutMs">Maximum time to wait for clean cancellation (milliseconds)</param>
        /// <returns>Task that completes when cancellation is finished</returns>
        public async Task CancelCurrentSlewAsync(int timeoutMs = 5000)
        {
            ThrowIfDisposed();

            CancellationTokenSource? ctsToCancel = null;
            Task? taskToAwait = null;
            SlewOperation? operationTocancel = null;

            lock (_stateLock)
            {
                ctsToCancel = _currentOperationCts;
                taskToAwait = _movementTask;
                operationTocancel = _currentOperation;
            }

            if (ctsToCancel == null || operationTocancel == null)
            {
                // No active operation to cancel
                return;
            }

            operationTocancel.Mount.LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = nameof(CancelCurrentSlewAsync),
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Cancelling {CurrentSlewType}"
            });

            // Request cancellation
            ctsToCancel.Cancel();

            if (taskToAwait != null)
            {
                try
                {
                    // Wait for movement to stop cleanly with timeout
                    using var timeoutCts = new CancellationTokenSource(timeoutMs);
                    await taskToAwait.WaitAsync(timeoutCts.Token);
                }
                catch (OperationCanceledException)
                {
                    // Expected - operation was cancelled successfully
                }
                catch (TimeoutException)
                {
                    // Movement didn't stop in time - force abort via hardware
                    operationTocancel.Mount.LogMount(new MonitorEntry
                    {
                        Datetime = HiResDateTime.UtcNow,
                        Device = MonitorDevice.Server,
                        Category = MonitorCategory.Server,
                        Type = MonitorType.Warning,
                        Method = nameof(CancelCurrentSlewAsync),
                        Thread = Environment.CurrentManagedThreadId,
                        Message = $"Timeout waiting for {CurrentSlewType} to cancel, forcing stop"
                    });
                    await ForceStopAxesAsync(_currentOperation?.Mount);
                }
            }
        }

        /// <summary>
        /// Signals cancellation of the current slew without waiting for axes to stop.
        /// Returns immediately. The background movement task handles deceleration and
        /// sets <see cref="IsSlewing"/> to <c>false</c> when axes have physically stopped.
        /// Safe to call when no operation is in progress (no-op).
        /// Use this for ASCOM-compliant non-blocking abort.
        /// </summary>
        public void RequestCancellation()
        {
            ThrowIfDisposed();

            CancellationTokenSource? ctsToCancel;
            lock (_stateLock)
            {
                ctsToCancel = _currentOperationCts;
            }
            ctsToCancel?.Cancel();
        }

        /// <summary>
        /// Waits for the current slew operation to complete.
        /// Used for synchronous slew operations (e.g., SlewToCoordinates).
        /// </summary>
        /// <param name="cancellationToken">Optional cancellation token</param>
        /// <returns>Task that completes when slewing finishes</returns>
        public async Task WaitForSlewCompletionAsync(CancellationToken cancellationToken = default)
        {
            ThrowIfDisposed();

            while (IsSlewing)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await Task.Delay(50, cancellationToken);
            }
        }

        #endregion

        #region Private Phase Methods

        /// <summary>
        /// PHASE 1: Setup - Validates state and prepares new operation.
        /// Must complete in < 1 second (enforced by caller's timeout).
        /// </summary>
        private async Task<SlewResult> SetupPhaseAsync(
            SlewOperation operation,
            CancellationToken ct)
        {
            var log = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = nameof(SetupPhaseAsync),
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Starting {operation.SlewType} to [{operation.Target[0]:F4}, {operation.Target[1]:F4}]"
            };
            operation.Mount.LogMount(log);

            ct.ThrowIfCancellationRequested();

            // Validate mount is running (use operation's Mount for instance-aware check)
            if (!operation.Mount.IsMountRunning)
            {
                return SlewResult.Failed("Mount not running");
            }

            // Hardware limits: refuse a target beyond the limits (a target inside them is always allowed, so a slew can retreat)
            var hardwareLimitError = operation.Mount.ValidateSlewAgainstHardwareLimits(operation.Target, operation.SlewType);
            if (hardwareLimitError != null)
            {
                return SlewResult.Failed(hardwareLimitError);
            }

            var motionLimitError = operation.Mount.ValidateSlewAgainstMotionLimits(operation.Target, operation.SlewType);
            if (motionLimitError != null)
            {
                return SlewResult.Failed(motionLimitError);
            }

            // Stop any residual motion from previous operation
            if (operation.Mount._slewState != SlewType.SlewNone)
            {
                var stopped = operation.Mount.AxesStopValidate();
                if (!stopped)
                {
                    await ForceStopAxesAsync(operation.Mount);
                    return SlewResult.Failed("Could not stop previous motion");
                }
            }

            // Create new cancellation token for this operation
            _currentOperationCts = new CancellationTokenSource();
            _currentOperation = operation;

            // Prepare operation-specific state (captures initial state, sets up predictor)
            operation.Prepare();

            return SlewResult.Success();
        }

        /// <summary>
        /// Executes PHASE 2 (Movement) and PHASE 3 (Completion) in background.
        /// Runs on ThreadPool thread after setup completes.
        /// </summary>
        private async Task ExecuteMovementAndCompletionAsync(
            SlewOperation operation,
            CancellationToken ct)
        {
            try
            {
                // ===== PHASE 2: MOVEMENT =====
                var moveResult = await MovementPhaseAsync(operation, ct);

                ct.ThrowIfCancellationRequested();

                // ===== PHASE 3: COMPLETION =====
                await operation.CompleteAsync(ct);

                // Tracking is already restored by CompleteAsync; the client's settle time only holds Slewing true.
                // Cancellation during the settle throws and takes the normal abort path.
                var settleSeconds = operation.Mount.SlewSettleTime;
                if (settleSeconds > 0)
                    await Task.Delay(TimeSpan.FromSeconds(settleSeconds), ct);
            }
            catch (OperationCanceledException)
            {
                await HandleCancellationAsync(operation);
            }
            catch (Exception ex)
            {
                await HandleErrorAsync(operation, ex);
            }
            finally
            {
                CleanupOperation(operation);
            }
        }

        /// <summary>
        /// PHASE 2: Movement - Delegates to mount-specific GoTo implementation (SimGoTo/SkyGoTo).
        /// Monitors movement until completion or cancellation.
        /// </summary>
        private async Task<MoveResult> MovementPhaseAsync(
            SlewOperation operation,
            CancellationToken ct)
        {
            var log = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = nameof(MovementPhaseAsync),
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Executing {operation.SlewType} movement"
            };
            operation.Mount.LogMount(log);

            // Delegate to mount-specific implementation (SimGoTo/SkyGoTo)
            // These methods handle the actual motor control and movement monitoring
            // Note: GoTo methods are called via the operation's Execute method which has access
            int returnCode = await operation.ExecuteMovementAsync(ct);

            return new MoveResult(returnCode == 0, returnCode);
        }

        #endregion

        #region Error and Cleanup Handlers

        /// <summary>
        /// Handles cancellation of slew operation.
        /// Stops axes and resets state.
        /// </summary>
        private async Task HandleCancellationAsync(SlewOperation operation)
        {
            _trackingMask = false;
            operation.Mount.LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Warning,
                Method = nameof(HandleCancellationAsync),
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{operation.SlewType} cancelled"
            });
            // Stop axes immediately
            await ForceStopAxesAsync(operation.Mount);
            // Reset state via operation
            operation.HandleCancellation();
        }

        /// <summary>
        /// Handles errors during slew operation.
        /// Stops axes and logs error.
        /// </summary>
        private async Task HandleErrorAsync(SlewOperation operation, Exception ex)
        {
            _trackingMask = false;
            operation.Mount.LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Error,
                Method = nameof(HandleErrorAsync),
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{operation.SlewType} error: {ex.Message}"
            });

            await ForceStopAxesAsync(operation.Mount);

            // Set error state via operation
            operation.HandleError(ex);
        }

        /// <summary>
        /// Cleans up operation state after completion/cancellation/error.
        /// Resets controller state for next operation.
        /// </summary>
        private void CleanupOperation(SlewOperation operation)
        {
            lock (_stateLock)
            {
                _trackingMask = false;
                IsSlewing = false;
                CurrentSlewType = SlewType.SlewNone;
                SlewClientKeyId = string.Empty;

                _currentOperationCts?.Dispose();
                _currentOperationCts = null;
                _currentOperation = null;
                _movementTask = null;
            }

            operation.Dispose();
        }

        #endregion

        #region Helper Methods

        /// <summary>
        /// Forces immediate stop of mount axes via hardware command.
        /// Used when cancellation timeout expires or errors occur.
        /// </summary>
        private async Task ForceStopAxesAsync(Mount? mount = null)
        {
            try
            {
                // Call public SkyServer stop method
                await Task.Run(() => { mount?.MountStopAxes(); });
            }
            catch (Exception ex)
            {
                mount?.LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Error,
                    Method = nameof(ForceStopAxesAsync),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"Error forcing axes stop: {ex.Message}"
                });
            }
        }

        /// <summary>
        /// Throws ObjectDisposedException if controller has been disposed.
        /// </summary>
        private void ThrowIfDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(SlewController));
            }
        }

        #endregion

        #region IDisposable Implementation

        /// <summary>
        /// Disposes the controller and cancels any active operations.
        /// </summary>
        public void Dispose()
        {
            if (_disposed) return;

            try
            {
                // Cancel any active operation
                _currentOperationCts?.Cancel();
                _currentOperationCts?.Dispose();

                // Wait briefly for movement task to complete
                if (_movementTask != null && !_movementTask.IsCompleted)
                {
                    _movementTask.Wait(TimeSpan.FromSeconds(2));
                }

                _operationLock.Dispose();

                _currentOperation?.Dispose();
            }
            catch (Exception ex)
            {
                _currentOperation?.Mount.LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Warning,
                    Method = nameof(Dispose),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"Error during disposal: {ex.Message}"
                });
            }
            finally
            {
                _disposed = true;
            }
        }

        #endregion
    }

    #region Supporting Types

    /// <summary>
    /// Immutable data container for a single slew operation.
    /// Encapsulates all parameters needed for setup/movement/completion phases.
    /// Provides direct access to SkyServer internals for slew execution.
    /// </summary>
    internal sealed class SlewOperation : IDisposable
    {
        #region Public Properties

        public double[] Target { get; }
        public SlewType SlewType { get; }
        public bool TrackingAfterSlew { get; }

        // Captured state at operation creation
        public double InitialRa { get; private set; }
        public double InitialDec { get; private set; }
        public bool WasTracking { get; private set; }

        // Offset rates captured at slew creation time.
        public double RateRa { get; }
        public double RateDec { get; }

        internal Mount Mount;

        #endregion

        #region Constructor

        public SlewOperation(
            Mount mount,
            double[] target,
            SlewType slewType,
            bool trackingAfterSlew,
            double rateRa = 0.0,
            double rateDec = 0.0)
        {
            Target = target ?? throw new ArgumentNullException(nameof(target));
            if (target.Length != 2)
                throw new ArgumentException("Target must have exactly 2 elements (RA/Az, Dec/Alt)", nameof(target));

            SlewType = slewType;
            TrackingAfterSlew = trackingAfterSlew;
            RateRa = rateRa;
            RateDec = rateDec;
            Mount = mount ?? throw new ArgumentNullException(nameof(mount));
        }

        #endregion

        #region Public Methods

        /// <summary>
        /// Captures current mount state and prepares operation-specific settings.
        /// Called during setup phase.
        /// </summary>
        public void Prepare()
        {
            // Capture initial state for potential rollback
            InitialRa = Mount.RightAscensionXForm;
            InitialDec = Mount.DeclinationXForm;
            WasTracking = Mount.Tracking;

            // Disable tracking during slew (will be restored in completion phase)
            Mount.ApplyTracking(false);

            // Prepare predictor for Ra/Dec slews.
            // Use Target[] and rates captured at construction
            if (SlewType == SlewType.SlewRaDec)
            {
                // Stop the timer via ACK before writing SkyPredictor directly.
                SendSlewBoundaryAck();
                Mount.SkyPredictor.Set(Target[0], Target[1], RateRa, RateDec);
            }
        }

        /// <summary>
        /// Executes the movement phase by delegating to mount-specific GoTo implementation.
        /// Has access to internal SkyServer methods.
        /// </summary>
        public async Task<int> ExecuteMovementAsync(CancellationToken ct)
        {
            // Direct access to SkyServer settings (no reflection needed)
            var settings = Mount.Settings ?? throw new InvalidOperationException("Mount settings not initialized");
            int returnCode = settings.Mount switch
            {
                MountType.Simulator => await Task.Run(
                    () => Mount.SimGoTo(Target, TrackingAfterSlew, SlewType, ct),
                    ct),
                MountType.SkyWatcher => await Task.Run(
                    () => Mount.SkyGoTo(Target, TrackingAfterSlew, SlewType, ct),
                    ct),
                _ => throw new InvalidOperationException($"Unknown mount type: {settings.Mount}")
            };

            return returnCode;
        }

        /// <summary>
        /// Handles slew-type-specific completion logic.
        /// </summary>
        public async Task CompleteAsync(CancellationToken ct)
        {
            switch (SlewType)
            {
                case SlewType.SlewRaDec:
                    await CompleteRaDecSlewAsync(ct);
                    break;

                case SlewType.SlewAltAz:
                    // Direct Alt/Az slew - no special completion needed
                    break;

                case SlewType.SlewPark:
                    Mount.InstanceCompletePark();
                    break;

                case SlewType.SlewHome:
                    Mount.SkyPredictor.Reset();
                    break;

                case SlewType.SlewHandpad:
                    Mount.SkyPredictor.Set(
                        Mount.RightAscensionXForm,
                        Mount.DeclinationXForm
                    );
                    break;

                case SlewType.SlewMoveAxis:
                case SlewType.SlewSettle:
                    // No special completion needed
                    break;
            }

            // Mark slew as complete and restore tracking
            MarkComplete(true);
        }

        /// <summary>
        /// Marks the slew operation as complete.
        /// </summary>
        public void MarkComplete(bool success)
        {
            // Direct access to SlewState property (no reflection needed)
            Mount._slewState = SlewType.SlewNone;

            if (success && SlewType != SlewType.SlewPark)  // ← Add Park check
            {
                Mount.ApplyTrackingAfterSlew(TrackingAfterSlew);
            }
            else
            {
                Mount.ApplyTracking(false);
            }
        }

        /// <summary>
        /// Handles cancellation by resetting rates and state.
        /// </summary>
        public void HandleCancellation()
        {
            // Reset rates and axis movement
            Mount._rateMoveAxes.Y = 0.0;
            Mount._rateMoveAxes.X = 0.0;
            Mount._moveAxisActive = false;

            // Mark slew as complete
            Mount._slewState = SlewType.SlewNone;

            // An abort restores the pre-abort tracking state itself once this task has finished
            if (Mount.AbortSlewInProgress) return;

            Mount.ApplyTrackingAfterSlew(TrackingAfterSlew);
        }

        /// <summary>
        /// Handles cancellation by resetting rates and state.
        /// </summary>
        public void HandleError(Exception ex)
        {
            // Wrap in SkyServerException, preserving the original as InnerException
            // so the cause (TimeoutException, InvalidOperationException, etc.) is not lost.
            var slewEx = new SkyServerException(
                ErrorCode.ErrExecutingCommand,
                $"Slew failed|{SlewType}|{ex.Message}",
                ex);

            // Write to dedicated slew field — survives until explicitly cleared,
            // independent of connection/tracking errors that write _mountError.
            Mount._slewException = slewEx;

            // Keep _mountError updated for backward compat with GetLastError() callers.
            Mount._mountError = slewEx;

            Mount._slewState = SlewType.SlewNone;
            Mount.ApplyTracking(false);
        }

        #endregion

        #region Private Helper Methods

        /// <summary>
        /// Completion logic for Ra/Dec slews.
        /// For Alt/Az mounts, enables tracking and waits for settling.
        /// </summary>
        private async Task CompleteRaDecSlewAsync(CancellationToken ct)
        {
            // Direct access to SkyServer settings (no reflection needed)
            var settings = Mount.Settings;

            if (settings == null || settings.AlignmentMode != AlignmentMode.AltAz)
            {
                // Equatorial mount - no special completion needed
                return;
            }

            // A limit stop keeps tracking off, so there is nothing to settle
            if (Mount.TrackingLockedByLimit) return;

            // Alt/Az mount - need tracking settle period
            // Update target if offset rates were used
            if (Mount.SkyPredictor.RatesSet)
            {
                var targetRaDec = Mount.SkyPredictor.GetRaDecAtTime(HiResDateTime.UtcNow);
                Mount.TargetRa = targetRaDec[0];
                Mount.TargetDec = targetRaDec[1];
            }

            // Enable Alt/Az tracking to complete the slew
            // NOTE: Replicate GoToAsync pattern - don't use Tracking property setter
            // because it resets SkyPredictor (line 301 in TelescopeAPI.cs)
            // Option A (D6): wait for consumer to stop the timer before writing SkyPredictor.
            SendSlewBoundaryAck();
            Mount.SkyPredictor.Set(Mount.TargetRa, Mount.TargetDec);

            // Manually set tracking without going through Tracking property
            Mount.ApplyTrackingDirect(true, TrackingMode.AltAz);

            // Wait for tracking to settle
            var minSteps = Math.Min(
                Mount._stepsPerRevolution[0],
                Mount._stepsPerRevolution[1]
            );
            var highResMount = Conversions.StepPerArcSec(minSteps) > 5;

            var settleTimeMs = highResMount
                ? 2 * settings.AltAzTrackingUpdateInterval
                : 4 * settings.AltAzTrackingUpdateInterval;

            var settleStart = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(settleStart).TotalMilliseconds < settleTimeMs)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(100, ct);
            }
        }

        /// <summary>
        /// Option A (D6): Post a <see cref="SlewBoundaryCommand"/> to the tracking processor
        /// and block until the consumer acknowledges. The consumer stops the AltAz timer on
        /// receipt, making it safe for the caller to write <c>SkyPredictor</c> directly.
        /// No-op when the processor is not running (non-AltAz or mount not connected).
        /// </summary>
        private void SendSlewBoundaryAck()
        {
            var processor = Mount._trackingProcessor;
            if (processor == null) return;

            var ack = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            processor.Post(new SlewBoundaryCommand(ack));
            // Block until the consumer processes the command (D6/Q1: synchronous contract).
            ack.Task.Wait(500); // 500 ms matches the position-update timeout (D7/Q2)
        }

        #endregion

        #region IDisposable

        public void Dispose()
        {
            // No unmanaged resources to clean up
            // This is here for future extensibility
        }

        #endregion
    }

    /// <summary>
    /// Result of the slew setup phase.
    /// Indicates whether the slew can proceed to movement phase.
    /// </summary>
    public readonly struct SlewResult(bool canProceed, string? errorMessage = null)
    {
        public bool CanProceed { get; } = canProceed;
        public string? ErrorMessage { get; } = errorMessage;

        public static SlewResult Success() => new(true);
        public static SlewResult Failed(string reason) => new(false, reason);
    }

    /// <summary>
    /// Result of the slew movement phase.
    /// Indicates success/failure and return code from mount-specific GoTo.
    /// </summary>
    public readonly struct MoveResult(bool success, int code)
    {
        public bool Success { get; } = success;
        public int Code { get; } = code;
    }

    #endregion
}
