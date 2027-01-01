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

        private bool MoveAxisRateActive => _rateMoveAxes.X != 0.0 || _rateMoveAxes.Y != 0.0;

        /// <summary>
        /// Sets/resets the slewing state for MoveAxis. Mirrors SkyServer.SetRateMoveSlewState.
        /// </summary>
        /// <param name="stopConfirmed">True once the axes have stopped. Until then, with no rate active,
        /// the state is left as is so Slewing stays true while the axes decelerate.</param>
        private void SetRateMoveSlewState(bool stopConfirmed = false)
        {
            var active = MoveAxisRateActive;
            if (!active && !stopConfirmed && IsMountRunning && _moveAxisActive) return;
            _moveAxisActive = active;
            // Never overwrite another slew type, e.g. a GoTo started while waiting for the stop
            if (_slewState is SlewType.SlewNone or SlewType.SlewMoveAxis)
                _slewState = active ? SlewType.SlewMoveAxis : SlewType.SlewNone;
        }

        /// <summary>
        /// After a MoveAxis rate has been set to 0, waits for the rate command to run and, on a SkyWatcher mount,
        /// for the axis to report full stop. Gives up after 5 s. The simulator stops as soon as the command has run.
        /// </summary>
        private void WaitRateAxisStopped(Action waitForCommand, Axis axis)
        {
            if (!IsMountRunning) return;
            waitForCommand();
            if (Settings.Mount != MountType.SkyWatcher) return;

            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.ElapsedMilliseconds < 5000 && IsMountRunning)
            {
                var status = new SkyIsAxisFullStop(SkyQueue!.NewId, SkyQueue, axis);
                if (Convert.ToBoolean(SkyQueue.GetCommandResult(status).Result)) return;
                Thread.Sleep(25);
            }
        }

        /// <summary>
        /// Restores tracking on the changed axis and, once no MoveAxis rate is active, refreshes the position
        /// and clears the MoveAxis slewing state.
        /// </summary>
        private void CompleteRateMove(TelescopeAxis axis)
        {
            if (!MoveAxisRateActive && IsMountRunning)
            {
                WaitUpdateMountPosition(1000);
                // Retarget before tracking resumes so AltAz tracking does not drive back to the old position
                if (Tracking) SkyPredictor.Set(RightAscensionXForm, DeclinationXForm);
            }
            if (Tracking) SetTracking(axis);
            // Another MoveAxis may have started while waiting
            if (!MoveAxisRateActive) SetRateMoveSlewState(true);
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
