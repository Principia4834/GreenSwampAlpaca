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
using System.Web;
using GreenSwamp.Alpaca.Server.Services;
using GreenSwamp.Alpaca.Server.Theme;
using Microsoft.AspNetCore.Components;

namespace GreenSwamp.Alpaca.Server.Components;

public partial class AxisRateBars
{
    private const double MinRate = 0.01;
    private const double MinExponent = -2;

    // Layout in viewBox units
    private const double ViewWidth = 200;
    private const double TrackLeft = 12;
    private const double TrackWidth = 176;
    private const double TrackHeight = 14;
    private const double RowPitch = 44;
    private const double FirstRowY = 4;
    private const double ViewHeight = 100;

    /// <summary>Current axis rates as a multiple of sidereal (index 0 = axis 1, 1 = axis 2). Magnitudes.</summary>
    [Parameter] public double[] Rates { get; set; } = [0, 0];

    /// <summary>Maximum axis slew rate in degrees per second; sets the top of the scale.</summary>
    [Parameter] public double MaxSlewRateDegPerSec { get; set; } = 3.5;

    /// <summary>Component width in px at 100% zoom (rendered as rem so it scales with the root zoom).</summary>
    [Parameter] public int Width { get; set; } = 200;

    private string WidthRem => $"{(Width / GsZoom.BaseFontSizePx).ToString("0.####", CultureInfo.InvariantCulture)}rem";

    // Exponent of the first decade strictly greater than the maximum rate (as × sidereal).
    private double TopExponent
    {
        get
        {
            var maxSidereal = MaxSlewRateDegPerSec * 3600.0 / AxisRateCalculator.SiderealArcSecPerSec;
            if (double.IsNaN(maxSidereal) || double.IsInfinity(maxSidereal) || maxSidereal <= MinRate)
                return MinExponent + 1;
            return Math.Floor(Math.Log10(maxSidereal)) + 1;
        }
    }

    private static string AxisColor(int axis) => axis == 0 ? AxisColors.Axis1 : AxisColors.Axis2;

    private double RateAt(int axis) =>
        Rates is { Length: > 1 } && !double.IsNaN(Rates[axis]) ? Math.Abs(Rates[axis]) : 0;

    // Fraction (0..1) of the track for a rate on the log scale.
    private double Fraction(double rate, double topExp) =>
        Math.Clamp((Math.Log10(rate) - MinExponent) / (topExp - MinExponent), 0, 1);

    private static string Readout(double rate)
    {
        if (rate < MinRate) return "0";
        var format = rate >= 100 ? "F0" : rate >= 10 ? "F1" : "F2";
        return rate.ToString(format, CultureInfo.CurrentCulture) + "×";
    }

    private static string TickLabel(double exponent) =>
        Math.Pow(10, exponent).ToString("0.##", CultureInfo.CurrentCulture);

    // Blazor's Razor parser treats <text> as a directive keyword, so SVG text
    // elements with attributes must be emitted as raw markup from a code-behind method.
    private static MarkupString SvgText(double x, double y, string content,
        string anchor = "middle", string fontSize = "12", string fontWeight = "normal",
        string fontFamily = "sans-serif", string fill = "var(--mud-palette-text-primary)")
    {
        var html = "<text"
                 + $" x=\"{F(x)}\" y=\"{F(y)}\""
                 + $" text-anchor=\"{anchor}\" dominant-baseline=\"middle\""
                 + $" font-size=\"{fontSize}\" font-weight=\"{fontWeight}\" font-family=\"{fontFamily}\""
                 + $" fill=\"{fill}\">"
                 + HttpUtility.HtmlEncode(content)
                 + "</" + "text>";
        return new MarkupString(html);
    }

    private static string F(double v) => v.ToString("F2", CultureInfo.InvariantCulture);
}
