using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Mount.Simulator;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class AltAzHandControllerTrackingTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-aahc-" + Guid.NewGuid().ToString("N"));
    private readonly MountQueueImplementation _queue = new();
    private readonly Mount _mount;

    public AltAzHandControllerTrackingTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);

        var svc = new VersionedSettingsService(new ConfigurationBuilder().Build());
        var device = svc.BuildDeviceForMode(0, "AltAzHcTest", MountType.Simulator, AlignmentMode.AltAz);
        var settings = new SkySettings(device, svc)
        {
            AlignmentMode = AlignmentMode.AltAz,
            Mount = MountType.Simulator,
            Latitude = 50,
            TrackingRate = DriveRate.Sidereal,
            SiderealRate = 15.0410671786691,
            // Long enough that no real timer tick occurs during a test
            AltAzTrackingUpdateInterval = 60000,
        };
        _mount = new Mount("device-0", settings);

        _queue.SetupCallbacks(
            (steps, sampleTimeUtc) => _mount.ReceiveSteps(steps, sampleTimeUtc),
            _ => { },
            _ => { });
        _queue.Start();
        typeof(Mount).GetProperty("SimQueue",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(_mount, _queue);
    }

    public void Dispose()
    {
        _mount.StopAltAzTrackingTimerInternal();
        _queue.Stop();
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private async Task ProcessAsync(params ITrackingCommand[] commands)
    {
        var processor = new TrackingCommandProcessor(_mount);
        foreach (var command in commands) processor.Post(command);
        processor.Start(CancellationToken.None);
        await processor.StopAsync();
    }

    [Fact]
    public async Task HandControllerPauseStopsPredictorUntilResume()
    {
        _mount.ApplyTracking(true);
        Assert.True(_mount.IsAltAzTrackingTimerRunning);

        // The tick stands for one already queued when the move started
        await ProcessAsync(new HcAltAzPauseCommand(), new TimerTickCommand());

        Assert.True(_mount.Tracking);
        Assert.False(_mount.IsAltAzTrackingTimerRunning);

        await ProcessAsync(new HcAltAzResumeCommand(5.0, 30.0));

        Assert.True(_mount.IsAltAzTrackingTimerRunning);
        Assert.Equal(5.0, _mount.SkyPredictor.Ra, 6);
        Assert.Equal(30.0, _mount.SkyPredictor.Dec, 6);
    }

    private TrackingCommandProcessor StartHandController()
    {
        _mount.Settings.HcMode = HcMode.Axes;
        // Normally read from the mount at connect; without them positions are NaN
        _mount._factorStep = [36000, 36000];
        _mount._stepsPerRevolution = [12960000, 12960000];
        _mount.SetSlewRates(4.0);
        _mount.ApplyTracking(true);
        var processor = new TrackingCommandProcessor(_mount);
        _mount._trackingProcessor = processor;
        processor.Start(CancellationToken.None);
        return processor;
    }

    [Fact]
    public async Task DiagonalReleaseLeavesOneResumeLoop()
    {
        var processor = StartHandController();
        _mount.HcMoves(SlewSpeed.One, SlewDirection.SlewNorthEast);

        _mount.HcMoves(SlewSpeed.One, SlewDirection.SlewNoneRa);
        var first = _mount.HcResumeTask!;
        _mount.HcMoves(SlewSpeed.One, SlewDirection.SlewNoneDec);
        var second = _mount.HcResumeTask!;

        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(10));
        await processor.StopAsync();

        Assert.NotSame(first, second);
        Assert.True(_mount.IsAltAzTrackingTimerRunning);
    }

    [Fact]
    public async Task NewMoveCancelsPendingResume()
    {
        var processor = StartHandController();
        _mount.HcMoves(SlewSpeed.One, SlewDirection.SlewUp);
        _mount.HcMoves(SlewSpeed.One, SlewDirection.SlewNoneDec);
        var pending = _mount.HcResumeTask!;

        _mount.HcMoves(SlewSpeed.One, SlewDirection.SlewUp);

        await pending.WaitAsync(TimeSpan.FromSeconds(10));
        await processor.StopAsync();

        Assert.False(_mount.IsAltAzTrackingTimerRunning);
    }

    [Fact]
    public async Task ResumeDoesNotRestoreTrackingSwitchedOffDuringMove()
    {
        _mount.ApplyTracking(true);
        await ProcessAsync(new HcAltAzPauseCommand(), new TrackingStateCommand(false));

        await ProcessAsync(new HcAltAzResumeCommand(5.0, 30.0));

        Assert.False(_mount.Tracking);
        Assert.False(_mount.IsAltAzTrackingTimerRunning);
        Assert.False(_mount.SkyPredictor.RaDecSet);
    }
}
