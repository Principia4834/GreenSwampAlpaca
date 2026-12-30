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
 
// Position, coordinate and limit methods.
using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;
using System.Reflection;
using Range = GreenSwamp.Alpaca.Principles.Range;

namespace GreenSwamp.Alpaca.MountControl
{
 public partial class Mount
 {
 #region Position, Coordinates and Limits

        /// <summary>Get alternate position based on alignment mode.</summary>
        public double[] GetAlternatePosition(double[] position)
        {
            return Settings.AlignmentMode switch
            {
                AlignmentMode.AltAz => GetAlternatePositionAltAz(position),
                AlignmentMode.Polar => GetAlternatePositionPolar(position),
                AlignmentMode.GermanPolar => GetAlternatePositionGEM(position),
                _ => throw new ArgumentOutOfRangeException(nameof(Settings.AlignmentMode), Settings.AlignmentMode, "Unsupported alignment mode for alternate position calculation."),
            };
        }

        /// <summary>Calculates which pair of axis positions is closer to a given position.</summary>
        private static string ChooseClosestPosition(double position, IReadOnlyList<double> a, IReadOnlyList<double> b)
        {
            var val1 = Math.Abs(a[0] - position);
            var val2 = Math.Abs(b[0] - position);
            if (!(Math.Abs(val1 - val2) > 0)) { return "a"; }
            return val1 < val2 ? "a" : "b";
        }

        /// <summary>Calculates which pair of axis positions is closer to a given position (polar).</summary>
        private static string ChooseClosestPositionPolar(IReadOnlyList<double> position, IReadOnlyList<double> a, IReadOnlyList<double> b)
        {
            var val1 = Math.Max(Math.Abs(a[0] - position[0]), Math.Abs(a[1] - position[1]));
            var val2 = Math.Max(Math.Abs(b[0] - position[0]), Math.Abs(b[1] - position[1]));
            if (!(Math.Abs(val1 - val2) > 0)) { return "a"; }
            return val1 < val2 ? "a" : "b";
        }

        /// <summary>GEM: in a flip zone take the shortest slew, outside it the index side.</summary>
        private double[] GetAlternatePositionGEM(double[] position)
        {
            var alt = Axes.GetAltAxisPosition(position, Settings);
            var zone = FlipZoneGeometry.From(Settings);
            TryGetRawAxisSnapshot(out var currentX, out var currentY);
            var altIsCurrentSide = Axes.CalculateSideOfPier(alt, Settings)
                                   == Axes.CalculateSideOfPier([currentX, currentY], Settings);
            var chosen = zone.SelectSlewPosition(position, alt, [currentX, currentY], altIsCurrentSide);

            if (zone.IsInFlipZone(position[0]) && zone.IsInFlipZone(alt[0]))
            {
                if (_flipOnNextGoto)
                {
                    chosen = chosen == alt ? position : alt;
                    LogMount(new MonitorEntry
                    {
                        Datetime = HiResDateTime.UtcNow,
                        Device = MonitorDevice.Server,
                        Category = MonitorCategory.Server,
                        Type = MonitorType.Information,
                        Method = MethodBase.GetCurrentMethod()?.Name,
                        Thread = Environment.CurrentManagedThreadId,
                        Message = $"flip|{(chosen == alt ? "b" : "a")}|{currentX}|{position[0]}|{position[1]}|{alt[0]}|{alt[1]}"
                    });
                }
                else if (Settings.HardwareLimitsEnabled
                         && IsTargetWithinHardwareLimits(position) != IsTargetWithinHardwareLimits(alt))
                {
                    // Only one side can be reached
                    chosen = IsTargetWithinHardwareLimits(alt) ? alt : position;
                }
            }

            return chosen == alt ? alt : null;
        }

        /// <summary>AltAz: within hardware limits get alternate position.</summary>
        private double[] GetAlternatePositionAltAz(double[] position)
        {
            if (!IsWithinFlipLimits(position)) { return null; }
            var alt = Axes.GetAltAxisPosition(position, Settings);
            double currentX = _actualAxisX;
            double currentY = _actualAxisY;
            TryGetRawAxisSnapshot(out currentX, out currentY);
            var cl = ChooseClosestPosition(currentX, position, alt);
            if (_flipOnNextGoto)
            {
                cl = cl == "a" ? "b" : "a";
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Information,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"flip|{cl}|{currentX}|{position[0]}|{position[1]}|{alt[0]}|{alt[1]}"
                });
            }
            if (cl != "b") { return null; }
            return alt;
        }

        /// <summary>Polar: within hardware limits and flip angle get alternate position.</summary>
        private double[] GetAlternatePositionPolar(double[] position)
        {
            var alt = Axes.GetAltAxisPosition(position, Settings);
            alt[0] = Range.Range180(alt[0]);
            var altOk = IsTargetWithinHardwareLimits(alt);
            var posOk = IsTargetWithinHardwareLimits(position);
            if (!altOk) return null;
            if (posOk && altOk)
            {
                double currentX = _actualAxisX;
                double currentY = _actualAxisY;
                TryGetRawAxisSnapshot(out currentX, out currentY);
                var cl = ChooseClosestPositionPolar([currentX, currentY], position, alt);
                if (_flipOnNextGoto)
                {
                    cl = cl == "a" ? "b" : "a";
                    LogMount(new MonitorEntry
                    {
                        Datetime = HiResDateTime.UtcNow,
                        Device = MonitorDevice.Server,
                        Category = MonitorCategory.Server,
                        Type = MonitorType.Information,
                        Method = MethodBase.GetCurrentMethod()?.Name,
                        Thread = Environment.CurrentManagedThreadId,
                        Message = $"flip|{cl}|{currentX}|{position[0]}|{position[1]}|{alt[0]}|{alt[1]}"
                    });
                }
                if (cl != "b") { return null; }
                return alt;
            }
            return alt;
        }

        /// <summary>Get current local sidereal time.</summary>
        internal double GetLocalSiderealTime()
            => GetLocalSiderealTime(HiResDateTime.UtcNow);

        /// <summary>Get local sidereal time for specific UTC time.</summary>
        internal double GetLocalSiderealTime(DateTime utcNow)
        {
            var gsjd = JDate.Ole2Jd(utcNow);
            return Time.Lst(JDate.Epoch2000Days(), gsjd, false, Settings.Longitude);
        }

        /// <summary>Get local sidereal time for an explicit longitude.</summary>
        internal double GetLocalSiderealTime(double longitude)
        {
            var gsjd = JDate.Ole2Jd(HiResDateTime.UtcNow);
            return Time.Lst(JDate.Epoch2000Days(), gsjd, false, longitude);
        }

        /// <summary>Calculates if axis position is within the defined flip angle.</summary>
        public bool IsWithinFlipLimits(IReadOnlyList<double> position)
        {
            var absPos0 = Math.Abs(position[0]);
            return Settings.AlignmentMode switch
            {
                AlignmentMode.AltAz => (Settings.AxisLimitX >= absPos0) && (absPos0 >= 360.0 - Settings.AxisLimitX),
                AlignmentMode.Polar => (180.0 - Settings.AxisLimitX <= absPos0) && (absPos0 <= Settings.AxisLimitX),
                AlignmentMode.GermanPolar => FlipZoneGeometry.From(Settings).IsInFlipZone(position[0]),
                _ => throw new InvalidOperationException(),
            };
        }

        #endregion
    }
}
