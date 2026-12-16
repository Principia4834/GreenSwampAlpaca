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

/// <summary>
/// Where the right ascension worm is in its turn, as a fraction of a turn in [0, 1). Found from motor steps when
/// the mount gives them, which survive slews and stops as long as the clutch stays locked; otherwise from time,
/// which is right only while the mount tracks without a break.
/// </summary>
public sealed class WormPhaseTracker
{
    private readonly double _stepsPerCycle;
    private readonly long _zeroSteps;
    private readonly double _periodSeconds;
    private readonly long _startTimestamp;
    private readonly TimeProvider _time;

    private WormPhaseTracker(double stepsPerCycle, long zeroSteps, double periodSeconds, TimeProvider time)
    {
        (_stepsPerCycle, _zeroSteps, _periodSeconds, _time) = (stepsPerCycle, zeroSteps, periodSeconds, time);
        _startTimestamp = time.GetTimestamp();
    }

    /// <summary>Phase from steps: the primary way.</summary>
    /// <param name="stepsPerCycle">Motor steps in one turn of the worm.</param>
    /// <param name="zeroSteps">The step count at which the phase is zero.</param>
    public static WormPhaseTracker FromSteps(double stepsPerCycle, long zeroSteps)
    {
        if (!(stepsPerCycle > 0)) throw new ArgumentOutOfRangeException(nameof(stepsPerCycle), "Must be positive");
        return new WormPhaseTracker(stepsPerCycle, zeroSteps, 0, TimeProvider.System);
    }

    /// <summary>Phase from the time since now: the fallback.</summary>
    /// <param name="periodSeconds">Seconds the worm takes to turn once at the sidereal rate.</param>
    /// <param name="time">The clock.</param>
    public static WormPhaseTracker FromTime(double periodSeconds, TimeProvider? time = null)
    {
        if (!(periodSeconds > 0)) throw new ArgumentOutOfRangeException(nameof(periodSeconds), "Must be positive");
        return new WormPhaseTracker(0, 0, periodSeconds, time ?? TimeProvider.System);
    }

    /// <summary>Phase is found from steps.</summary>
    public bool UsesSteps => _stepsPerCycle > 0;

    /// <summary>The phase at a step count, in [0, 1).</summary>
    public double PhaseAtSteps(long steps) => Phase(steps, _zeroSteps, _stepsPerCycle);

    /// <summary>The phase now from the time, in [0, 1).</summary>
    public double PhaseNow() => Wrap(_time.GetElapsedTime(_startTimestamp).TotalSeconds / _periodSeconds);

    /// <summary>The worm phase of a step count, in [0, 1).</summary>
    /// <param name="steps">Motor steps.</param>
    /// <param name="zeroSteps">Steps at phase zero.</param>
    /// <param name="stepsPerCycle">Steps in a worm turn.</param>
    public static double Phase(long steps, long zeroSteps, double stepsPerCycle) =>
        Wrap((steps - zeroSteps) / stepsPerCycle);

    /// <summary>Worm turns, not wrapped: for laying samples out in order.</summary>
    public static double Cycles(long steps, long zeroSteps, double stepsPerCycle) =>
        (steps - zeroSteps) / stepsPerCycle;

    /// <summary>A number of turns brought into [0, 1).</summary>
    public static double Wrap(double cycles)
    {
        var phase = cycles - Math.Floor(cycles);
        // Rounding can give exactly 1 for a number just below a whole one.
        return phase >= 1 ? 0 : phase;
    }
}
