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
using System.Globalization;
using System.Text;

namespace GreenSwamp.Alpaca.MountControl.Pec;

/// <summary>
/// EQMOD's PEC file, which PEMPro reads and writes on its EQMOD tab ("To File" and "From File") and PECPrep makes:
/// comment lines starting with #, the keys !WormPeriod= and !StepsPerWorm=, then one line a second of the worm's turn
/// giving the time, the motor's position within the worm and the periodic error in arcseconds.
/// </summary>
public static class EqmodPecFile
{
    /// <summary>The extension the files usually have.</summary>
    public const string Extension = ".txt";

    /// <summary>Writes a model as a PEC file.</summary>
    public static string Write(PecModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var period = (int)Math.Round(model.WormPeriodSeconds);
        var steps = (long)Math.Round(model.StepsPerWormCycle > 0 ? model.StepsPerWormCycle : 51_200);
        var text = new StringBuilder();
        text.Append("# GreenSwamp Alpaca ").Append(model.Name).Append('\n');
        text.Append("# Created ").Append(model.CreatedUtc.ToString("u", CultureInfo.InvariantCulture)).Append('\n');
        text.Append("!WormPeriod=").Append(period.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append("!StepsPerWorm=").Append(steps.ToString(CultureInfo.InvariantCulture)).Append('\n');
        text.Append("# time - motor - smoothed PE\n");
        for (var t = 0; t < period; t++)
        {
            // Time runs the way the worm turns while tracking; the motor column is its position within the worm.
            var phase = WormPhaseTracker.Wrap(model.PhaseDirection * (double)t / period);
            var motor = (long)Math.Round(phase * steps) % steps;
            text.Append(t.ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append(motor.ToString(CultureInfo.InvariantCulture)).Append(' ')
                .Append(model.Error(phase).ToString("0.0000", CultureInfo.InvariantCulture)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>Reads a PEC file, fitting the harmonics of a model to its curve.</summary>
    /// <param name="text">The file.</param>
    /// <param name="name">The model's name.</param>
    /// <param name="createdUtc">When it is taken in.</param>
    /// <param name="harmonics">Harmonics to fit.</param>
    /// <exception cref="FormatException">It is not a PEC file.</exception>
    public static PecModel Read(string text, string name, DateTime createdUtc,
        int harmonics = PecModel.DefaultHarmonics)
    {
        ArgumentNullException.ThrowIfNull(text);
        double period = 0, steps = 0;
        var rows = new List<(double Time, double Motor, double Error)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line[0] == '!')
            {
                var parts = line[1..].Split('=', 2);
                if (parts.Length == 2 && double.TryParse(parts[1].Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out var value))
                {
                    if (parts[0].Trim().Equals("WormPeriod", StringComparison.OrdinalIgnoreCase)) period = value;
                    else if (parts[0].Trim().Equals("StepsPerWorm", StringComparison.OrdinalIgnoreCase)) steps = value;
                }
                continue;
            }
            var fields = line.Split([' ', '\t', ','], StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length >= 3
                && double.TryParse(fields[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var time)
                && double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var motor)
                && double.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var error))
                rows.Add((time, motor, error));
        }
        if (!(period > 0) || !(steps > 0))
            throw new FormatException("A PEC file needs !WormPeriod= and !StepsPerWorm=");
        if (rows.Count == 0) throw new FormatException("The PEC file has too few lines");

        // The motor column wraps at the worm's turn: unwrapped, it gives the turns and their direction.
        var samples = new List<PecSample>(rows.Count);
        var cycles = rows[0].Motor / steps;
        samples.Add(new PecSample(rows[0].Time, cycles, rows[0].Error));
        for (var i = 1; i < rows.Count; i++)
        {
            var moved = (rows[i].Motor - rows[i - 1].Motor) / steps;
            moved -= Math.Round(moved);
            cycles += moved;
            samples.Add(new PecSample(rows[i].Time, cycles, rows[i].Error));
        }
        // A curve of exactly one turn is closed: a last point at the first's place makes sure it reaches round.
        var direction = Math.Sign(cycles - samples[0].Cycles);
        if (direction == 0) throw new FormatException("The PEC file's motor positions do not move");
        var span = Math.Abs(cycles - samples[0].Cycles);
        if (span < 0.9)
            samples.Add(new PecSample(samples[0].Seconds + period, samples[0].Cycles + direction, samples[0].ErrorArcseconds));
        // A quick worm writes a line a second, so few: the fit wants three samples to each unknown, and a file
        // that cannot hold the usual harmonics is fitted with as many as it can.
        harmonics = Math.Min(harmonics, samples.Count / 6 - 1);
        if (harmonics < 1) throw new FormatException("The PEC file has too few lines");
        var fit = PecCurveFitter.Fit(samples, harmonics);
        // The file holds a curve, not drift: what the fit called drift is rounding and is left out.
        return PecCurveFitter.ToModel(fit with { Points = [] }, name, createdUtc, "PEMPro/EQMOD", period, steps, 0,
            direction, 1);
    }

    /// <summary>The text looks like a PEC file.</summary>
    public static bool Looks(string text) =>
        text.Contains("!WormPeriod", StringComparison.OrdinalIgnoreCase)
        && text.Contains("!StepsPerWorm", StringComparison.OrdinalIgnoreCase);
}
