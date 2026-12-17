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

using GreenSwamp.Alpaca.MountControl.Pec;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>PEC playback, ported from GS.Mounts' PecTests.</summary>
public class PecPlaybackTests
{
    private const double Period = 479;

    private static double Curve(double phase)
    {
        var theta = 2 * Math.PI * phase;
        return 12 * Math.Sin(theta + 0.4) + 4 * Math.Sin(2 * theta - 1.1);
    }

    private static List<PecSample> Captured(int cycles)
    {
        var random = new Random(7);
        var samples = new List<PecSample>();
        for (double t = 0; t < cycles * Period; t += 2)
        {
            var turns = 0.137 + t / Period;
            samples.Add(new PecSample(t, turns, Curve(turns) + 0.05 * t + 3 + (random.NextDouble() * 3 - 1.5)));
        }
        return samples;
    }

    private static PecModel Model(int cycles) =>
        PecCurveFitter.ToModel(PecCurveFitter.Fit(Captured(cycles)), "t", DateTime.UtcNow, "Test", Period, 51_200, 0, 1, cycles);

    private sealed class ManualTime : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Interlocked.Read(ref _ticks);
        public void Advance(double seconds) => _ticks += (long)Math.Round(seconds * 1000);
    }

    private sealed class FakeMount : IPecMount
    {
        public long Steps { get; set; }
        public double Rate { get; private set; }
        public bool Slewing { get; set; }
        public double Limit { get; init; } = double.MaxValue;
        public long GetRaMotorSteps() => Steps;
        public void SetRaRateOffsetArcsecPerSec(double arcsecPerSec) =>
            Rate = Math.Abs(arcsecPerSec) > Limit ? throw new ArgumentOutOfRangeException(nameof(arcsecPerSec)) : arcsecPerSec;
        public bool IsTracking => true;
        public bool IsSlewing => Slewing;
    }

    [Fact]
    public void Playback_TakesTheErrorOut()
    {
        var time = new ManualTime();
        var mount = new FakeMount();
        var playback = new PecPlaybackController(mount, Model(3), time);
        double added = 0, worst = 0;
        for (double t = 0; t < 3 * Period; t += 0.25)
        {
            time.Advance(0.25);
            var turns = 0.137 + t / Period;
            mount.Steps = (long)Math.Round(turns * 51_200);
            playback.Step();
            added += mount.Rate * 0.25;
            if (t > PecPlaybackController.RampSeconds * 4) worst = Math.Max(worst, Math.Abs(Curve(turns) + added));
        }

        Assert.True(worst - Math.Abs(Curve(0.137)) < 2.5);
        Assert.Equal(3, playback.State.Cycles);
    }

    [Fact]
    public void Playback_HoldsAFastCurveToTheMostTheMountTakes()
    {
        const double fast = 20;
        var samples = new List<PecSample>();
        for (double t = 0; t < fast; t += 0.5)
            samples.Add(new PecSample(t, t / fast, 10 * Math.Sin(2 * Math.PI * t / fast)));
        var model = PecCurveFitter.ToModel(PecCurveFitter.Fit(samples), "t", DateTime.UtcNow, "Test", fast, 51_200, 0, 1, 1);
        var time = new ManualTime();
        var mount = new FakeMount { Limit = PecPlaybackController.MaximumPecRate };
        var playback = new PecPlaybackController(mount, model, time);
        double largest = 0;
        for (double t = 0; t < 2 * fast; t += 0.25)
        {
            time.Advance(0.25);
            mount.Steps = (long)Math.Round(t / fast * 51_200);
            playback.Step();
            Assert.Null(playback.State.Problem);
            largest = Math.Max(largest, Math.Abs(mount.Rate));
        }

        Assert.Equal(PecPlaybackController.MaximumPecRate, largest, 9);
    }

    [Fact]
    public void Playback_StandsAsideWhileSlewing()
    {
        var time = new ManualTime();
        var mount = new FakeMount { Steps = 12_800 };
        var playback = new PecPlaybackController(mount, Model(2), time);
        for (var i = 0; i < 40; i++)
        {
            time.Advance(0.25);
            playback.Step();
        }
        Assert.NotEqual(0, mount.Rate);

        mount.Slewing = true;
        playback.Step();

        Assert.Equal(0, mount.Rate);
        Assert.False(playback.State.Active);
    }

    [Fact]
    public async Task Stop_TakesTheCorrectionAway()
    {
        var mount = new FakeMount { Steps = 12_800 };
        var playback = new PecPlaybackController(mount, Model(2));
        playback.Start();
        await Task.Delay(300);
        await playback.StopAsync();

        Assert.Equal(0, mount.Rate);
        Assert.False(playback.State.Running);
    }

    [Fact]
    public void GainAndShift_AreKeptInRange()
    {
        var playback = new PecPlaybackController(new FakeMount(), Model(2));

        Assert.Throws<ArgumentOutOfRangeException>(() => playback.Gain = 1.3);
        Assert.Throws<ArgumentOutOfRangeException>(() => playback.PhaseShiftDegrees = 181);
    }
}
