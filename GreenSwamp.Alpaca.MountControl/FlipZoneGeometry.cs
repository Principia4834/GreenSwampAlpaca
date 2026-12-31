/* Copyright(C) 2025-2026 Andy Watson (andrew.w.watson@btinternet.com)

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

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>
    /// Flip zones and tracking limit of axis 1, as defined in docs\LIMITS-DESIGN.md sections 1.1 and 1.2.
    /// All axis 1 values are raw mount degrees (the frame of <see cref="SkySettings.AxisIndexX"/>), in both hemispheres.
    /// </summary>
    internal readonly record struct FlipZoneGeometry(
        AlignmentMode Mode,
        double Index,
        double Limit,
        double FlipAngle,
        double TrackingLimit,
        double Margin)
    {
        private const double ToleranceDeg = 1.0 / 3600;

        public static FlipZoneGeometry From(SkySettings settings) => new(
            settings.AlignmentMode,
            settings.AxisIndexX,
            settings.AxisLimitX,
            settings.HourAngleLimit,
            settings.AxisTrackingLimit,
            settings.AxisTrackingLimitMargin);

        public double LowerCentre => Mode switch
        {
            AlignmentMode.GermanPolar => 0,
            AlignmentMode.Polar => -90,
            AlignmentMode.AltAz => Index - 180,
            _ => throw new ArgumentOutOfRangeException(nameof(Mode), Mode, "Unsupported alignment mode"),
        };

        public double UpperCentre => Mode switch
        {
            AlignmentMode.GermanPolar => 180,
            AlignmentMode.Polar => 90,
            AlignmentMode.AltAz => Index + 180,
            _ => throw new ArgumentOutOfRangeException(nameof(Mode), Mode, "Unsupported alignment mode"),
        };

        /// <summary>Hardware travel available beyond the flip zone centre that is furthest from the index.</summary>
        public double HardwareRoom => Limit - Math.Max(Math.Abs(LowerCentre - Index), Math.Abs(UpperCentre - Index));

        public bool ZoneFitsHardwareLimits => FlipAngle <= HardwareRoom + ToleranceDeg;

        public bool TrackingLimitFitsHardwareLimits => FlipAngle + TrackingLimit + Margin <= HardwareRoom + ToleranceDeg;

        /// <summary>True inside either flip zone, edges included.</summary>
        public bool IsInFlipZone(double axisX) =>
            Math.Abs(axisX - LowerCentre) <= FlipAngle + ToleranceDeg
            || Math.Abs(axisX - UpperCentre) <= FlipAngle + ToleranceDeg;

        /// <summary>True between the two flip zones, the side that holds the index position.</summary>
        public bool IsIndexSide(double axisX) =>
            axisX > LowerCentre + FlipAngle + ToleranceDeg
            && axisX < UpperCentre - FlipAngle - ToleranceDeg;

        /// <summary>True past the outer edge of a flip zone, the furthest a slew may end.</summary>
        public bool IsBeyondFlipZone(double axisX) =>
            axisX > UpperCentre + FlipAngle + ToleranceDeg
            || axisX < LowerCentre - FlipAngle - ToleranceDeg;

        /// <summary>True at or beyond the tracking limit at either end of the travel.</summary>
        public bool IsInTriggerZone(double axisX) =>
            axisX >= UpperCentre + FlipAngle + TrackingLimit
            || axisX <= LowerCentre - FlipAngle - TrackingLimit;

        /// <summary>
        /// Chooses between the two axis positions that point at one target. Inside a flip zone the shortest slew
        /// wins, judged by the larger axis move. Outside it only the index side position is allowed.
        /// </summary>
        /// <param name="a">First candidate, raw axis degrees.</param>
        /// <param name="b">Second candidate, raw axis degrees.</param>
        /// <param name="current">Current raw axis position.</param>
        /// <param name="bIsCurrentSide">True when <paramref name="b"/> is on the current side; decides a tie.</param>
        /// <returns>The chosen candidate, or null when neither is allowed.</returns>
        public double[]? SelectSlewPosition(double[] a, double[] b, double[] current, bool bIsCurrentSide)
        {
            if (IsInFlipZone(a[0]) && IsInFlipZone(b[0]))
            {
                var moveA = LargerMove(a, current);
                var moveB = LargerMove(b, current);
                if (Math.Abs(moveA - moveB) <= ToleranceDeg) return bIsCurrentSide ? b : a;
                return moveA < moveB ? a : b;
            }

            if (IsIndexSide(a[0])) return a;
            return IsIndexSide(b[0]) ? b : null;
        }

        private static double LargerMove(double[] target, double[] current) =>
            Math.Max(Math.Abs(target[0] - current[0]), Math.Abs(target[1] - current[1]));
    }
}
