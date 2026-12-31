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

using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.SkyWatcher;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Shared;
using System.Diagnostics;
using System.Reflection;
using Range = GreenSwamp.Alpaca.Principles.Range;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>
    /// Mount lifecycle management: tracking state, park/home transitions, axis limits, and async operation cancellation.
    /// Handles state transitions during mount operation.
    /// </summary>
    public partial class Mount
    {
        /// <summary>
        /// Per Axis-limit check — replaces static SkyServer.CheckAxisLimits().
        /// Reads _limitStatus.
        /// J7: calls StopAxes/GoToPark to halt the correct physical device.
        /// </summary>
        private void CheckAxisLimits()
        {
            // Hardware limits protect the mount and do not depend on the motion limits switch
            CheckHardwareLimits();

            // Flip zones apply to slews even when the motion limits are off
            CheckFlipZoneRoom();

            if (!Settings.LimitsOn)
            {
                ClearLimitWarningState();
                return;
            }

            var meridianBreach = FlipZoneGeometry.From(Settings).IsInTriggerZone(_actualAxisX);
            var belowHorizon = _altAzm.Y <= Settings.AxisHzTrackingLimit;

            if (!meridianBreach && !belowHorizon)
            {
                ClearLimitWarningState();
                return;
            }

            // Tracking limits apply to tracking, pulse guide and rate offsets, not to slews, MoveAxis or HC moves.
            // Re-arm so the action fires again if tracking resumes beyond the limit.
            if (!Tracking || _slewState != SlewType.SlewNone)
            {
                RearmTrackingLimit();
                return;
            }

            // A target that is below the horizon limit but rising is moving out of the limit
            if (double.IsNaN(_horizonReferenceAltitude) || _altAzm.Y > _horizonReferenceAltitude)
                _horizonReferenceAltitude = _altAzm.Y;
            var horizonBreach = belowHorizon && _altAzm.Y < _horizonReferenceAltitude - HardwareRetreatEpsilonDeg;

            if (!meridianBreach && !horizonBreach) return;

            if (LimitTriggered)
            {
                return;
            }

            // Act only when the limit is seen on two distinct positions, so a single bad sample cannot trigger it
            if (!_limitDebounce.Confirm(_positionHealth.Sequence))
            {
                return;
            }

            LimitTriggered = true;

            if (meridianBreach)
            {
                HandleLimitAction("Meridian Limit", Settings.MeridianTrackingAction, Settings.ParkLimitName);
                return;
            }

            HandleLimitAction("Horizon Limit", Settings.HorizonTrackingAction, Settings.ParkHzLimitName);
        }

        private void RearmTrackingLimit()
        {
            _limitDebounce.Reset();
            LimitTriggered = false;
            _horizonReferenceAltitude = double.NaN;
        }

        private void ClearLimitWarningState()
        {
            RearmTrackingLimit();
            // A latched hardware limit owns the warning until the mount is back inside its limits
            if (_hardwareLimitLatched) return;
            LimitWarningActive = false;
            LimitWarningMessage = string.Empty;
        }

        private void HandleLimitAction(string source, LimitAction limitAction, string parkPositionName)
        {
            var action = "Warning only";
            var warningStaysOn = true;
            var startPark = false;

            if (limitAction != LimitAction.None) _trackingLockedByLimit = true;

            if (limitAction == LimitAction.TrackingOff)
            {
                if (TrackingMode != TrackingMode.Off)
                {
                    TrackingMode = TrackingMode.Off;
                    ApplyTracking(false);
                }
                action = "Stopped tracking";
            }

            if (limitAction == LimitAction.Stop)
            {
                MountStopAxes();
                action = "Stopped all motion";
            }

            if (limitAction == LimitAction.Park && _slewState != SlewType.SlewPark)
            {
                var found = Settings.ParkPositions.Find(x => x.Name == parkPositionName);
                if (found == null)
                {
                    action = $"Park target '{parkPositionName}' not found; stopped axes";
                    MountStopAxes();
                }
                else
                {
                    action = $"Started park '{found.Name}'";
                    _parkSelected = found;
                    startPark = true;
                    warningStaysOn = false;
                }
            }

            var message = $"{source}: {action}";
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Warning,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = message
            });

            LimitWarningMessage = message;
            LimitWarningActive = warningStaysOn;
            LimitWarningSequence++;

            if (startPark) _ = StartLimitParkAsync(source);
        }

        /// <summary>
        /// Stops all mount axes and cancels any active GoTo or pulse guide operations.
        /// </summary>
        internal void MountStopAxes()
        {
            _ctsGoTo?.Cancel();
            PrepareMoveAxisStopChecks();
            _moveAxisActive = false;
            _rateMoveAxes = new Vector(0, 0);
            _rateRaDec = new Vector(0, 0);
            if (!AxesStopValidate())
            {
                switch (Settings.Mount)
                {
                    case MountType.Simulator:
                        SimTasks(MountTaskName.StopAxes);
                        break;
                    case MountType.SkyWatcher:
                        SkyTasks(MountTaskName.StopAxes);
                        break;
                }
            }
            _slewState = SlewType.SlewNone;
            Tracking = false;
            TrackingMode = TrackingMode.Off;
            StartMoveAxisStopChecks();
        }

        /// <summary>
        /// Parks after a motion limit. Tracking and all motion are stopped first, so the mount stays stopped
        /// if the park is refused or fails to start; the reason is then published as the limit warning.
        /// </summary>
        private async Task StartLimitParkAsync(string source)
        {
            var ps = _parkSelected;
            string? error;
            try
            {
                _slewController?.RequestCancellation();
                CancelAllAsync();
                ApplyTracking(false);
                MountStopAxes();

                if (ps == null || double.IsNaN(ps.X) || double.IsNaN(ps.Y))
                {
                    error = "Invalid park position";
                }
                else
                {
                    // The cancelled slew stops the axes as it ends, so it must finish before the park starts
                    if (_slewController != null) await _slewController.CancelCurrentSlewAsync();
                    Settings.ParkAxes = [ps.X, ps.Y];
                    Settings.ParkName = ps.Name;
                    var result = await SlewAsync([ps.X, ps.Y], SlewType.SlewPark, tracking: false);
                    error = result.CanProceed ? null : result.ErrorMessage;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            if (error == null) return;

            var message = $"{source}: Park '{ps?.Name}' failed; stopped axes ({error})";
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Warning,
                Method = nameof(StartLimitParkAsync),
                Thread = Environment.CurrentManagedThreadId,
                Message = message
            });

            LimitWarningMessage = message;
            LimitWarningActive = true;
            LimitWarningSequence++;
        }

        /// <summary>
        /// Sets _trackingMode from this device alignment and hemisphere settings.
        /// </summary>
        private void InstanceSetTrackingMode()
        {
            switch (Settings.AlignmentMode)
            {
                case AlignmentMode.AltAz:
                    TrackingMode = TrackingMode.AltAz;
                    break;
                case AlignmentMode.Polar:
                case AlignmentMode.GermanPolar:
                    TrackingMode = Settings.Latitude < 0 ? TrackingMode.EqS : TrackingMode.EqN;
                    break;
            }
        }

        /// <summary>
        /// Resets SkyPredictor, sets tracking mode, and applies hardware.
        /// Early-exits if already in requested state (mirrors SkyServer.Tracking early-exit).
        /// </summary>
        public void ApplyTracking(bool tracking)
        {
            ApplyTrackingCore(tracking, waitForQueueCompletion: false);
        }

        /// <summary>
        /// After a limit action has stopped the mount, tracking stays off until an explicit tracking request
        /// (client or user). Set by hardware limit stops and by the Stop, TrackingOff and Park actions.
        /// </summary>
        private volatile bool _trackingLockedByLimit;

        internal bool TrackingLockedByLimit => _trackingLockedByLimit;

        /// <summary>Restores tracking at the end of a slew unless a limit stop is in force.</summary>
        internal void ApplyTrackingAfterSlew(bool tracking)
        {
            ApplyTracking(tracking && !_trackingLockedByLimit);
        }

        /// <summary>
        /// Blocking variant of ApplyTracking that waits for queued tracking commands to complete.
        /// </summary>
        public void ApplyTrackingAndWait(bool tracking)
        {
            // Client/user tracking-on is refused while a hardware limit is latched; internal paths use ApplyTracking
            if (tracking && _hardwareLimitLatched)
                throw new global::ASCOM.InvalidOperationException(
                    $"Tracking cannot be enabled while a hardware limit is active ({DescribeLimitStatus()})");
            if (tracking) _trackingLockedByLimit = false;
            ApplyTrackingCore(tracking, waitForQueueCompletion: true);
        }

        private void ApplyTrackingCore(bool tracking, bool waitForQueueCompletion)
        {
            if (tracking == Tracking) return;
            Tracking = tracking;
            if (tracking)
            {
                InstanceSetTrackingMode();
                if (Settings.AlignmentMode == AlignmentMode.AltAz)
                {
                    _altAzTrackingMode = AltAzTrackingType.Predictor;
                    if (!SkyPredictor.RaDecSet)
                        SkyPredictor.Set(RightAscensionXForm, DeclinationXForm, 0, 0); // N5: first-time seed
                    else
                        SkyPredictor.ReferenceTime = DateTime.Now; // N5: preserve existing target — don't reset
                }
            }
            else
            {
                SkyPredictor.Reset(); // N5: reset on tracking OFF only — never on re-enable
                IsPulseGuidingRa = false;
                IsPulseGuidingDec = false;
                TrackingMode = TrackingMode.Off;
            }
            this.SetTracking(waitForQueueCompletion: waitForQueueCompletion);
        }

        /// <summary>
        /// Sets tracking state and mode without resetting SkyPredictor.
        /// </summary>
        internal void ApplyTrackingDirect(bool tracking, TrackingMode mode)
        {
            Tracking = tracking;
            TrackingMode = mode;
            this.SetTracking();
        }

        /// <summary>
        /// Sets AtPark, disables tracking, and resets predictor for this device.
        /// </summary>
        internal void InstanceCompletePark()
        {
            AtPark = true;
            Tracking = false;
            TrackingMode = TrackingMode.Off;
            SkyPredictor.Reset();
            this.SetTracking();
        }

        /// <summary>
        /// Cancel all async operations.
        /// Cancels this device's GoTo, pulse guide, and HC pulse guide tasks.
        /// A short yield gives background Task.Run lambdas time to observe cancellation
        /// before StopAxes is issued. The previous 2 s spin-wait could never exit early
        /// because the CTS fields are only nulled when a new pulse starts, not on completion.
        /// </summary>
        private void CancelAllAsync()
        {
            var anyActive = _ctsGoTo != null || _ctsPulseGuideDec != null
                            || _ctsPulseGuideRa != null || _ctsHcPulseGuide != null;
            if (!anyActive) return;

            _ctsGoTo?.Cancel();
            _ctsPulseGuideDec?.Cancel();
            _ctsPulseGuideRa?.Cancel();
            _ctsHcPulseGuide?.Cancel();

            // Brief yield — gives fire-and-forget Task.Run lambdas time to observe
            // cancellation before the caller issues StopAxes hardware commands.
            Thread.Sleep(50);
        }

        /// <summary>Retains MoveAxis slew state until requested motion and measured stopping are complete.</summary>
        private void SetRateMoveSlewState()
        {
            lock (_moveAxisStopLock)
            {
                _moveAxisActive = _rateMoveAxes.X != 0.0 || _rateMoveAxes.Y != 0.0
                    || _moveAxisStopPending[0] || _moveAxisStopPending[1];
                if (_slewState == SlewType.SlewNone || _slewState == SlewType.SlewMoveAxis)
                {
                    _slewState = _moveAxisActive ? SlewType.SlewMoveAxis : SlewType.SlewNone;
                    if (_rateMoveAxes.X == 0.0 && _rateMoveAxes.Y == 0.0 && Tracking)
                        SkyPredictor.Set(RightAscensionXForm, DeclinationXForm);
                }
            }
        }

        private bool MoveAxisStopPending
        {
            get
            {
                lock (_moveAxisStopLock)
                    return _moveAxisStopPending[0] || _moveAxisStopPending[1];
            }
        }

        private int PrepareMoveAxisRateChange(int axis, double rate)
        {
            lock (_moveAxisStopLock)
            {
                _moveAxisStopPending[axis] = rate == 0.0;
                _moveAxisStopRate[axis] = rate;
                return ++_moveAxisStopVersion[axis];
            }
        }

        private void PrepareMoveAxisStopChecks()
        {
            lock (_moveAxisStopLock)
            {
                if (_rateMoveAxes.X != 0.0 || _moveAxisStopPending[0]) PrepareMoveAxisRateChange(0, 0.0);
                if (_rateMoveAxes.Y != 0.0 || _moveAxisStopPending[1]) PrepareMoveAxisRateChange(1, 0.0);
            }
        }

        private void StartMoveAxisStopChecks()
        {
            lock (_moveAxisStopLock)
            {
                for (var axis = 0; axis < 2; axis++)
                    if (_moveAxisStopPending[axis]) StartMoveAxisStopCheck(axis, _moveAxisStopVersion[axis]);
            }
        }

        private void ResetMoveAxisStopChecks()
        {
            lock (_moveAxisStopLock)
            {
                for (var axis = 0; axis < 2; axis++)
                {
                    _moveAxisStopVersion[axis]++;
                    _moveAxisStopPending[axis] = false;
                }
                _rateMoveAxes = new Vector(0, 0);
                _moveAxisActive = false;
                if (_slewState == SlewType.SlewMoveAxis) _slewState = SlewType.SlewNone;
            }
        }

        private bool IsMoveAxisStopCheckCurrent(int axis, int version)
        {
            lock (_moveAxisStopLock)
                return _moveAxisStopPending[axis] && _moveAxisStopVersion[axis] == version;
        }

        private void StartMoveAxisStopCheck(int axis, int version) =>
            _ = Task.Run(() => ConfirmMoveAxisStopAsync(axis, version));

        /// <summary>
        /// Confirms that the specified axis has stopped moving at the expected velocity.
        /// MoveAxisStopConfirmSeconds is the maximum time to wait for confirmation. If the axis velocity cannot be confirmed 
        /// within this period, a TimeoutException is thrown. Set to 5 seconds.
        /// </summary>
        /// <param name="axis">The zero-based index of the axis to confirm.</param>
        /// <param name="version">The version of the MoveAxis stop operation being confirmed.</param>
        /// <returns>A task that represents the asynchronous confirmation operation.</returns>
        /// <exception cref="InvalidOperationException">The mount stops, position data is invalid, timestamps are not increasing, 
        /// or axis resolution information is invalid.</exception>
        /// <exception cref="TimeoutException">The axis velocity cannot be confirmed within the confirmation period.</exception>
        private async Task ConfirmMoveAxisStopAsync(int axis, int version)
        {
            try
            {
                var timer = Stopwatch.StartNew();
                (double Position, double Seconds)? previous = null;
                double previousRate = 0;
                var stableSamples = 0;
                const int MoveAxisStopConfirmSeconds = 5;
                while (timer.Elapsed.TotalSeconds < MoveAxisStopConfirmSeconds)
                {
                    await Task.Delay(200).ConfigureAwait(false);
                    if (!IsMoveAxisStopCheckCurrent(axis, version)) return;
                    if (!IsMountRunning)
                        throw new InvalidOperationException($"Mount stopped before MoveAxis velocity could be confirmed for axis {axis + 1}.");
                    (double Position, double Seconds) sample;
                    try { sample = ReadMoveAxisPosition(axis); }
                    catch (Exception ex) when (MountErrorClassifier.IsTransient(ex))
                    {
                        // the 5 s window bounds the retries; only a fatal error ends the confirmation early
                        LogMount($"MoveAxis stop position read failed, sample skipped|axis:{axis + 1}|{ex.Message}");
                        continue;
                    }
                    if (timer.Elapsed.TotalSeconds >= MoveAxisStopConfirmSeconds) break;
                    var expectedRate = GetMoveAxisStopRate(axis);
                    if (!double.IsFinite(sample.Position) || !double.IsFinite(expectedRate) || _stepsPerRevolution[axis] <= 0)
                        throw new InvalidOperationException($"Invalid MoveAxis stop position, rate or axis resolution for axis {axis + 1}.");

                    if (previous.HasValue)
                    {
                        var elapsed = sample.Seconds - previous.Value.Seconds;
                        if (elapsed <= 0)
                            throw new InvalidOperationException($"Non-increasing MoveAxis position timestamp for axis {axis + 1}.");
                        // One position step of quantisation plus 1 arcsecond/second of rate tolerance.
                        var tolerance = 360.0 / _stepsPerRevolution[axis] / elapsed + 1.0 / 3600;
                        var velocity = Range.Range180(sample.Position - previous.Value.Position) / elapsed;
                        var guiding = axis == 0 ? IsPulseGuidingRa : IsPulseGuidingDec;
                        stableSamples = !guiding && Math.Abs(expectedRate - previousRate) <= tolerance
                            && Math.Abs(velocity - expectedRate) <= tolerance ? stableSamples + 1 : 0;
                        if (stableSamples >= 3)
                        {
                            lock (_moveAxisStopLock)
                            {
                                if (!IsMoveAxisStopCheckCurrent(axis, version)) return;
                                if ((axis == 0 ? _rateMoveAxes.X : _rateMoveAxes.Y) != 0.0) return;
                                if (_moveAxisStopRate[axis] != expectedRate || (axis == 0 ? IsPulseGuidingRa : IsPulseGuidingDec))
                                {
                                    stableSamples = 0;
                                    previous = sample;
                                    previousRate = expectedRate;
                                    continue;
                                }
                                _moveAxisStopPending[axis] = false;
                                SetRateMoveSlewState();
                            }
                            LogMount($"MoveAxis stopped|axis:{axis + 1}|velocity:{velocity}|expected:{expectedRate}|tolerance:{tolerance}");
                            return;
                        }
                    }
                    previous = sample;
                    previousRate = expectedRate;
                }
                throw new TimeoutException($"MoveAxis stop velocity was not confirmed within {MoveAxisStopConfirmSeconds} seconds for axis {axis + 1}.");
            }
            catch (Exception ex)
            {
                lock (_moveAxisStopLock)
                {
                    if (!IsMoveAxisStopCheckCurrent(axis, version)) return;
                    // Keep stopping pending: missing evidence must not report successful completion.
                    _slewException = ex;
                }
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server, Type = MonitorType.Error,
                    Method = nameof(ConfirmMoveAxisStopAsync), Thread = Environment.CurrentManagedThreadId,
                    Message = $"Axis:{axis + 1}|{ex}"
                });
            }
        }

        private (double Position, double Seconds) ReadMoveAxisPosition(int axis)
        {
            if (Settings.Mount == MountType.SkyWatcher)
            {
                var queue = SkyQueue;
                var command = new SkyGetAxisPositionDate(queue.NewId, queue, axis == 0 ? Axis.Axis1 : Axis.Axis2);
                var result = queue.GetCommandResult(command);
                if (!result.Successful || result.Exception != null
                    || result.Result is not Tuple<double?, DateTime> sample || !sample.Item1.HasValue
                    || !double.IsFinite(sample.Item1.Value) || sample.Item2 == DateTime.MinValue)
                    throw result.Exception ?? new InvalidOperationException($"Could not read a fresh MoveAxis position for axis {axis + 1}.");
                return (ConvertStepsToDegrees(sample.Item1.Value, axis), (double)sample.Item2.Ticks / TimeSpan.TicksPerSecond);
            }

            var positions = GetRawDegrees();
            if (positions == null || positions.Length < 2 || !double.IsFinite(positions[axis]))
                throw new InvalidOperationException($"Could not read a fresh MoveAxis position for axis {axis + 1}.");
            return (positions[axis], (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency);
        }

        private double GetMoveAxisStopRate(int axis)
        {
            lock (_moveAxisStopLock)
                return _moveAxisStopRate[axis];
        }

        private void RecordMoveAxisStopRate(int axis, double rate)
        {
            lock (_moveAxisStopLock)
                _moveAxisStopRate[axis] = rate;
        }

        /// <summary>
        ///Ra/Dec rate action — updates this device's predictor and applies hardware tracking rate.
        /// Mirrors SkyServer.ActionRateRaDec using this device's own fields.
        /// </summary>
        /// <param name="changedAxis">The axis that was changed. When specified, only that axis is updated (eliminating redundant commands).</param>
        private void ActionRateRaDec(TelescopeAxis? changedAxis = null, bool waitForQueueCompletion = false)
        {
            if (Tracking)
            {
                if (Settings.AlignmentMode == AlignmentMode.AltAz)
                {
                    var raDec = SkyPredictor.GetRaDecAtTime(HiResDateTime.UtcNow);
                    SkyPredictor.Set(raDec[0], raDec[1], _rateRaDec.X, _rateRaDec.Y);
                }
                this.SetTracking(changedAxis, waitForQueueCompletion);
            }
            else
            {
                if (Settings.AlignmentMode == AlignmentMode.AltAz)
                {
                    SkyPredictor.Set(RightAscensionXForm, DeclinationXForm, _rateRaDec.X, _rateRaDec.Y);
                }
            }
        }
    }
}
