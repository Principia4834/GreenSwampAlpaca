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

/// <summary>One measured point of a capture.</summary>
/// <param name="Seconds">Seconds since the capture began.</param>
/// <param name="Cycles">Worm turns since phase zero, not wrapped: increasing or decreasing as the axis turns.</param>
/// <param name="ErrorArcseconds">
/// How far the right ascension axis was ahead of where tracking should have had it, in arcseconds: west positive.
/// </param>
public readonly record struct PecSample(double Seconds, double Cycles, double ErrorArcseconds);

/// <summary>A captured point as drawn: its phase, error with the drift taken out, and the worm turn it was in.</summary>
/// <param name="Phase">Worm phase in [0, 1).</param>
/// <param name="ErrorArcseconds">Error without drift or offset.</param>
/// <param name="Cycle">Worm turn of the capture, counted from 0.</param>
public readonly record struct PecPoint(double Phase, double ErrorArcseconds, int Cycle);

/// <summary>
/// A periodic error curve, E(θ) = c0 + Σ [aₙ sin nθ + bₙ cos nθ] for n = 1..N, θ the worm phase in radians, and
/// what is needed to find θ on the mount it was made on. Plain data, written as JSON.
/// </summary>
public sealed record PecModel
{
    /// <summary>The usual number of harmonics: 1× to 5× the worm's own frequency.</summary>
    public const int DefaultHarmonics = 5;

    /// <summary>Name, unique within the slot.</summary>
    public string Name { get; init; } = "";

    /// <summary>When the capture ended.</summary>
    public DateTime CreatedUtc { get; init; }

    /// <summary>Where the errors came from: PhdUnguided, PhdGuided or Simulator.</summary>
    public string Source { get; init; } = "";

    /// <summary>Seconds of one worm turn at the sidereal rate.</summary>
    public double WormPeriodSeconds { get; init; }

    /// <summary>Motor steps in one worm turn; zero if phase comes from time alone.</summary>
    public double StepsPerWormCycle { get; init; }

    /// <summary>Motor steps of the right ascension axis at phase zero.</summary>
    public long ZeroPhaseSteps { get; init; }

    /// <summary>
    /// What the step count it was made against counted from: a home sensor's place after an auto home, the run of
    /// parked sessions since a connection that was not parked, or "imported". Empty for a curve made before this was
    /// kept. The curve is in step with the worm while the slot's step count still counts from the same.
    /// </summary>
    public string Lineage { get; init; } = "";

    /// <summary>Which way the step count went while tracking: +1 or -1.</summary>
    public int PhaseDirection { get; init; } = 1;

    /// <summary>Offset c0, arcseconds.</summary>
    public double C0 { get; init; }

    /// <summary>Sine terms aₙ, arcseconds; index 0 is n = 1.</summary>
    public double[] A { get; init; } = [];

    /// <summary>Cosine terms bₙ, arcseconds; index 0 is n = 1.</summary>
    public double[] B { get; init; } = [];

    /// <summary>The linear drift found and taken out, arcseconds a second.</summary>
    public double DriftArcsecondsPerSecond { get; init; }

    /// <summary>Root mean square of what the curve did not explain, arcseconds.</summary>
    public double ResidualRmsArcseconds { get; init; }

    /// <summary>Worm turns captured.</summary>
    public int Cycles { get; init; }

    /// <summary>The captured points, for drawing.</summary>
    public PecPoint[] Points { get; init; } = [];

    /// <summary>Harmonics in the curve.</summary>
    public int Harmonics => Math.Min(A.Length, B.Length);

    /// <summary>The error at a phase, arcseconds, without c0 when <paramref name="withOffset"/> is false.</summary>
    /// <param name="phase">Worm phase in turns.</param>
    /// <param name="withOffset">Include c0.</param>
    public double Error(double phase, bool withOffset = false)
    {
        var theta = 2 * Math.PI * phase;
        var sum = withOffset ? C0 : 0;
        for (var n = 1; n <= Harmonics; n++)
            sum += A[n - 1] * Math.Sin(n * theta) + B[n - 1] * Math.Cos(n * theta);
        return sum;
    }

    /// <summary>dE/dθ at a phase: arcseconds a radian.</summary>
    /// <param name="phase">Worm phase in turns.</param>
    public double Slope(double phase)
    {
        var theta = 2 * Math.PI * phase;
        var sum = 0.0;
        for (var n = 1; n <= Harmonics; n++)
            sum += n * (A[n - 1] * Math.Cos(n * theta) - B[n - 1] * Math.Sin(n * theta));
        return sum;
    }

    /// <summary>dE/dt while tracking: arcseconds a second.</summary>
    /// <param name="phase">Worm phase in turns.</param>
    public double Rate(double phase) =>
        WormPeriodSeconds > 0 ? Slope(phase) * 2 * Math.PI * PhaseDirection / WormPeriodSeconds : 0;

    /// <summary>Highest less lowest point of the curve, arcseconds.</summary>
    public double PeakToPeak()
    {
        double low = double.MaxValue, high = double.MinValue;
        for (var i = 0; i < 720; i++)
        {
            var e = Error(i / 720.0);
            low = Math.Min(low, e);
            high = Math.Max(high, e);
        }
        return Harmonics == 0 ? 0 : high - low;
    }

    /// <summary>Amplitude of harmonic n, arcseconds.</summary>
    public double Amplitude(int n) => n >= 1 && n <= Harmonics ? Math.Sqrt(A[n - 1] * A[n - 1] + B[n - 1] * B[n - 1]) : 0;
}
