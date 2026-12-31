using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class PolarFlipZoneTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-pfz-" + Guid.NewGuid().ToString("N"));

    public PolarFlipZoneTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static Mount NewMount(double latitude = 50, PolarMode polarMode = PolarMode.Right)
    {
        var svc = new VersionedSettingsService(new ConfigurationBuilder().Build());
        var device = svc.BuildDeviceForMode(0, "PolarFlipTest", MountType.Simulator, AlignmentMode.Polar);
        var settings = new SkySettings(device, svc)
        {
            AlignmentMode = AlignmentMode.Polar,
            Mount = MountType.Simulator,
            Latitude = latitude,
            PolarMode = polarMode,
            HardwareLimitsEnabled = true,
            AxisIndexX = 0,
            AxisLimitX = 115,
            AxisLowerLimitY = -90,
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
    [InlineData(80, 60, false)]
    [InlineData(-90, 120, true)]
    public void InZone_TakesShortestSlew(double currentX, double currentY, bool expectAlternate)
    {
        var mount = NewMount();
        SetPosition(mount, currentX, currentY);

        var alt = mount.GetAlternatePosition([80, 60]);

        Assert.Equal(expectAlternate, alt != null);
    }

    [Theory]
    [InlineData(75, true)]
    [InlineData(74.99, false)]
    [InlineData(105, true)]
    [InlineData(105.01, false)]
    [InlineData(-75, true)]
    [InlineData(-105, true)]
    public void FlipZone_IsEitherSideOfSixAndEighteenHours(double rawX, bool inZone)
    {
        var mount = NewMount();

        Assert.Equal(inZone, mount.IsWithinFlipLimits([rawX, 60]));
    }

    [Theory]
    [InlineData(50, PolarMode.Right)]
    [InlineData(50, PolarMode.Left)]
    [InlineData(-33, PolarMode.Right)]
    [InlineData(-33, PolarMode.Left)]
    public void OutsideZone_TakesIndexSideWhereverTheMountIs(double latitude, PolarMode polarMode)
    {
        var mount = NewMount(latitude, polarMode);
        SetPosition(mount, 100, 120);
        mount.FlipOnNextGoto = true;

        Assert.Null(mount.GetAlternatePosition([30, 60]));
        Assert.Equal([30.0, 120.0], mount.GetAlternatePosition([-150, 60])!);
        Assert.Equal([-30.0, 120.0], mount.GetAlternatePosition([150, 60])!);
    }

    [Theory]
    [InlineData(50, 105, true)]
    [InlineData(50, 105.01, false)]
    [InlineData(50, -105, true)]
    [InlineData(50, -105.01, false)]
    [InlineData(-33, 105, true)]
    [InlineData(-33, -105.01, false)]
    public void SlewLimit_IsOuterEdgeOfFlipZone(double latitude, double rawX, bool allowed)
    {
        var mount = NewMount(latitude);
        // AxesAppToMount is its own inverse, so this target maps back to rawX
        var target = Axes.AxesAppToMount([rawX, 60], mount.Settings);

        Assert.Equal(allowed, mount.IsTargetWithinMeridianLimit(target, SlewType.SlewMoveAxis));
    }

    [Theory]
    [InlineData(PolarMode.Right)]
    [InlineData(PolarMode.Left)]
    public void SetSideOfPier_BeyondAxis2Limit_ThrowsAndClearsFlip(PolarMode polarMode)
    {
        var mount = NewMount(50, polarMode);
        const double dec = 20; // the other side needs at least 90 - latitude
        var ra = mount.SiderealTime - 85 / 15.0;
        typeof(Mount).GetProperty(nameof(Mount.RightAscensionXForm))!.SetValue(mount, ra);
        typeof(Mount).GetProperty(nameof(Mount.DeclinationXForm))!.SetValue(mount, dec);
        var current = Axes.RaDecToAxesXy([ra, dec], mount.Settings);
        SetPosition(mount, current[0], current[1]);

        var ex = Assert.Throws<InvalidOperationException>(() => mount.SetSideOfPier(PointingState.ThroughThePole));

        Assert.Contains("beyond the hardware limits", ex.Message);
        Assert.False(mount.FlipOnNextGoto);
    }

    [Theory]
    [InlineData(50, PolarMode.Right)]
    [InlineData(50, PolarMode.Left)]
    [InlineData(-33, PolarMode.Right)]
    [InlineData(-33, PolarMode.Left)]
    public void IsFlipRequired_MatchesGoToSelection(double latitude, PolarMode polarMode)
    {
        var mount = NewMount(latitude, polarMode);
        const double lst = 12;
        var raDec = new[] { lst - 85 / 15.0, latitude < 0 ? -60.0 : 60.0 };
        var natural = Axes.RaDecToAxesXy(raDec, mount.Settings, lst);
        SetPosition(mount, natural[0], natural[1]);
        // Same frame as Mount.SideOfPier
        var sop = Axes.CalculateSideOfPier(Axes.AxesMountToApp(natural, mount.Settings), mount.Settings);

        Assert.False(Axes.IsFlipRequired(raDec, mount.Settings, sop, lst, mount.GetAlternatePosition));

        mount.FlipOnNextGoto = true;
        Assert.True(Axes.IsFlipRequired(raDec, mount.Settings, sop, lst, mount.GetAlternatePosition));
    }
}
