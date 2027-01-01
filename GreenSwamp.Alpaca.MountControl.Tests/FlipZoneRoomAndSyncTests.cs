using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class FlipZoneRoomAndSyncTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-fzrs-" + Guid.NewGuid().ToString("N"));

    public FlipZoneRoomAndSyncTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static Mount NewMount(AlignmentMode mode, double index, double limit, double flipAngle = 15)
    {
        var svc = new VersionedSettingsService(new ConfigurationBuilder().Build());
        var device = svc.BuildDeviceForMode(0, "FlipZoneRoomTest", MountType.Simulator, mode);
        var settings = new SkySettings(device, svc)
        {
            AlignmentMode = mode,
            Mount = MountType.Simulator,
            Latitude = 50,
            AxisIndexX = index,
            AxisLimitX = limit,
            HourAngleLimit = flipAngle,
            AxisTrackingLimit = 5,
            AxisTrackingLimitMargin = 5,
        };
        return new Mount("device-0", settings);
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, 90, 120)]
    [InlineData(AlignmentMode.Polar, 0, 115)]
    [InlineData(AlignmentMode.AltAz, 0, 210)]
    public void NoWarningWhenZoneAndTrackingLimitFit(AlignmentMode mode, double index, double limit)
    {
        var mount = NewMount(mode, index, limit);

        Assert.Null(mount.CheckFlipZoneRoom());
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, 0, 180)]
    [InlineData(AlignmentMode.Polar, 0, 100)]
    [InlineData(AlignmentMode.AltAz, 0, 190)]
    public void WarnsWhenFlipZoneDoesNotFit(AlignmentMode mode, double index, double limit)
    {
        var mount = NewMount(mode, index, limit);

        Assert.StartsWith("Flip zone does not fit", mount.CheckFlipZoneRoom());
    }

    [Fact]
    public void WarnsWhenOnlyTrackingLimitDoesNotFit()
    {
        var mount = NewMount(AlignmentMode.AltAz, 0, 200);

        Assert.StartsWith("Tracking limit does not fit", mount.CheckFlipZoneRoom());
    }

    [Fact]
    public void WarnsOnceForEachChangeOfSettings()
    {
        var mount = NewMount(AlignmentMode.AltAz, 0, 190);

        Assert.NotNull(mount.CheckFlipZoneRoom());
        Assert.Null(mount.CheckFlipZoneRoom());

        mount.Settings.HourAngleLimit = 12;
        Assert.NotNull(mount.CheckFlipZoneRoom());

        mount.Settings.HourAngleLimit = 0;
        mount.Settings.AxisTrackingLimit = 0;
        Assert.Null(mount.CheckFlipZoneRoom());
    }

    private static void SetPosition(Mount mount, double x, double y)
    {
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(Mount).GetField("_actualAxisX", flags)!.SetValue(mount, x);
        typeof(Mount).GetField("_actualAxisY", flags)!.SetValue(mount, y);
    }

    [Theory]
    [InlineData(190, -170, 190)]
    [InlineData(190, -171, 189)]
    [InlineData(-190, 170, -190)]
    [InlineData(179, -179, 181)]
    [InlineData(10, 12, 12)]
    public void AltAzSyncStaysOnTheCurrentCableWrap(double currentX, double azimuth, double expected)
    {
        var mount = NewMount(AlignmentMode.AltAz, 0, 210);
        SetPosition(mount, currentX, 40);

        var axes = mount.KeepOrientationOnSync(Axes.AzAltToAxesXy([azimuth, 40], mount.Settings));

        Assert.Equal(expected, axes[0], 6);
        Assert.Equal(40, axes[1], 6);
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar)]
    [InlineData(AlignmentMode.Polar)]
    public void EquatorialSyncTargetIsUnchanged(AlignmentMode mode)
    {
        var mount = NewMount(mode, 0, 180);
        SetPosition(mount, 170, 40);

        var axes = mount.KeepOrientationOnSync([-170, 40]);

        Assert.Equal(-170, axes[0], 6);
    }

    [Fact]
    public void PolarSyncStaysOnTheCurrentAxisOrientation()
    {
        var mount = NewMount(AlignmentMode.Polar, 0, 180);
        var target = Axes.AzAltToAxesXy([151, 51], mount.Settings);
        var other = Axes.GetAltAxisPosition(target, mount.Settings);
        SetPosition(mount, other[0] + 1, other[1] + 1);

        var axes = mount.KeepOrientationOnSync(target);

        Assert.Equal(Principles.Range.Range180(other[0]), axes[0], 6);
        Assert.Equal(Principles.Range.Range180(other[1]), axes[1], 6);
    }
}
