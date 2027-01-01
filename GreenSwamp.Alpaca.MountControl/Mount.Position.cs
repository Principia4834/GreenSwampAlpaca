/* Copyright(C) 2025-2026 Andy Watson (andrew.w.watson@btinternet.com)
Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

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
            // In a flip zone take the shortest slew, outside it the index side
            var alt = Axes.GetAltAxisPosition(position, Settings);
            // Polar axis 1 is measured either side of the index
            if (Settings.AlignmentMode == AlignmentMode.Polar) alt[0] = Range.Range180(alt[0]);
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

        /// <summary>
        /// A sync corrects the recorded position, so the target stays on the cable wrap (Alt/Az)
        /// or axis orientation (Polar) the mount is already on.
        /// </summary>
        internal double[] KeepOrientationOnSync(double[] target)
        {
            TryGetRawAxisSnapshot(out var currentX, out var currentY);
            FollowCableWrap(target, [currentX, currentY]);
            if (Settings.AlignmentMode != AlignmentMode.Polar) return target;

            var alt = Axes.GetAltAxisPosition(target, Settings);
            alt[0] = Range.Range180(alt[0]);
            alt[1] = Range.Range180(alt[1]);

            double Distance(double[] p) => Math.Max(
                Math.Abs(Range.Range180(p[0] - currentX)),
                Math.Abs(Range.Range180(p[1] - currentY)));

            return Distance(alt) < Distance(target) ? alt : target;
        }

        /// <summary>
        /// Alt/Az: keeps a target on the cable wrap the mount is already on,
        /// rather than a full turn away at the other axis 1 position.
        /// </summary>
        internal void FollowCableWrap(double[] target, double[] current)
        {
            if (Settings.AlignmentMode != AlignmentMode.AltAz) return;
            target[0] = current[0] + Range.Range180(target[0] - current[0]);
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
            return FlipZoneGeometry.From(Settings).IsInFlipZone(position[0]);
        }

        #endregion
    }
}
