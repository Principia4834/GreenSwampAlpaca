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

using GreenSwamp.Alpaca.Settings.Models;

namespace GreenSwamp.Alpaca.Settings.Services
{
    /// <summary>One problem found in the hardware or motion limit settings.</summary>
    /// <param name="Code">Stable code; the UI maps it to a localized message (Lim_Err_&lt;Code&gt;).</param>
    /// <param name="Property">Name of the setting the problem relates to.</param>
    /// <param name="Message">English description for logs.</param>
    /// <param name="IsError">True when the value is unusable; false for a warning.</param>
    public sealed record LimitSettingsIssue(string Code, string Property, string Message, bool IsError);

    /// <summary>
    /// Cross-field validation of hardware limits (absolute axis limits) and motion limits (flip, tracking and horizon limits).
    /// </summary>
    public static class LimitSettingsValidator
    {
        private static readonly string[] ValidActions = ["None", "Stop", "TrackingOff", "Park"];

        public static IReadOnlyList<LimitSettingsIssue> Validate(SkySettings settings)
        {
            var issues = new List<LimitSettingsIssue>();
            var isPolar = string.Equals(settings.AlignmentMode, "Polar", StringComparison.OrdinalIgnoreCase);
            var isGem = string.Equals(settings.AlignmentMode, "GermanPolar", StringComparison.OrdinalIgnoreCase);

            // Hardware limits
            if (!double.IsFinite(settings.AxisLimitX) || settings.AxisLimitX <= 0 || settings.AxisLimitX > 360)
                issues.Add(Error("Axis1Range", nameof(SkySettings.AxisLimitX), "Axis 1 limit must be greater than 0 and at most 360 degrees."));

            if (!double.IsFinite(settings.AxisIndexX) || Math.Abs(settings.AxisIndexX) > 180)
                issues.Add(Error("IndexRange", nameof(SkySettings.AxisIndexX), "Axis 1 index position must be within +/-180 degrees."));

            var axis2Max = isPolar ? 90.0 : 180.0;
            if (!double.IsFinite(settings.AxisLowerLimitY) || !double.IsFinite(settings.AxisUpperLimitY)
                || settings.AxisLowerLimitY < -axis2Max || settings.AxisUpperLimitY > axis2Max)
                issues.Add(Error("Axis2Range", nameof(SkySettings.AxisLowerLimitY), $"Axis 2 limits must be within +/-{axis2Max:0} degrees."));
            else if (settings.AxisLowerLimitY >= settings.AxisUpperLimitY)
                issues.Add(Error("Axis2Order", nameof(SkySettings.AxisLowerLimitY), "Axis 2 lower limit must be below the upper limit."));

            // Motion limits
            if (!double.IsFinite(settings.HourAngleLimit) || settings.HourAngleLimit < 0 || settings.HourAngleLimit > 180)
                issues.Add(Error("FlipRange", nameof(SkySettings.HourAngleLimit), "Flip half-range must be within 0 to 180 degrees."));

            if (!double.IsFinite(settings.AxisTrackingLimit) || settings.AxisTrackingLimit < 0)
                issues.Add(Error("TrackingRange", nameof(SkySettings.AxisTrackingLimit), "Tracking limit beyond the flip limit must not be negative."));

            if (!double.IsFinite(settings.HorizonLimit) || Math.Abs(settings.HorizonLimit) > 90)
                issues.Add(Error("HorizonRange", nameof(SkySettings.HorizonLimit), "Horizon limit must be within +/-90 degrees."));

            if (!double.IsFinite(settings.AxisHzTrackingLimit) || Math.Abs(settings.AxisHzTrackingLimit) > 90)
                issues.Add(Error("HorizonTrackingRange", nameof(SkySettings.AxisHzTrackingLimit), "Horizon tracking limit must be within +/-90 degrees."));

            if (isGem && settings.HardwareLimitsEnabled && settings.HourAngleLimit + settings.AxisTrackingLimit > settings.AxisLimitX)
                issues.Add(Warning("FlipBeyondHardware", nameof(SkySettings.HourAngleLimit), "Flip range plus tracking limit extends beyond the hardware limit."));

            CheckAction(issues, settings, settings.MeridianTrackingAction, settings.ParkLimitName, nameof(SkySettings.MeridianTrackingAction));
            CheckAction(issues, settings, settings.HorizonTrackingAction, settings.ParkHzLimitName, nameof(SkySettings.HorizonTrackingAction));
            CheckAction(issues, settings, settings.HorizonLimitAction, settings.ParkHzLimitName, nameof(SkySettings.HorizonLimitAction));

            return issues;
        }

        private static void CheckAction(List<LimitSettingsIssue> issues, SkySettings settings, string? action, string? parkName, string property)
        {
            if (!ValidActions.Contains(action, StringComparer.OrdinalIgnoreCase))
            {
                issues.Add(Error("ActionInvalid", property, $"{property} must be None, Stop, TrackingOff or Park."));
                return;
            }

            if (!string.Equals(action, "Park", StringComparison.OrdinalIgnoreCase)) return;

            if (string.IsNullOrWhiteSpace(parkName) || settings.ParkPositions?.Any(p => p.Name == parkName) != true)
                issues.Add(Warning("ParkMissing", property, $"{property} is Park but park position '{parkName}' does not exist."));
        }

        private static LimitSettingsIssue Error(string code, string property, string message) => new(code, property, message, true);

        private static LimitSettingsIssue Warning(string code, string property, string message) => new(code, property, message, false);
    }
}
