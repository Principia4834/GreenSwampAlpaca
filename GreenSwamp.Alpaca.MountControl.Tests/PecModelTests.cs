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

using System.Globalization;
using System.Text;
using GreenSwamp.Alpaca.MountControl.Pec;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>PEC fit, EQMOD file and JSON store, ported from GS.Mounts' PecTests.</summary>
public class PecModelTests : IDisposable
{
    private const double Period = 479;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "gs-pecmodel-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_folder, true); } catch { /* best effort */ }
    }

    // ±12" at the worm's own frequency, ±4" at twice it.
    private static double Curve(double phase)
    {
        var theta = 2 * Math.PI * phase;
        return 12 * Math.Sin(theta + 0.4) + 4 * Math.Sin(2 * theta - 1.1);
    }

    // Seeing of ±1.5", 0.05"/s of drift and an offset, a sample every two seconds.
    private static List<PecSample> Captured(int cycles, int seed = 7)
    {
        var random = new Random(seed);
        var samples = new List<PecSample>();
        for (double t = 0; t < cycles * Period; t += 2)
        {
            var turns = 0.137 + t / Period;
            samples.Add(new PecSample(t, turns, Curve(turns) + 0.05 * t + 3 + (random.NextDouble() * 3 - 1.5)));
        }
        return samples;
    }

    private static PecModel Model(int cycles = 3, string name = "Night one") =>
        PecCurveFitter.ToModel(PecCurveFitter.Fit(Captured(cycles)), name, DateTime.UtcNow, "Test", Period, 51_200, 0, 1, cycles);

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void NoisyDriftingCapture_GivesBackTheCurve(int cycles)
    {
        var model = Model(cycles);

        Assert.InRange(model.Amplitude(1), 11.7, 12.3);
        Assert.InRange(model.Amplitude(2), 3.7, 4.3);
        Assert.True(model.Amplitude(3) < 0.3);
        Assert.InRange(model.DriftArcsecondsPerSecond, 0.048, 0.052);
        for (var i = 0; i < 360; i++) Assert.InRange(model.Error(i / 360.0) - Curve(i / 360.0), -0.5, 0.5);
    }

    [Fact]
    public void WildSample_IsLeftOut()
    {
        var samples = Captured(2);
        samples[50] = samples[50] with { ErrorArcseconds = 200 };

        var fit = PecCurveFitter.Fit(samples);

        Assert.Equal(1, fit.Rejected);
        Assert.True(fit.ResidualRmsArcseconds < 1.2);
    }

    [Fact]
    public void LessThanAWormTurn_IsRefused()
        => Assert.ThrowsAny<ArgumentException>(() => PecCurveFitter.Fit(Captured(1).Take(100).ToList()));

    [Fact]
    public void Slope_IsTheDerivativeOfTheCurve()
    {
        var model = Model();
        const double h = 1e-6;
        for (var i = 0; i < 36; i++)
        {
            var p = i / 36.0;
            var numeric = (model.Error(p + h) - model.Error(p - h)) / (2 * h) / (2 * Math.PI);
            Assert.InRange(model.Slope(p) - numeric, -1e-3, 1e-3);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(25_600, 0.5)]
    [InlineData(51_200, 0)]
    [InlineData(-12_800, 0.75)]
    [InlineData(1_000_000 + 12_800, 0.25)]
    public void Phase_ComesFromSteps(long steps, double phase)
        => Assert.Equal(phase, WormPhaseTracker.Phase(steps, steps >= 1_000_000 ? 1_000_000 : 0, 51_200), 12);

    [Fact]
    public void Solver_Solves()
    {
        var x = LinearSolver.Solve(new double[,] { { 0, 2, 1 }, { 1, 1, 1 }, { 2, 1, 3 } }, [7, 6, 13]);

        Assert.Equal(1, x[0], 12);
        Assert.Equal(2, x[1], 12);
        Assert.Equal(3, x[2], 12);
    }

    [Fact]
    public void Model_GoesOutAndBackAsEqmodFile()
    {
        var model = Model();

        var text = EqmodPecFile.Write(model);
        var back = EqmodPecFile.Read(text, "Back", DateTime.UtcNow);

        Assert.Contains("!WormPeriod=479", text);
        Assert.Contains("!StepsPerWorm=51200", text);
        Assert.Equal(479, back.WormPeriodSeconds);
        Assert.Equal(51_200, back.StepsPerWormCycle);
        Assert.Equal(1, back.PhaseDirection);
        for (var i = 0; i < 36; i++) Assert.InRange(back.Error(i / 36.0) - model.Error(i / 36.0), -0.05, 0.05);
    }

    [Fact]
    public void EqmodFileAsPecPrepWritesIt_IsRead()
    {
        var text = new StringBuilder("# EQMOD HEQ5/6 V2.00w\n!WormPeriod=479\n!StepsPerWorm=51200\n# time - motor - smoothed PE\n");
        for (var t = 0; t < 479; t++)
        {
            var motor = (43_740 + (long)Math.Round(t * 51_200 / 479.0)) % 51_200;
            text.Append(FormattableString.Invariant($"{t} {motor} {5 * Math.Sin(2 * Math.PI * motor / 51_200.0):0.0000}\n"));
        }

        var model = EqmodPecFile.Read(text.ToString(), "PECPrep", DateTime.UtcNow);

        Assert.InRange(model.Amplitude(1), 4.95, 5.05);
        Assert.InRange(model.Error(0.25), 4.95, 5.05);
    }

    [Fact]
    public void EqmodFileWithTooFewLines_IsRefusedNotCrashedOn()
    {
        const string keys = "!WormPeriod=20\n!StepsPerWorm=51200\n";
        Assert.Throws<FormatException>(() => EqmodPecFile.Read(keys, "x", DateTime.UtcNow));
        Assert.Throws<FormatException>(() => EqmodPecFile.Read(keys + "0 0 0\n1 2560 1\n", "x", DateTime.UtcNow));
        Assert.Throws<FormatException>(() => EqmodPecFile.Read("0 1 2\n1 2 3\n", "x", DateTime.UtcNow));
    }

    [Fact]
    public void Store_SaveGetListDelete()
    {
        var store = new PecModelStore(_folder);
        Assert.Empty(store.Names());

        store.Save(Model(name: "Night one"));
        store.Save(Model(name: "Night two"));

        Assert.Equal(["Night one", "Night two"], store.Names());
        var loaded = store.Get("Night one")!;
        Assert.Equal(Period, loaded.WormPeriodSeconds);
        Assert.InRange(loaded.Amplitude(1), 11.7, 12.3);
        Assert.True(store.Delete("Night one"));
        Assert.False(store.Delete("Night one"));
        Assert.Equal(["Night two"], store.Names());
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
    }

    [Fact]
    public void Store_JsonExportImportRoundTrip_NamesUniquelyAndMarksImported()
    {
        var store = new PecModelStore(_folder);
        store.Save(Model());

        var (file, json) = store.Export("Night one", eqmod: false);
        var name = store.Import(json, file);

        Assert.Equal("Night one", file[..^5]);
        Assert.Equal("Night one 2", name);
        Assert.Equal(PecModelStore.ImportedLineage, store.Get(name)!.Lineage);
    }

    [Fact]
    public void Store_EqmodExportImportRoundTrip()
    {
        var store = new PecModelStore(_folder);
        var model = Model();
        store.Save(model);

        var (file, text) = store.Export("Night one", eqmod: true);
        var name = store.Import(text, file);

        Assert.EndsWith(".txt", file);
        Assert.Equal("Night one 2", name);
        Assert.InRange(store.Get(name)!.Error(0.3) - model.Error(0.3), -0.1, 0.1);
    }

    [Fact]
    public void Store_Import_RefusesGarbage()
    {
        var store = new PecModelStore(_folder);

        Assert.Throws<InvalidOperationException>(() => store.Import("not a pec file"));
        Assert.Throws<InvalidOperationException>(() => store.Import("{}"));
        Assert.Empty(store.Names());
    }

    [Theory]
    [InlineData("a/b\\c:d*e", "abcde")]
    [InlineData("  ..Night one.. ", "Night one")]
    public void Clean_KeepsOnlyFileSafeCharacters(string input, string expected)
        => Assert.Equal(expected, PecModelStore.Clean(input));

    [Fact]
    public void Clean_RefusesEmptyAndTruncatesLong()
    {
        Assert.Throws<ArgumentException>(() => PecModelStore.Clean("///"));
        Assert.Equal(80, PecModelStore.Clean(new string('x', 200)).Length);
        Assert.Equal("1", 1.ToString(CultureInfo.InvariantCulture));
    }
}
