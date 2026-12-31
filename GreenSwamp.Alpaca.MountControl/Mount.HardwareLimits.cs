using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;
using System.Reflection;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>
    /// Hardware (absolute protection) limits. Independent of the motion limits switch (LimitsOn):
    /// whenever <see cref="SkySettings.HardwareLimitsEnabled"/> is set, every source of motion
    /// (slews, MoveAxis, hand controller, pulse guide, tracking) is stopped at the limit.
    /// Motion that retreats from a limit is allowed.
    /// </summary>
    public partial class Mount
    {
        private const double HardwareLimitToleranceDeg = 1.0 / 3600;

        // Position changes smaller than this are measurement noise, not motion (about 2 arc seconds)
        private const double HardwareRetreatEpsilonDeg = 2.0 / 3600;

        private bool _hardwareLimitLatched;
        private double _hardwarePenetrationPrev = double.NaN;
        private double _horizonReferenceAltitude = double.NaN;

        // CheckAxisLimits runs on both the position loop and the tracking rate threads
        private readonly object _flipZoneRoomLock = new();
        private FlipZoneGeometry? _flipZoneRoomChecked;

        /// <summary>
        /// Warns, once for each change of the settings, when the flip zone or tracking limit does not fit inside
        /// the hardware limits. The settings are used as entered.
        /// </summary>
        /// <returns>The warning logged, otherwise null.</returns>
        internal string? CheckFlipZoneRoom()
        {
            var zone = FlipZoneGeometry.From(Settings);
            lock (_flipZoneRoomLock)
            {
                if (zone == _flipZoneRoomChecked) return null;
                _flipZoneRoomChecked = zone;
            }

            if (zone.ZoneFitsHardwareLimits && zone.TrackingLimitFitsHardwareLimits) return null;

            var failure = zone.ZoneFitsHardwareLimits
                ? "Tracking limit does not fit: flip angle + tracking limit + margin exceeds the room"
                : "Flip zone does not fit: flip angle exceeds the room";
            var message = $"{failure}|Room:{zone.HardwareRoom}|FlipAngle:{zone.FlipAngle}|TrackingLimit:{zone.TrackingLimit}|Margin:{zone.Margin}";
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Mount,
                Type = MonitorType.Warning,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = message
            });
            return message;
        }

        /// <summary>True from the moment a hardware limit stops the mount until the mount is back inside its limits.</summary>
        public bool HardwareLimitActive => _hardwareLimitLatched;

        /// <summary>Which hardware limits the axes are currently at or beyond.</summary>
        public LimitStatusType LimitStatus => _limitStatus;

        /// <summary>
        /// Hardware limits in raw mount degrees. Axis 1 is symmetric about <see cref="SkySettings.AxisIndexX"/>;
        /// axis 2 has independent lower and upper limits (mirrored for a Polar mount with the OTA on the left).
        /// </summary>
        internal (double LimitX, double LowerY, double UpperY) GetHardwareLimits()
        {
            var lower = Settings.AxisLowerLimitY;
            // Polar mode adds the site latitude to the configured upper limit
            var upper = Settings.AxisUpperLimitY + (Settings.AlignmentMode == AlignmentMode.Polar ? Math.Abs(Settings.Latitude) : 0);
            if (Settings.AlignmentMode == AlignmentMode.Polar && Settings.PolarMode == PolarMode.Left)
            {
                lower = 180 - upper;
                upper = 180 - Settings.AxisLowerLimitY;
            }
            return (Settings.AxisLimitX, lower, upper);
        }

        /// <summary>Distance in degrees by which a raw position is beyond the hardware limits; 0 when inside.</summary>
        internal double GetHardwarePenetration(double rawX, double rawY)
        {
            var (limitX, lowerY, upperY) = GetHardwareLimits();
            var overX = Math.Max(0, Math.Abs(rawX - Settings.AxisIndexX) - limitX);
            var overY = Math.Max(0, Math.Max(lowerY - rawY, rawY - upperY));
            return overX + overY;
        }

        /// <summary>Updates the four limit flags from a new raw position. All false when hardware limits are disabled.</summary>
        internal void UpdateHardwareLimitStatus(double rawX, double rawY)
        {
            if (!Settings.HardwareLimitsEnabled)
            {
                _limitStatus = default;
                return;
            }

            var (limitX, lowerY, upperY) = GetHardwareLimits();
            var offsetX = rawX - Settings.AxisIndexX;
            _limitStatus.AtLowerLimitAxisX = offsetX <= -limitX - HardwareLimitToleranceDeg;
            _limitStatus.AtUpperLimitAxisX = offsetX >= limitX + HardwareLimitToleranceDeg;
            _limitStatus.AtLowerLimitAxisY = rawY <= lowerY - HardwareLimitToleranceDeg;
            _limitStatus.AtUpperLimitAxisY = rawY >= upperY + HardwareLimitToleranceDeg;
        }

        /// <summary>
        /// True when hardware limits are enabled, the axis is at a limit and the signed rate (positive = increasing
        /// raw axis degrees) would drive it further beyond that limit. A zero rate and a retreat are never outward.
        /// </summary>
        /// <param name="axis">0 = axis 1, 1 = axis 2</param>
        internal bool IsOutwardAtHardwareLimit(int axis, double rate)
        {
            if (!Settings.HardwareLimitsEnabled || rate == 0.0 || double.IsNaN(rate)) return false;

            var status = _limitStatus;
            return axis == 0
                ? (rate > 0 && status.AtUpperLimitAxisX) || (rate < 0 && status.AtLowerLimitAxisX)
                : (rate > 0 && status.AtUpperLimitAxisY) || (rate < 0 && status.AtLowerLimitAxisY);
        }

        /// <summary>Refuses a client request that would move an axis further beyond a hardware limit.</summary>
        /// <exception cref="global::ASCOM.InvalidOperationException">The axis is at a hardware limit and the rate is outward.</exception>
        internal void ThrowIfOutwardAtHardwareLimit(int axis, double rate, string operation)
        {
            if (!IsOutwardAtHardwareLimit(axis, rate)) return;
            throw new global::ASCOM.InvalidOperationException(
                $"{operation} refused: axis {axis + 1} is at a hardware limit and the requested motion is outward ({DescribeLimitStatus()})");
        }

        /// <summary>Checks whether target axes (raw mount degrees) are within the hardware limits.</summary>
        internal bool IsTargetWithinHardwareLimits(double[] target)
        {
            var (limitX, lowerY, upperY) = GetHardwareLimits();
            return Math.Abs(target[0] - Settings.AxisIndexX) <= limitX + HardwareLimitToleranceDeg
                   && target[1] >= lowerY - HardwareLimitToleranceDeg
                   && target[1] <= upperY + HardwareLimitToleranceDeg;
        }

        /// <summary>
        /// Slew set-up check. A target inside the limits is always accepted, so a slew can retreat from a limit.
        /// </summary>
        /// <returns>An error message when the target is beyond the hardware limits, otherwise null.</returns>
        internal string? ValidateSlewAgainstHardwareLimits(double[] target, SlewType slewType)
        {
            if (!Settings.HardwareLimitsEnabled) return null;
            if (slewType is SlewType.SlewNone or SlewType.SlewSettle) return null;

            double[] axes;
            var savedFlip = _flipOnNextGoto;
            try
            {
                axes = MapSlewTargetToAxes(target, slewType);
            }
            finally
            {
                _flipOnNextGoto = savedFlip;
            }

            if (axes == null || axes.Length < 2 || IsTargetWithinHardwareLimits(axes)) return null;
            return "Target is beyond the hardware limits";
        }

        /// <summary>Checks the final altitude of a slew target against the configured horizon limit.</summary>
        internal bool IsTargetWithinHorizonLimit(double[] target, SlewType slewType)
        {
            if (!Settings.LimitsOn || slewType is SlewType.SlewNone or SlewType.SlewSettle)
                return true;

            double altitude;
            switch (slewType)
            {
                case SlewType.SlewAltAz:
                    altitude = target.Length >= 2 ? target[1] : double.NaN;
                    break;
                case SlewType.SlewRaDec:
                    if (target.Length < 2) return true;
                    altitude = Coordinate.RaDec2AltAz(target[0], target[1], GetLocalSiderealTime(), Settings.Latitude)[0];
                    break;
                case SlewType.SlewPark:
                case SlewType.SlewHome:
                case SlewType.SlewMoveAxis:
                    if (target.Length < 2) return true;
                    var rawAxes = MapSlewTargetToAxes(target, slewType);
                    var appAxes = Axes.AxesMountToApp(rawAxes, Settings);
                    // App axes are angles (not RA hours / true Dec) in the equatorial modes
                    altitude = Axes.AxesXyToAzAlt(appAxes, Settings)[1];
                    break;
                default:
                    return true;
            }

            return double.IsFinite(altitude) && altitude >= Settings.HorizonLimit;
        }

        /// <summary>Checks the final axis position of a slew target against the meridian slewing limit.</summary>
        internal bool IsTargetWithinMeridianLimit(double[] target, SlewType slewType)
        {
            if (!Settings.LimitsOn
                || slewType is SlewType.SlewNone or SlewType.SlewSettle || target.Length < 2)
                return true;

            double[] axes;
            var savedFlip = _flipOnNextGoto;
            try
            {
                axes = MapSlewTargetToAxes(target, slewType);
            }
            finally
            {
                _flipOnNextGoto = savedFlip;
            }

            return !FlipZoneGeometry.From(Settings).IsBeyondFlipZone(axes[0]);
        }

        /// <summary>Central reachability check for a slew target.</summary>
        internal string? ValidateSlewAgainstMotionLimits(double[] target, SlewType slewType)
        {
            if (!IsTargetWithinHorizonLimit(target, slewType))
                return "Target is below the horizon limit";

            if (!IsTargetWithinMeridianLimit(target, slewType))
                return "Target is beyond the meridian limit";

            return null;
        }

        /// <summary>
        /// Runs on every update tick. Stops all motion on reaching a hardware limit and on any further
        /// outward motion while at the limit. Motion back towards the limits is left alone.
        /// </summary>
        internal void CheckHardwareLimits()
        {
            // During autohome the axis reference positions are not yet correct
            if (!Settings.HardwareLimitsEnabled || IsAutoHomeRunning)
            {
                lock (_predictionLock) { CancelPredictionTimer(); }
                ReleaseHardwareLimit();
                return;
            }

            if (!_limitStatus.AtLimit)
            {
                CheckPredictedHardwareLimit();
                return;
            }

            // The position now shows the limit, so the normal latch takes over from a predicted stop
            lock (_predictionLock) { CancelPredictionTimer(); }
            _predictedStop = null;

            var penetration = GetHardwarePenetration(_actualAxisX, _actualAxisY);

            if (!_hardwareLimitLatched)
            {
                StopForHardwareLimit();
            }
            else if (penetration > _hardwarePenetrationPrev + HardwareRetreatEpsilonDeg)
            {
                // Moving further out: stop again (retreat motion has decreasing penetration)
                StopForHardwareLimit();
            }

            _hardwarePenetrationPrev = penetration;
        }

        private void ReleaseHardwareLimit()
        {
            _hardwarePenetrationPrev = double.NaN;
            _predictedStop = null;
            if (!_hardwareLimitLatched) return;
            _hardwareLimitLatched = false;
            LimitWarningActive = false;
            LimitWarningMessage = string.Empty;
            LimitWarningSequence++;
        }

        private void StopForHardwareLimit(string? description = null)
        {
            var firstStop = !_hardwareLimitLatched;
            _hardwareLimitLatched = true;
            _trackingLockedByLimit = true;

            _slewController?.RequestCancellation();
            CancelAllAsync();
            MountStopAxes();

            var message = $"Hardware limit: all motion stopped ({description ?? DescribeLimitStatus()})";
            if (firstStop)
            {
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Warning,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"{message}|{_actualAxisX}|{_actualAxisY}"
                });
            }

            LimitWarningMessage = message;
            LimitWarningActive = true;
            LimitWarningSequence++;
        }

        private string DescribeLimitStatus()
        {
            var s = _limitStatus;
            var parts = new List<string>(4);
            if (s.AtLowerLimitAxisX) parts.Add("axis 1 lower");
            if (s.AtUpperLimitAxisX) parts.Add("axis 1 upper");
            if (s.AtLowerLimitAxisY) parts.Add("axis 2 lower");
            if (s.AtUpperLimitAxisY) parts.Add("axis 2 upper");
            return string.Join(", ", parts);
        }
    }
}
