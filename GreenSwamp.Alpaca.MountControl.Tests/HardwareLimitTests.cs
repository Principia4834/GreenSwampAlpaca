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
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class HardwareLimitTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-hwl-" + Guid.NewGuid().ToString("N"));

    public HardwareLimitTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static VersionedSettingsService CreateService() => new(new ConfigurationBuilder().Build());

    private static Settings.Models.SkySettings NewDevice(VersionedSettingsService svc, AlignmentMode mode)
        => svc.BuildDeviceForMode(0, "HwLimitTest", MountType.Simulator, mode);

    private static Mount NewMount(AlignmentMode mode, Action<SkySettings>? configure = null)
    {
        var svc = CreateService();
        var settings = new SkySettings(NewDevice(svc, mode), svc);
        settings.AlignmentMode = mode;
        settings.HardwareLimitsEnabled = true;
        settings.AxisIndexX = 0;
        settings.AxisLimitX = 100;
        settings.AxisLowerLimitY = -20;
        settings.AxisUpperLimitY = 120;
        configure?.Invoke(settings);
        return new Mount("device-0", settings);
    }

    // ---- Template defaults for the new keys ----

    [Theory]
    [InlineData(AlignmentMode.GermanPolar)]
    [InlineData(AlignmentMode.Polar)]
    [InlineData(AlignmentMode.AltAz)]
    public void NewDevice_HasHardwareLimitDefaults(AlignmentMode mode)
    {
        var device = NewDevice(CreateService(), mode);

        Assert.True(device.HardwareLimitsEnabled);
        Assert.Equal(0.0, device.AxisIndexX);
        Assert.Equal("None", device.HorizonLimitAction);
    }

    [Fact]
    public void RuntimeWrapper_ExposesNewSettings()
    {
        var svc = CreateService();
        var runtime = new SkySettings(NewDevice(svc, AlignmentMode.GermanPolar), svc);

        Assert.True(runtime.HardwareLimitsEnabled);
        Assert.Equal(0.0, runtime.AxisIndexX);
        Assert.Equal(LimitAction.None, runtime.HorizonLimitAction);

        runtime.HardwareLimitsEnabled = false;
        runtime.AxisIndexX = 12.5;
        runtime.HorizonLimitAction = LimitAction.Park;

        Assert.False(runtime.HardwareLimitsEnabled);
        Assert.Equal(12.5, runtime.AxisIndexX);
        Assert.Equal(LimitAction.Park, runtime.HorizonLimitAction);
    }

    [Fact]
    public void EffectiveUpperLimit_AddsLatitudeOnlyForPolar()
    {
        var polar = NewMount(AlignmentMode.Polar, s => { s.PolarMode = PolarMode.Right; s.Latitude = 50; s.AxisUpperLimitY = 30; });
        var gem = NewMount(AlignmentMode.GermanPolar, s => { s.Latitude = 50; s.AxisUpperLimitY = 30; });

        Assert.Equal(30, polar.Settings.AxisUpperLimitY, 6);
        Assert.Equal(80, polar.GetHardwareLimits().UpperY, 6);
        Assert.Equal(30, gem.GetHardwareLimits().UpperY, 6);
    }

    // ---- Limit flags ----

    [Fact]
    public void Flags_InsideLimits_AllClear()
    {
        var mount = NewMount(AlignmentMode.GermanPolar);

        mount.UpdateHardwareLimitStatus(50, 60);

        Assert.False(mount.LimitStatus.AtLimit);
    }

    [Fact]
    public void Flags_Axis1_IsSymmetricAboutIndex()
    {
        var mount = NewMount(AlignmentMode.GermanPolar, s => s.AxisIndexX = 30);

        mount.UpdateHardwareLimitStatus(131, 0);
        Assert.True(mount.LimitStatus.AtUpperLimitAxisX);
        Assert.False(mount.LimitStatus.AtLowerLimitAxisX);

        mount.UpdateHardwareLimitStatus(-71, 0);
        Assert.True(mount.LimitStatus.AtLowerLimitAxisX);
        Assert.False(mount.LimitStatus.AtUpperLimitAxisX);

        // -80 is outside +/-100 about 0, but inside +/-100 about 30
        mount.UpdateHardwareLimitStatus(-69, 0);
        Assert.False(mount.LimitStatus.AtLimit);
    }

    [Fact]
    public void Flags_Axis2_UpperAndLower()
    {
        var mount = NewMount(AlignmentMode.AltAz);

        mount.UpdateHardwareLimitStatus(0, 121);
        Assert.True(mount.LimitStatus.AtUpperLimitAxisY);

        mount.UpdateHardwareLimitStatus(0, -21);
        Assert.True(mount.LimitStatus.AtLowerLimitAxisY);
        Assert.False(mount.LimitStatus.AtUpperLimitAxisY);
    }

    [Fact]
    public void Flags_Disabled_NeverSet()
    {
        var mount = NewMount(AlignmentMode.GermanPolar, s => s.HardwareLimitsEnabled = false);

        mount.UpdateHardwareLimitStatus(500, 500);

        Assert.False(mount.LimitStatus.AtLimit);
    }

    [Fact]
    public void Flags_AreIndependentOfMotionLimitsOn()
    {
        var mount = NewMount(AlignmentMode.AltAz, s => s.LimitsOn = false);

        mount.UpdateHardwareLimitStatus(150, 0);

        Assert.True(mount.LimitStatus.AtUpperLimitAxisX);
    }

    // ---- Polar mirroring and latitude ----

    [Fact]
    public void Limits_PolarRight_UseLatitudeAddOn()
    {
        var mount = NewMount(AlignmentMode.Polar, s =>
        {
            s.Latitude = 50; s.PolarMode = PolarMode.Right; s.AxisLowerLimitY = -10; s.AxisUpperLimitY = 30;
        });

        var (limitX, lower, upper) = mount.GetHardwareLimits();

        Assert.Equal(100, limitX);
        Assert.Equal(-10, lower, 6);
        Assert.Equal(80, upper, 6);
    }

    [Fact]
    public void Limits_PolarLeft_AreMirrored()
    {
        var mount = NewMount(AlignmentMode.Polar, s =>
        {
            s.Latitude = 50; s.Mount = MountType.SkyWatcher; s.PolarMode = PolarMode.Left; s.AxisLowerLimitY = -10; s.AxisUpperLimitY = 30;
        });

        var (_, lower, upper) = mount.GetHardwareLimits();

        Assert.Equal(100, lower, 6);   // 180 - 80
        Assert.Equal(190, upper, 6);   // 180 - (-10)
    }

    // ---- Target validation ----

    [Fact]
    public void Target_InsideAndOutside()
    {
        var mount = NewMount(AlignmentMode.GermanPolar, s => s.AxisIndexX = 30);

        Assert.True(mount.IsTargetWithinHardwareLimits([130, 60]));
        Assert.False(mount.IsTargetWithinHardwareLimits([131, 60]));
        Assert.False(mount.IsTargetWithinHardwareLimits([0, 121]));
        Assert.False(mount.IsTargetWithinHardwareLimits([0, -21]));
    }

    [Fact]
    public void Validate_Disabled_AcceptsAnything()
    {
        var mount = NewMount(AlignmentMode.GermanPolar, s => s.HardwareLimitsEnabled = false);

        Assert.Null(mount.ValidateSlewAgainstHardwareLimits([0, 0], SlewType.SlewRaDec));
    }

    [Theory]
    [InlineData(SlewType.SlewHome)]
    [InlineData(SlewType.SlewPark)]
    [InlineData(SlewType.SlewMoveAxis)]
    public void Validate_AxisTargets_BeyondLimits_AreRejected(SlewType type)
    {
        var mount = NewMount(AlignmentMode.AltAz);

        Assert.Equal("Target is beyond the hardware limits", mount.ValidateSlewAgainstHardwareLimits([1000, 1000], type));
        Assert.Null(mount.ValidateSlewAgainstHardwareLimits([10, 10], type));
    }

    [Theory]
    [InlineData(SlewType.SlewNone)]
    [InlineData(SlewType.SlewSettle)]
    public void Validate_NonTargetSlews_AreNotChecked(SlewType type)
    {
        var mount = NewMount(AlignmentMode.GermanPolar);

        Assert.Null(mount.ValidateSlewAgainstHardwareLimits([1000, 1000], type));
    }

    private static System.Text.Json.JsonElement LoadOverrides(AlignmentMode mode)
    {
        var name = mode switch
        {
            AlignmentMode.GermanPolar => "germanpolar-overrides.json",
            AlignmentMode.Polar => "polar-overrides.json",
            _ => "altaz-overrides.json"
        };
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "GreenSwamp.Alpaca.Settings", "Templates", name)))
            dir = dir.Parent;
        Assert.NotNull(dir);
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "GreenSwamp.Alpaca.Settings", "Templates", name)));
        return doc.RootElement.GetProperty("Overrides").Clone();
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, MountType.Simulator)]
    [InlineData(AlignmentMode.GermanPolar, MountType.SkyWatcher)]
    [InlineData(AlignmentMode.Polar, MountType.Simulator)]
    [InlineData(AlignmentMode.Polar, MountType.SkyWatcher)]
    [InlineData(AlignmentMode.AltAz, MountType.Simulator)]
    [InlineData(AlignmentMode.AltAz, MountType.SkyWatcher)]
    public void TemplateHome_IsInsideTemplateHardwareLimits(AlignmentMode mode, MountType type)
    {
        var o = LoadOverrides(mode);
        var svc = CreateService();
        var settings = new SkySettings(NewDevice(svc, mode), svc)
        {
            AlignmentMode = mode,
            Mount = type,
            Latitude = 50,
            AxisLimitX = o.GetProperty("AxisLimitX").GetDouble(),
            AxisIndexX = o.GetProperty("AxisIndexX").GetDouble(),
            AxisLowerLimitY = o.GetProperty("AxisLowerLimitY").GetDouble(),
            AxisUpperLimitY = o.GetProperty("AxisUpperLimitY").GetDouble(),
            HomeAxisX = o.GetProperty("HomeAxisX").GetDouble(),
            HomeAxisY = o.GetProperty("HomeAxisY").GetDouble(),
        };
        var mount = new Mount("device-0", settings);

        var home = mount.GetHomeAxes(settings.HomeAxisX, settings.HomeAxisY);

        Assert.True(mount.IsTargetWithinHardwareLimits([home.X, home.Y]),
            $"{mode}/{type} home ({home.X}, {home.Y}) is outside limits X={settings.AxisLimitX} about {settings.AxisIndexX}, Y={settings.AxisLowerLimitY}..{mount.GetHardwareLimits().UpperY}");
    }

    // ---- Penetration (basis of the retreat rule) ----

    [Fact]
    public void Penetration_ZeroInside_GrowsOutside_ShrinksOnRetreat()
    {
        var mount = NewMount(AlignmentMode.GermanPolar);

        Assert.Equal(0, mount.GetHardwarePenetration(50, 50), 9);

        var atLimit = mount.GetHardwarePenetration(101, 50);
        var further = mount.GetHardwarePenetration(103, 50);
        var retreating = mount.GetHardwarePenetration(100.5, 50);

        Assert.Equal(1, atLimit, 9);
        Assert.True(further > atLimit);
        Assert.True(retreating < atLimit);
    }

    [Fact]
    public void Penetration_SumsBothAxes()
    {
        var mount = NewMount(AlignmentMode.AltAz);

        Assert.Equal(5 + 7, mount.GetHardwarePenetration(105, 127), 9);
    }

    [Fact]
    public void HardwareLimitActive_IsFalseInitially()
    {
        Assert.False(NewMount(AlignmentMode.GermanPolar).HardwareLimitActive);
    }

    // ---- Stop and retreat (CheckHardwareLimits) ----

    private static void SetPosition(Mount mount, double x, double y)
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(Mount).GetField("_actualAxisX", flags)!.SetValue(mount, x);
        typeof(Mount).GetField("_actualAxisY", flags)!.SetValue(mount, y);
        mount.UpdateHardwareLimitStatus(x, y);
    }

    [Fact]
    public void Check_ReachingLimit_StopsAndWarns()
    {
        var mount = NewMount(AlignmentMode.AltAz);

        SetPosition(mount, 105, 0);
        mount.CheckHardwareLimits();

        Assert.True(mount.HardwareLimitActive);
        Assert.True(mount.LimitWarningActive);
    }

    [Fact]
    public void Check_RetreatingWhileLatched_DoesNotStopAgainAndReleasesInside()
    {
        var mount = NewMount(AlignmentMode.AltAz);
        SetPosition(mount, 105, 0);
        mount.CheckHardwareLimits();
        var sequence = mount.LimitWarningSequence;

        SetPosition(mount, 103, 0);
        mount.CheckHardwareLimits();
        Assert.Equal(sequence, mount.LimitWarningSequence);
        Assert.True(mount.HardwareLimitActive);

        SetPosition(mount, 90, 0);
        mount.CheckHardwareLimits();
        Assert.False(mount.HardwareLimitActive);
        Assert.False(mount.LimitWarningActive);
    }

    [Fact]
    public void Check_OutwardMotionWhileLatched_StopsAgain()
    {
        var mount = NewMount(AlignmentMode.AltAz);
        SetPosition(mount, 105, 0);
        mount.CheckHardwareLimits();
        var sequence = mount.LimitWarningSequence;

        SetPosition(mount, 107, 0);
        mount.CheckHardwareLimits();

        Assert.True(mount.LimitWarningSequence > sequence);
    }

    // ---- Tracking stays off after a limit stop (R2) ----

    [Fact]
    public void TrackingLock_IsFalseInitially_AndAfterSlewRestoreIsNotBlocked()
    {
        var mount = NewMount(AlignmentMode.AltAz);

        Assert.False(mount.TrackingLockedByLimit);
        Assert.False(mount.AbortSlewInProgress);
    }

    [Fact]
    public void HardwareLimitStop_LocksTracking_AndSlewRestoreKeepsTrackingOff()
    {
        var mount = NewMount(AlignmentMode.GermanPolar);

        SetPosition(mount, 105, 0);
        mount.CheckHardwareLimits();
        mount.ApplyTrackingAfterSlew(true);

        Assert.True(mount.TrackingLockedByLimit);
        Assert.False(mount.Tracking);
        // The Alpaca abort path is separate and must not be affected by a limit stop
        Assert.False(mount.AbortSlewInProgress);
    }

    [Fact]
    public void RetreatingAndReleasingTheLatch_DoesNotUnlockTracking()
    {
        var mount = NewMount(AlignmentMode.GermanPolar);
        SetPosition(mount, 105, 0);
        mount.CheckHardwareLimits();

        SetPosition(mount, 90, 0);
        mount.CheckHardwareLimits();
        mount.ApplyTrackingAfterSlew(true);

        Assert.False(mount.HardwareLimitActive);
        Assert.True(mount.TrackingLockedByLimit);
        Assert.False(mount.Tracking);
    }

    [Theory]
    [InlineData(LimitAction.Stop)]
    [InlineData(LimitAction.TrackingOff)]
    [InlineData(LimitAction.Park)]
    public void MotionLimitAction_LocksTracking(LimitAction action)
    {
        var mount = NewMount(AlignmentMode.GermanPolar);
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

        typeof(Mount).GetMethod("HandleLimitAction", flags)!.Invoke(mount, ["Test limit", action, "none"]);

        Assert.True(mount.TrackingLockedByLimit);
    }

    [Fact]
    public void MotionLimitAction_None_DoesNotLockTracking()
    {
        var mount = NewMount(AlignmentMode.GermanPolar);
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

        typeof(Mount).GetMethod("HandleLimitAction", flags)!.Invoke(mount, ["Test limit", LimitAction.None, "none"]);

        Assert.False(mount.TrackingLockedByLimit);
    }

    [Fact]
    public void Check_Disabled_NeverLatches()
    {
        var mount = NewMount(AlignmentMode.AltAz, s => s.HardwareLimitsEnabled = false);

        SetPosition(mount, 500, 500);
        mount.CheckHardwareLimits();

        Assert.False(mount.HardwareLimitActive);
    }
}