using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class AltAzFlipZoneTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-aafz-" + Guid.NewGuid().ToString("N"));

    public AltAzFlipZoneTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static Mount NewMount(double index = 0)
    {
        var svc = new VersionedSettingsService(new ConfigurationBuilder().Build());
        var device = svc.BuildDeviceForMode(0, "AltAzFlipTest", MountType.Simulator, AlignmentMode.AltAz);
        var settings = new SkySettings(device, svc)
        {
            AlignmentMode = AlignmentMode.AltAz,
            Mount = MountType.Simulator,
            Latitude = 50,
            HardwareLimitsEnabled = true,
            AxisIndexX = index,
            AxisLimitX = 210,
            AxisLowerLimitY = -10,
            AxisUpperLimitY = 90,
            HourAngleLimit = 15,
            LimitsOn = true,
        };
        return new Mount("device-0", settings);
    }

    private static void SetPosition(Mount mount, double x, double y)
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(Mount).GetField("_actualAxisX", flags)!.SetValue(mount, x);
        typeof(Mount).GetField("_actualAxisY", flags)!.SetValue(mount, y);
    }

    [Theory]
    [InlineData(165, true)]
    [InlineData(164.99, false)]
    [InlineData(195, true)]
    [InlineData(195.01, false)]
    [InlineData(-165, true)]
    [InlineData(-195, true)]
    public void FlipZone_IsOppositeTheIndex(double rawX, bool inZone)
    {
        var mount = NewMount();

        Assert.Equal(inZone, mount.IsWithinFlipLimits([rawX, 40]));
    }

    [Theory]
    [InlineData(0, -150, -150)]
    [InlineData(0, 190, -170)]
    [InlineData(20, -150, -150)]
    [InlineData(20, -170, 190)]
    [InlineData(-20, 170, -190)]
    public void AxisTarget_IsWithinHalfATurnOfTheIndex(double index, double azimuth, double expected)
    {
        var mount = NewMount(index);

        var axes = Axes.AzAltToAxesXy([azimuth, 40], mount.Settings);

        Assert.Equal(expected, axes[0], 6);
    }

    [Theory]
    [InlineData(150, 170)]
    [InlineData(-150, -190)]
    public void InZone_TakesShortestSlew(double currentX, double expected)
    {
        var mount = NewMount();
        SetPosition(mount, currentX, 40);

        var axes = Axes.AzAltToAxesXy([170, 40], mount.Settings, selectAlternatePosition: mount.GetAlternatePosition);

        Assert.Equal(expected, axes[0], 6);

        mount.FlipOnNextGoto = true;
        axes = Axes.AzAltToAxesXy([170, 40], mount.Settings, selectAlternatePosition: mount.GetAlternatePosition);

        Assert.Equal(expected > 0 ? expected - 360 : expected + 360, axes[0], 6);
    }

    [Theory]
    [InlineData(195)]
    [InlineData(-195)]
    public void OutsideZone_TakesIndexSideWhereverTheMountIs(double currentX)
    {
        var mount = NewMount();
        SetPosition(mount, currentX, 40);
        mount.FlipOnNextGoto = true;

        Assert.Null(mount.GetAlternatePosition([160, 40]));
        Assert.Null(mount.GetAlternatePosition([-160, 40]));
    }

    [Theory]
    [InlineData(195, true)]
    [InlineData(195.01, false)]
    [InlineData(-195, true)]
    [InlineData(-195.01, false)]
    public void SlewLimit_IsOuterEdgeOfFlipZone(double rawX, bool allowed)
    {
        var mount = NewMount();

        Assert.Equal(allowed, mount.IsTargetWithinMeridianLimit([rawX, 40], SlewType.SlewMoveAxis));
    }

    [Theory]
    [InlineData(0, 0, PointingState.Normal)]
    [InlineData(0, -0.1, PointingState.ThroughThePole)]
    [InlineData(20, 10, PointingState.ThroughThePole)]
    [InlineData(20, 30, PointingState.Normal)]
    public void SideOfPier_ChangesAtTheIndex(double index, double rawX, PointingState expected)
    {
        var mount = NewMount(index);
        SetPosition(mount, rawX, 40);

        Assert.Equal(expected, mount.SideOfPier);
    }

    [Theory]
    [InlineData(90, 90, false, PointingState.Normal)]
    [InlineData(90, -90, false, PointingState.ThroughThePole)]
    [InlineData(-90, 90, false, PointingState.Normal)]
    [InlineData(170, 175, false, PointingState.Normal)]
    [InlineData(170, 175, true, PointingState.ThroughThePole)]
    public void DetermineSideOfPier_IsTheSideTheGoToEndsOn(double currentX, double azimuth, bool flip, PointingState expected)
    {
        var mount = NewMount();
        SetPosition(mount, currentX, 40);
        mount.FlipOnNextGoto = flip;
        var raDec = Axes.AxesXyToRaDec([azimuth, 40], mount.Settings);

        Assert.Equal(expected, mount.DetermineSideOfPier(raDec[0], raDec[1]));
    }

    [Theory]
    [InlineData(198, -164, 196)]
    [InlineData(-198, 164, -196)]
    [InlineData(10, 12, 12)]
    public void MovingTarget_StaysOnTheCurrentCableWrap(double currentX, double targetX, double expected)
    {
        var mount = NewMount();
        double[] target = [targetX, 40];

        mount.FollowCableWrap(target, [currentX, 40]);

        Assert.Equal(expected, target[0], 6);
    }
}
