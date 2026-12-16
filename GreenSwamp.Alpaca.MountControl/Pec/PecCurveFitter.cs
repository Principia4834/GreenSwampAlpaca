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

/// <summary>What a fit found.</summary>
/// <param name="C0">Offset, arcseconds.</param>
/// <param name="A">Sine terms aₙ.</param>
/// <param name="B">Cosine terms bₙ.</param>
/// <param name="DriftArcsecondsPerSecond">Linear drift: polar misalignment and refraction.</param>
/// <param name="ResidualRmsArcseconds">What the curve and drift did not explain.</param>
/// <param name="Points">The samples kept, drift and offset taken out.</param>
/// <param name="Rejected">Samples left out as outliers.</param>
public sealed record PecFit(
    double C0, double[] A, double[] B, double DriftArcsecondsPerSecond, double ResidualRmsArcseconds,
    PecPoint[] Points, int Rejected);

/// <summary>
/// Fits the periodic error curve to captured samples by ordinary least squares.
/// Step A, the linear drift from polar misalignment, and step B, the harmonics of the worm, are found in one
/// solution of c0 + m·t + Σ [aₙ sin nθ + bₙ cos nθ]: drift taken out first would take part of the fundamental with it
/// when only one or two worm turns have been captured, which this does not.
/// </summary>
public static class PecCurveFitter
{
    /// <summary>A sample this many times the residual RMS from the curve is left out, and the fit made again.</summary>
    public const double OutlierSigma = 3.5;

    /// <summary>Fits the curve.</summary>
    /// <param name="samples">At least a worm turn of samples.</param>
    /// <param name="harmonics">Harmonics to fit, 1 to 10.</param>
    /// <exception cref="ArgumentException">Too few samples, or less than most of one worm turn.</exception>
    public static PecFit Fit(IReadOnlyList<PecSample> samples, int harmonics = PecModel.DefaultHarmonics)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (harmonics is < 1 or > 10) throw new ArgumentOutOfRangeException(nameof(harmonics), "1 to 10");
        var unknowns = 2 * harmonics + 2;
        if (samples.Count < unknowns * 3)
            throw new ArgumentException($"At least {unknowns * 3} samples are needed; there are {samples.Count}");
        var first = samples.Min(s => s.Cycles);
        var span = samples.Max(s => s.Cycles) - first;
        if (span < 0.9) throw new ArgumentException("The samples cover less than one worm turn");

        var kept = samples.Where(s => double.IsFinite(s.ErrorArcseconds) && double.IsFinite(s.Cycles)
                                      && double.IsFinite(s.Seconds)).ToList();
        var (x, rms) = Solve(kept, harmonics);
        // One pass of clipping: a star lost behind a cloud or a bad centroid is not periodic error.
        var limit = OutlierSigma * rms;
        var clipped = kept.Where(s => Math.Abs(Residual(s, x, harmonics)) <= limit).ToList();
        var rejected = kept.Count - clipped.Count;
        if (rejected > 0 && clipped.Count >= unknowns * 3) (x, rms) = Solve(clipped, harmonics);
        else clipped = kept;

        var a = new double[harmonics];
        var b = new double[harmonics];
        for (var n = 1; n <= harmonics; n++) (a[n - 1], b[n - 1]) = (x[2 * n], x[2 * n + 1]);
        var points = clipped
            .Select(s => new PecPoint(WormPhaseTracker.Wrap(s.Cycles), s.ErrorArcseconds - x[0] - x[1] * s.Seconds,
                (int)Math.Floor(Math.Abs(s.Cycles - first))))
            .ToArray();
        return new PecFit(x[0], a, b, x[1], rms, points, kept.Count - clipped.Count);
    }

    /// <summary>Makes a model of a fit.</summary>
    public static PecModel ToModel(PecFit fit, string name, DateTime createdUtc, string source, double periodSeconds,
        double stepsPerCycle, long zeroSteps, int direction, int cycles) => new()
    {
        Name = name, CreatedUtc = createdUtc, Source = source, WormPeriodSeconds = periodSeconds,
        StepsPerWormCycle = stepsPerCycle, ZeroPhaseSteps = zeroSteps, PhaseDirection = direction >= 0 ? 1 : -1,
        C0 = fit.C0, A = fit.A, B = fit.B, DriftArcsecondsPerSecond = fit.DriftArcsecondsPerSecond,
        ResidualRmsArcseconds = fit.ResidualRmsArcseconds, Cycles = cycles, Points = fit.Points
    };

    // Columns: 1, t, then sin θ, cos θ, sin 2θ, cos 2θ ...
    private static void Row(PecSample s, int harmonics, double[] row)
    {
        row[0] = 1;
        row[1] = s.Seconds;
        var theta = 2 * Math.PI * s.Cycles;
        for (var n = 1; n <= harmonics; n++)
        {
            row[2 * n] = Math.Sin(n * theta);
            row[2 * n + 1] = Math.Cos(n * theta);
        }
    }

    private static double Residual(PecSample s, double[] x, int harmonics)
    {
        var row = new double[x.Length];
        Row(s, harmonics, row);
        var model = 0.0;
        for (var k = 0; k < x.Length; k++) model += row[k] * x[k];
        return s.ErrorArcseconds - model;
    }

    private static (double[] X, double Rms) Solve(List<PecSample> samples, int harmonics)
    {
        var m = 2 * harmonics + 2;
        // Time is centred and scaled so that its column is of the size of the others.
        var t0 = samples.Average(s => s.Seconds);
        var scale = Math.Max(1, samples.Max(s => Math.Abs(s.Seconds - t0)));
        var scaled = samples.Select(s => s with { Seconds = (s.Seconds - t0) / scale }).ToList();
        var normal = new double[m, m];
        var right = new double[m];
        var row = new double[m];
        foreach (var s in scaled)
        {
            Row(s, harmonics, row);
            for (var i = 0; i < m; i++)
            {
                right[i] += row[i] * s.ErrorArcseconds;
                for (var j = i; j < m; j++) normal[i, j] += row[i] * row[j];
            }
        }
        for (var i = 0; i < m; i++)
            for (var j = 0; j < i; j++) normal[i, j] = normal[j, i];
        var x = LinearSolver.Solve(normal, right);
        var squares = scaled.Sum(s => Math.Pow(Residual(s, x, harmonics), 2));
        var rms = Math.Sqrt(squares / Math.Max(1, scaled.Count - m));
        // Back to seconds: the drift per second, and the offset at t = 0.
        var drift = x[1] / scale;
        x[0] -= drift * t0;
        x[1] = drift;
        return (x, rms);
    }
}
