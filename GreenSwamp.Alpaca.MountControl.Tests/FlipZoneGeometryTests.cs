using System.Text.Json;
using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class FlipZoneGeometryTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-fzg-" + Guid.NewGuid().ToString("N"));

    private static readonly FlipZoneGeometry Gem = new(AlignmentMode.GermanPolar, 90, 120, 15, 5, 5);
    private static readonly FlipZoneGeometry Polar = new(AlignmentMode.Polar, 0, 115, 15, 5, 5);
    private static readonly FlipZoneGeometry AltAz = new(AlignmentMode.AltAz, 0, 210, 15, 5, 5);

    public FlipZoneGeometryTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static FlipZoneGeometry For(AlignmentMode mode) => mode switch
    {
        AlignmentMode.GermanPolar => Gem,
        AlignmentMode.Polar => Polar,
        _ => AltAz,
    };

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, -15, 15)]
    [InlineData(AlignmentMode.GermanPolar, 165, 195)]
    [InlineData(AlignmentMode.Polar, -105, -75)]
    [InlineData(AlignmentMode.Polar, 75, 105)]
    [InlineData(AlignmentMode.AltAz, -195, -165)]
    [InlineData(AlignmentMode.AltAz, 165, 195)]
    public void FlipZone_IncludesEdges(AlignmentMode mode, double lower, double upper)
    {
        var zone = For(mode);

        Assert.True(zone.IsInFlipZone(lower));
        Assert.True(zone.IsInFlipZone(upper));
        Assert.False(zone.IsInFlipZone(lower - 0.01));
        Assert.False(zone.IsInFlipZone(upper + 0.01));
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, -20, 200)]
    [InlineData(AlignmentMode.Polar, -110, 110)]
    [InlineData(AlignmentMode.AltAz, -200, 200)]
    public void TriggerZone_IsAtBothEnds(AlignmentMode mode, double lower, double upper)
    {
        var zone = For(mode);

        Assert.True(zone.IsInTriggerZone(lower));
        Assert.True(zone.IsInTriggerZone(upper));
        Assert.False(zone.IsInTriggerZone(lower + 0.01));
        Assert.False(zone.IsInTriggerZone(upper - 0.01));
    }

    // The GEM trigger in raw degrees must agree with the app axis rule of LIMITS-DESIGN.md section 6.3
    [Theory]
    [InlineData(51, MountType.Simulator)]
    [InlineData(51, MountType.SkyWatcher)]
    [InlineData(-33, MountType.Simulator)]
    [InlineData(-33, MountType.SkyWatcher)]
    public void GemTriggerZone_IsTheSameInBothHemispheres(double latitude, MountType type)
    {
        var svc = new VersionedSettingsService(new ConfigurationBuilder().Build());
        var settings = new SkySettings(svc.BuildDeviceForMode(0, "FlipZoneTest", type, AlignmentMode.GermanPolar), svc)
        {
            AlignmentMode = AlignmentMode.GermanPolar,
            Mount = type,
            Latitude = latitude,
        };
        const double l = 20;

        for (var raw = -30.5; raw <= 210.5; raw += 1)
        {
            var app = Axes.AxesMountToApp([raw, 0], settings)[0];
            var expected = latitude < 0 ? app >= l || app <= -180 - l : app >= 180 + l || app <= -l;

            Assert.Equal(expected, Gem.IsInTriggerZone(raw));
        }
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, 30)]
    [InlineData(AlignmentMode.Polar, 25)]
    [InlineData(AlignmentMode.AltAz, 30)]
    public void HardwareRoom_IsTravelBeyondTheZoneCentre(AlignmentMode mode, double room)
    {
        var zone = For(mode);

        Assert.Equal(room, zone.HardwareRoom, 6);
        Assert.True(zone.ZoneFitsHardwareLimits);
        Assert.True(zone.TrackingLimitFitsHardwareLimits);
        Assert.False((zone with { FlipAngle = room + 1 }).ZoneFitsHardwareLimits);
        Assert.False((zone with { Margin = room }).TrackingLimitFitsHardwareLimits);
    }

    [Fact]
    public void Select_InsideZone_TakesShortestByLargerAxisMove()
    {
        double[] a = [10, 40];
        double[] b = [190, 140];

        // Axis 1 alone would choose a; the larger axis move chooses b
        Assert.Same(b, Gem.SelectSlewPosition(a, b, [95, 150], bIsCurrentSide: false));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Select_InsideZone_TieStaysOnCurrentSide(bool bIsCurrentSide)
    {
        double[] a = [10, 90];
        double[] b = [190, 90];

        var chosen = Gem.SelectSlewPosition(a, b, [100, 90], bIsCurrentSide);

        Assert.Same(bIsCurrentSide ? b : a, chosen);
    }

    [Theory]
    [InlineData(AlignmentMode.GermanPolar, -60, 120, 200)]
    [InlineData(AlignmentMode.Polar, -120, 60, -110)]
    [InlineData(AlignmentMode.AltAz, -200, 160, -200)]
    public void Select_OutsideZone_TakesIndexSideEvenWhenLonger(AlignmentMode mode, double other, double indexSide, double currentX)
    {
        double[] a = [other, 0];
        double[] b = [indexSide, 0];

        Assert.Same(b, For(mode).SelectSlewPosition(a, b, [currentX, 0], bIsCurrentSide: false));
        Assert.Same(b, For(mode).SelectSlewPosition(b, a, [currentX, 0], bIsCurrentSide: true));
    }

    [Theory]
    [InlineData("germanpolar-overrides.json")]
    [InlineData("polar-overrides.json")]
    [InlineData("altaz-overrides.json")]
    public void Template_TrackingLimitFitsHardwareLimits(string file)
    {
        using var doc = ReadJson("GreenSwamp.Alpaca.Settings", "Templates", file);

        AssertFits(doc.RootElement.GetProperty("Overrides"));
    }

    [Theory]
    [InlineData("GermanPolar")]
    [InlineData("Polar")]
    [InlineData("AltAz")]
    public void ServerDeviceTemplate_TrackingLimitFitsHardwareLimits(string mode)
    {
        using var doc = ReadJson("GreenSwamp.Alpaca.Server", "appsettings.json");

        AssertFits(doc.RootElement.GetProperty("DeviceTemplates").GetProperty(mode));
    }

    private static void AssertFits(JsonElement values)
    {
        double Value(string key) => values.GetProperty(key).GetDouble();
        var zone = new FlipZoneGeometry(
            Enum.Parse<AlignmentMode>(values.GetProperty("AlignmentMode").GetString()!),
            Value("AxisIndexX"), Value("AxisLimitX"), Value("HourAngleLimit"),
            Value("AxisTrackingLimit"), Value("AxisTrackingLimitMargin"));

        Assert.True(zone.FlipAngle > 0);
        Assert.True(zone.TrackingLimitFitsHardwareLimits, $"Room {zone.HardwareRoom} is too small: {zone}");
    }

    private static JsonDocument ReadJson(params string[] relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "GreenSwamp.Alpaca.Settings")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return JsonDocument.Parse(
            File.ReadAllText(Path.Combine([dir!.FullName, .. relativePath])),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    }
}
