/* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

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
namespace GreenSwamp.Alpaca.MountControl.Pec;

/// <summary>Where playback stands, for the page.</summary>
/// <param name="Running">Playback is on.</param>
/// <param name="Active">Correcting now: on, tracking and not slewing.</param>
/// <param name="Phase">Worm phase now, in [0, 1), or null before the first look.</param>
/// <param name="CorrectionArcsecondsPerSecond">What is being added to tracking now.</param>
/// <param name="Cycles">Whole worm turns played since playback started.</param>
/// <param name="Problem">Why playback could not look at the mount the last time, or null.</param>
public readonly record struct PecPlaybackState(
    bool Running, bool Active, double? Phase, double CorrectionArcsecondsPerSecond, long Cycles, string? Problem);

/// <summary>
/// Plays a periodic error curve back: every few hundred milliseconds it finds the worm phase from the motor steps,
/// works out dE/dt there, and asks the mount to track that much slower, so that the error is taken out as it comes.
/// Stands aside, with no correction, while the mount slews or does not track, and comes back in gently afterwards.
/// </summary>
public sealed class PecPlaybackController : IAsyncDisposable
{
    /// <summary>The largest correction sent, arcseconds a second: a tenth of the sidereal rate, far more than any worm needs.</summary>
    public const double MaximumPecRate = 1.5;

    /// <summary>How often it looks.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    /// <summary>A change smaller than this, arcseconds a second, is not sent.</summary>
    public const double MinimumChange = 0.002;

    /// <summary>Seconds over which the correction is brought back after a slew or a pause in tracking.</summary>
    public const double RampSeconds = 5;

    private readonly IPecMount _mount;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private PecModel _model;
    private double _gain = 1;
    private double _shiftDegrees;
    private CancellationTokenSource? _stop;
    private Task _loop = Task.CompletedTask;
    private PecPlaybackState _state;
    private double _sent;
    private long? _resumedAt;
    private double? _lastPhase;
    private long _cycles;
    private long _startTimestamp;

    /// <summary>Plays a model on a mount.</summary>
    public PecPlaybackController(IPecMount mount, PecModel model, TimeProvider? time = null)
    {
        _mount = mount;
        _model = Checked(model);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>The curve played. Changing it takes effect at the next look.</summary>
    public PecModel Model
    {
        get { lock (_gate) return _model; }
        set { lock (_gate) _model = Checked(value); }
    }

    /// <summary>How much of the curve to correct, 0 to 1.2; 1 is all of it.</summary>
    public double Gain
    {
        get { lock (_gate) return _gain; }
        set
        {
            if (!double.IsFinite(value) || value is < 0 or > 1.2)
                throw new ArgumentOutOfRangeException(nameof(Gain), value, "Gain is from 0 to 1.2");
            lock (_gate) _gain = value;
        }
    }

    /// <summary>
    /// Moves the curve along the worm, degrees of phase, -180 to 180: positive plays it earlier. For lining it up by
    /// eye against a guide graph.
    /// </summary>
    public double PhaseShiftDegrees
    {
        get { lock (_gate) return _shiftDegrees; }
        set
        {
            if (!double.IsFinite(value) || value is < -180 or > 180)
                throw new ArgumentOutOfRangeException(nameof(PhaseShiftDegrees), value, "-180 to 180 degrees");
            lock (_gate) _shiftDegrees = value;
        }
    }

    /// <summary>Where playback stands.</summary>
    public PecPlaybackState State
    {
        get { lock (_gate) return _state; }
    }

    /// <summary>Starts playing. Already playing, nothing changes.</summary>
    public void Start()
    {
        lock (_gate)
        {
            if (_stop is not null) return;
            _stop = new CancellationTokenSource();
            (_cycles, _lastPhase, _resumedAt, _sent) = (0, null, null, 0);
            _startTimestamp = _time.GetTimestamp();
            _state = new PecPlaybackState(true, false, null, 0, 0, null);
            var token = _stop.Token;
            _loop = Task.Run(() => Run(token), CancellationToken.None);
        }
    }

    /// <summary>Stops playing and takes the correction away.</summary>
    public async Task StopAsync()
    {
        CancellationTokenSource? stop;
        Task loop;
        lock (_gate)
        {
            (stop, _stop) = (_stop, null);
            loop = _loop;
        }
        if (stop is null) return;
        stop.Cancel();
        try
        {
            await loop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }
        stop.Dispose();
        Zero();
        lock (_gate) _state = _state with { Running = false, Active = false, CorrectionArcsecondsPerSecond = 0 };
    }

    /// <summary>Stops, taking the correction away.</summary>
    public async ValueTask DisposeAsync() => await StopAsync().ConfigureAwait(false);

    /// <summary>One look: for tests, and called by the loop.</summary>
    public void Step()
    {
        PecModel model;
        double gain, shift;
        lock (_gate) (model, gain, shift) = (_model, _gain, _shiftDegrees);
        try
        {
            var phase = model.StepsPerWormCycle > 0
                ? WormPhaseTracker.Phase(_mount.GetRaMotorSteps(), model.ZeroPhaseSteps, model.StepsPerWormCycle)
                : WormPhaseTracker.Wrap(_time.GetElapsedTime(_startTimestamp).TotalSeconds / model.WormPeriodSeconds);
            CountCycles(phase, model.PhaseDirection);
            if (!_mount.IsTracking || _mount.IsSlewing)
            {
                _resumedAt = null;
                // A slew sets its own rates; nothing is sent while it runs, and none is owed afterwards.
                if (_sent != 0) Send(0);
                Publish(false, phase, null);
                return;
            }
            _resumedAt ??= _time.GetTimestamp();
            var ramp = Math.Clamp(_time.GetElapsedTime(_resumedAt.Value).TotalSeconds / RampSeconds, 0, 1);
            // Aimed half a look ahead, as the rate sent holds until the next.
            var lead = Interval.TotalSeconds / 2 / model.WormPeriodSeconds * model.PhaseDirection;
            // Held to the most the pointing layer takes: a quick worm or a high gain asks for more at the curve's steepest,
            // and a rate refused would stop the whole correction rather than trim its peaks.
            var correction = Math.Clamp(-gain * ramp * model.Rate(phase + lead + shift / 360),
                -MaximumPecRate, MaximumPecRate);
            if (Math.Abs(correction - _sent) >= MinimumChange || (correction == 0 && _sent != 0)) Send(correction);
            Publish(true, phase, null);
        }
        catch (Exception e)
        {
            Publish(false, null, e.Message);
        }
    }

    private void CountCycles(double phase, int direction)
    {
        if (_lastPhase is { } last)
        {
            var moved = phase - last;
            // A wrap is a jump of most of a turn in the direction against tracking.
            if (direction > 0 && moved < -0.5) _cycles++;
            else if (direction < 0 && moved > 0.5) _cycles++;
        }
        _lastPhase = phase;
    }

    private void Send(double correction)
    {
        _mount.SetRaRateOffsetArcsecPerSec(correction);
        _sent = correction;
    }

    private void Zero()
    {
        try
        {
            _mount.SetRaRateOffsetArcsecPerSec(0);
        }
        catch
        {
            // The mount may be gone; tracking without a correction is the safe state anyway.
        }
        _sent = 0;
    }

    private void Publish(bool active, double? phase, string? problem)
    {
        lock (_gate)
            _state = new PecPlaybackState(_stop is not null, active, phase ?? _state.Phase, _sent, _cycles, problem);
    }

    private async Task Run(CancellationToken token)
    {
        using var timer = new PeriodicTimer(Interval, _time);
        Step();
        while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false)) Step();
    }

    private static PecModel Checked(PecModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (!(model.WormPeriodSeconds > 0)) throw new ArgumentException("The model has no worm period");
        if (model.Harmonics == 0) throw new ArgumentException("The model has no curve");
        return model;
    }
}
