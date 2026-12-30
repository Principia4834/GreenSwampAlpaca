using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class GemFlipZoneTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-gfz-" + Guid.NewGuid().ToString("N"));

    public GemFlipZoneTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static Mount NewMount(double latitude = 50, double axisLimitX = 120)
    {
        var svc = new VersionedSettingsService(new ConfigurationBuilder().Build());
        var device = svc.BuildDeviceForMode(0, "GemFlipTest", MountType.Simulator, AlignmentMode.GermanPolar);
        var settings = new SkySettings(device, svc)
        {
            AlignmentMode = AlignmentMode.GermanPolar,
            Mount = MountType.Simulator,
            Latitude = latitude,
            HardwareLimitsEnabled = true,
            AxisIndexX = 90,
            AxisLimitX = axisLimitX,
            AxisLowerLimitY = -180,
            AxisUpperLimitY = 180,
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
    [InlineData(10, 90, false)]
    [InlineData(170, 90, true)]
    public void InZone_TakesShortestSlew(double currentX, double currentY, bool expectAlternate)
    {
        var mount = NewMount();
        SetPosition(mount, currentX, currentY);

        var alt = mount.GetAlternatePosition([10, 60]);

        Assert.Equal(expectAlternate, alt != null);
    }

    [Fact]
    public void InZone_IncludesEdge()
    {
        var mount = NewMount();
        SetPosition(mount, 190, 90);

        Assert.NotNull(mount.GetAlternatePosition([15, 60]));
        Assert.Null(mount.GetAlternatePosition([15.01, 60]));
    }

    [Fact]
    public void InZone_JudgesByLargerAxisMove()
    {
        var mount = NewMount();
        SetPosition(mount, 95, 150);

        // Axis 1 alone is nearer 10; the larger move is smaller to the alternate (190, 140)
        var alt = mount.GetAlternatePosition([10, 40]);

        Assert.Equal([190.0, 140.0], alt!);
    }

    [Theory]
    [InlineData(40, false)]
    [InlineData(140, true)]
    public void InZone_TieStaysOnCurrentSide(double currentY, bool expectAlternate)
    {
        var mount = NewMount();
        // Both sides need 90 degrees of axis 1, which is the larger move
        SetPosition(mount, 100, currentY);

        var alt = mount.GetAlternatePosition([10, 60]);

        Assert.Equal(expectAlternate, alt != null);
    }

    [Fact]
    public void InZone_FlipOnNextGotoTakesTheOtherSide()
    {
        var mount = NewMount();
        SetPosition(mount, 10, 60);
        mount.FlipOnNextGoto = true;

        Assert.NotNull(mount.GetAlternatePosition([10, 60]));
    }

    [Fact]
    public void InZone_TakesTheSideInsideHardwareLimits()
    {
        var mount = NewMount(axisLimitX: 95); // raw [-5, 185], so 190 is out of reach
        SetPosition(mount, 180, 120);

        Assert.Null(mount.GetAlternatePosition([10, 60]));

        mount.Settings.HardwareLimitsEnabled = false;
        Assert.NotNull(mount.GetAlternatePosition([10, 60]));
    }

    [Fact]
    public void OutsideZone_KeepsIndexSide()
    {
        var mount = NewMount();
        SetPosition(mount, 210, 90);
        mount.FlipOnNextGoto = true;

        Assert.Null(mount.GetAlternatePosition([40, 60]));
    }

    [Theory]
    [InlineData(50, 195, true)]
    [InlineData(50, 195.01, false)]
    [InlineData(50, -15, true)]
    [InlineData(50, -15.01, false)]
    [InlineData(-33, 195, true)]
    [InlineData(-33, 195.01, false)]
    [InlineData(-33, -15, true)]
    [InlineData(-33, -15.01, false)]
    public void SlewLimit_IsOuterEdgeOfFlipZone(double latitude, double rawX, bool allowed)
    {
        var mount = NewMount(latitude);
        // AxesAppToMount is its own inverse, so this target maps back to rawX
        var target = Axes.AxesAppToMount([rawX, 90], mount.Settings);

        Assert.Equal(allowed, mount.IsTargetWithinMeridianLimit(target, SlewType.SlewMoveAxis));
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(10, -1)]
    public void IsFlipRequired_MatchesGoToSelection(double haDegrees, int side)
    {
        var mount = NewMount();
        const double lst = 12;
        var raDec = new[] { lst - haDegrees / 15.0, 40.0 };
        // Park the mount at the far side position, so the shortest slew keeps it there
        var natural = Axes.RaDecToAxesXy(raDec, mount.Settings, lst);
        var target = side > 0 ? natural : Axes.GetAltAxisPosition(natural, mount.Settings);
        SetPosition(mount, target[0], target[1]);
        var sop = Axes.CalculateSideOfPier(target, mount.Settings);

        Assert.False(Axes.IsFlipRequired(raDec, mount.Settings, sop, lst, mount.GetAlternatePosition));

        mount.FlipOnNextGoto = true;
        Assert.True(Axes.IsFlipRequired(raDec, mount.Settings, sop, lst, mount.GetAlternatePosition));
    }
}
