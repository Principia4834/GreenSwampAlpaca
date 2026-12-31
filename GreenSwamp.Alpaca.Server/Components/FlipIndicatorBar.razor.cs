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
using GreenSwamp.Alpaca.Server.Theme;
using Microsoft.AspNetCore.Components;

namespace GreenSwamp.Alpaca.Server.Components;

public partial class FlipIndicatorBar
{
    // Layout in viewBox units
    private const double ViewWidth = 200;
    private const double ViewHeight = 56;
    private const double TrackLeft = 12;
    private const double TrackWidth = 176;
    private const double TrackY = 22;
    private const double TrackHeight = 14;
    private const double MarkerTop = 12;
    private const double WindowHalfSpan = 90;

    /// <summary>Axis 1 position in degrees (app axis, hemisphere-corrected).</summary>
    [Parameter] public double AxisAngle { get; set; }

    /// <summary>Alignment mode name. German polar and Polar show the full axis 1 travel; Alt/Az shows a ±90° window about 180°.</summary>
    [Parameter] public string? AlignmentMode { get; set; }

    /// <summary>Half-width of the flip range in degrees, either side of each flip position.</summary>
    [Parameter] public double FlipHalfRangeDeg { get; set; } = 15;

    /// <summary>German polar and Polar: tracking limit beyond the flip range, in degrees. Shown in amber at both ends of the travel.</summary>
    [Parameter] public double TrackingLimitDeg { get; set; }

    /// <summary>German polar only: southern hemisphere mirrors the axis 1 travel (-180 - L to +L).</summary>
    [Parameter] public bool SouthernHemisphere { get; set; }

    /// <summary>Alt/Az only: axis 1 index position in degrees (the AxisIndexX setting). The pier side changes as the axis crosses it.</summary>
    [Parameter] public double AxisIndexDeg { get; set; }

    /// <summary>Alt/Az only: axis 1 hardware limit either side of the index in degrees (the AxisLimitX setting). The flip zone is the part of the travel beyond 180° from the index, i.e. index + (360 - limit) to index + limit.</summary>
    [Parameter] public double AxisLimitDeg { get; set; }

    /// <summary>Component width in px at 100% zoom (rendered as rem so it scales with the root zoom).</summary>
    [Parameter] public int Width { get; set; } = 200;

    private string WidthRem => $"{(Width / GsZoom.BaseFontSizePx).ToString("0.####", CultureInfo.InvariantCulture)}rem";

    private bool HasAngle => !double.IsNaN(AxisAngle) && !double.IsInfinity(AxisAngle);

    private bool IsGem => string.Equals(AlignmentMode, "GermanPolar", StringComparison.OrdinalIgnoreCase);

    private bool IsAltAz => string.Equals(AlignmentMode, "AltAz", StringComparison.OrdinalIgnoreCase);

    private bool IsPolar => string.Equals(AlignmentMode, "Polar", StringComparison.OrdinalIgnoreCase);

    // Alt/Az: the flip zone is centred opposite the index and reaches AxisLimitDeg from it (none when the limit is 180° or less).
    private double FlipHalf => IsAltAz
        ? (double.IsNaN(AxisLimitDeg) ? 0 : Math.Max(0, Math.Abs(AxisLimitDeg) - 180))
        : (double.IsNaN(FlipHalfRangeDeg) ? 0 : Math.Abs(FlipHalfRangeDeg));

    private double TrackingLimit => double.IsNaN(TrackingLimitDeg) ? 0 : Math.Abs(TrackingLimitDeg);

    // GEM travel is -L..180+L (north) or -180-L..+L (south), L = flip + tracking limit.
    // It is folded about its midpoint, so the displayed range is the distance from the midpoint: 0..90+L.
    private double GemMid => SouthernHemisphere ? -90 : 90;

    private double GemFoldHalf => 90 + FlipHalf + TrackingLimit;

    private double PolarHalfSpan => 90 + FlipHalf + TrackingLimit;

    private double RangeMin => IsGem ? 0 : IsPolar ? -PolarHalfSpan : (IsAltAz ? 180 : 0) - WindowHalfSpan;

    private double RangeMax => IsGem ? GemFoldHalf : IsPolar ? PolarHalfSpan : (IsAltAz ? 180 : 0) + WindowHalfSpan;

    private double RangeMid => (RangeMin + RangeMax) / 2;

    // Flip positions (centres of the green zones)
    private double[] FlipCentres => IsGem
        ? [90]
        : IsPolar ? [-90, 90] : [IsAltAz ? AxisIndex + 180 : 0];

    private double AxisIndex => double.IsNaN(AxisIndexDeg) ? 0 : AxisIndexDeg;

    // Alt/Az pier side: Normal from the index up to 180° beyond it, through the pole for the rest of the turn.
    // The displayed span of the current side is drawn as a grey bar; it switches sides as the axis crosses the index.
    private bool ShowPierSide => IsAltAz && HasAngle;

    private (double Left, double Right) PierSideSpan => AxisAngle >= AxisIndex
        ? (Math.Max(RangeMin, AxisIndex), Math.Min(RangeMax, AxisIndex + 180))
        : (Math.Max(RangeMin, AxisIndex + 180), Math.Min(RangeMax, AxisIndex + 360));

    // Degree ticks: Polar marks the flip positions and index, Alt/Az the ends and centre; the folded GEM bar has no angular scale.
    private double[] TickValues => IsGem ? [] : IsPolar ? [-90, 0, 90] : [RangeMin, RangeMid, RangeMax];

    // Signed angle from the GEM midpoint, wrapped to -180..180
    private double GemDelta => ((AxisAngle - GemMid + 180) % 360 + 360) % 360 - 180;

    // Marker position. GEM: distance from the midpoint, pinned to the range. Others: wrapped about the midpoint, then pinned.
    private double MarkerPosition
    {
        get
        {
            if (IsGem) return Math.Min(Math.Abs(GemDelta), GemFoldHalf);
            var half = (RangeMax - RangeMin) / 2;
            var delta = ((AxisAngle - RangeMid + 180) % 360 + 360) % 360 - 180;
            return RangeMid + Math.Clamp(delta, -half, half);
        }
    }

    // Axis 1 near 0° (north) or near 0° (south) is hour angle 0h; the other half of the travel is 12h.
    private string LhaText => HasAngle
        ? Loc["FlipBar_Lha", (SouthernHemisphere ? GemDelta > 0 : GemDelta < 0) ? "00h" : "12h"].Value
        : string.Empty;

    private double X(double degrees) => TrackLeft + (degrees - RangeMin) / (RangeMax - RangeMin) * TrackWidth;

    private string Readout => HasAngle ? AxisAngle.ToString("F1", CultureInfo.CurrentCulture) + "°" : "—";

    private static string DegreeLabel(double degrees) => degrees.ToString("0", CultureInfo.CurrentCulture) + "°";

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
