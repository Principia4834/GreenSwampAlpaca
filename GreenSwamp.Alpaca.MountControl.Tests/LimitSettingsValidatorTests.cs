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

using ModelSettings = GreenSwamp.Alpaca.Settings.Models.SkySettings;
using GreenSwamp.Alpaca.Settings.Services;

namespace GreenSwamp.Alpaca.MountControl.Tests;

public class LimitSettingsValidatorTests
{
    private static ModelSettings Valid(string mode = "GermanPolar") => new()
    {
        AlignmentMode = mode,
        AxisLimitX = 180,
        AxisIndexX = 0,
        AxisLowerLimitY = -180,
        AxisUpperLimitY = 180,
        HourAngleLimit = 15,
        AxisTrackingLimit = 5,
        HorizonLimit = 0,
        AxisHzTrackingLimit = 0,
        HardwareLimitsEnabled = true,
        MeridianTrackingAction = "None",
        HorizonTrackingAction = "None",
        HorizonLimitAction = "None",
    };

    private static string[] ErrorCodes(ModelSettings s)
        => LimitSettingsValidator.Validate(s).Where(i => i.IsError).Select(i => i.Code).ToArray();

    [Fact]
    public void ValidSettings_HaveNoIssues()
    {
        Assert.Empty(LimitSettingsValidator.Validate(Valid()));
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-5.0)]
    [InlineData(361.0)]
    [InlineData(double.NaN)]
    public void Axis1Range_Invalid(double value)
    {
        var s = Valid(); s.AxisLimitX = value;
        Assert.Contains("Axis1Range", ErrorCodes(s));
    }

    [Fact]
    public void IndexRange_Invalid()
    {
        var s = Valid(); s.AxisIndexX = 181;
        Assert.Contains("IndexRange", ErrorCodes(s));
    }

    [Fact]
    public void Axis2Order_LowerNotBelowUpper()
    {
        var s = Valid(); s.AxisLowerLimitY = 10; s.AxisUpperLimitY = 10;
        Assert.Contains("Axis2Order", ErrorCodes(s));
    }

    [Fact]
    public void Axis2Range_PolarLimitedTo90_OthersTo180()
    {
        var polar = Valid("Polar"); polar.AxisUpperLimitY = 120;
        var altaz = Valid("AltAz"); altaz.AxisUpperLimitY = 120;

        Assert.Contains("Axis2Range", ErrorCodes(polar));
        Assert.DoesNotContain("Axis2Range", ErrorCodes(altaz));
    }

    [Fact]
    public void MotionLimitRanges_Invalid()
    {
        var s = Valid();
        s.HourAngleLimit = 200; s.AxisTrackingLimit = -1; s.HorizonLimit = 95; s.AxisHzTrackingLimit = -95;

        var codes = ErrorCodes(s);

        Assert.Contains("FlipRange", codes);
        Assert.Contains("TrackingRange", codes);
        Assert.Contains("HorizonRange", codes);
        Assert.Contains("HorizonTrackingRange", codes);
    }

    [Fact]
    public void FlipBeyondHardware_IsWarningOnlyForGem()
    {
        var gem = Valid(); gem.AxisLimitX = 20; gem.HourAngleLimit = 15; gem.AxisTrackingLimit = 10;
        var altaz = Valid("AltAz"); altaz.AxisLimitX = 20; altaz.HourAngleLimit = 15; altaz.AxisTrackingLimit = 10;

        var gemIssue = Assert.Single(LimitSettingsValidator.Validate(gem));
        Assert.Equal("FlipBeyondHardware", gemIssue.Code);
        Assert.False(gemIssue.IsError);
        Assert.Empty(LimitSettingsValidator.Validate(altaz));
    }

    [Fact]
    public void InvalidAction_IsError()
    {
        var s = Valid(); s.HorizonLimitAction = "Explode";
        Assert.Contains("ActionInvalid", ErrorCodes(s));
    }

    [Fact]
    public void ParkAction_WithoutParkPosition_IsWarning()
    {
        var s = Valid(); s.HorizonTrackingAction = "Park"; s.ParkHzLimitName = "Missing";

        var issue = Assert.Single(LimitSettingsValidator.Validate(s));

        Assert.Equal("ParkMissing", issue.Code);
        Assert.False(issue.IsError);
    }
}
