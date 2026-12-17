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

using System.Collections.Concurrent;
using MudBlazor;

namespace GreenSwamp.Alpaca.Server.Theme;

/// <summary>
/// GreenSwamp Alpaca — MudBlazor theme.
/// Typography and layout live here; the palette is derived by <see cref="GsThemeBuilder"/>
/// from a single Theme Colour and the background surfaces.
/// </summary>
public static class GsTheme
{
    // Apex cannot read CSS variables in every option, so chart chrome uses literal values from the same surfaces as the palette.
    public static string ChartBackground(GsThemeDefinition theme) => theme.Surfaces.Surface;
    public static string ChartText(GsThemeDefinition theme) => $"rgba({theme.Surfaces.TextRgb},0.87)";
    public static string ChartGrid(GsThemeDefinition theme) => $"rgba({theme.Surfaces.TextRgb},0.12)";

    private static readonly ConcurrentDictionary<string, MudTheme> Cache = new();

    /// <summary>Default theme (Dark Green). Used until the stored preference has been read.</summary>
    public static MudTheme Instance => Get(GsThemeCatalog.Default);

    /// <summary>Returns the cached MudTheme for a theme definition.</summary>
    public static MudTheme Get(GsThemeDefinition theme) => Cache.GetOrAdd(theme.Id, _ => Create(theme));

    private static MudTheme Create(GsThemeDefinition theme) => new()
    {
        PaletteLight = theme.IsDark ? new PaletteLight() : GsThemeBuilder.BuildLightPalette(theme),
        PaletteDark = theme.IsDark ? GsThemeBuilder.BuildDarkPalette(theme) : new PaletteDark(),

        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Roboto", "Helvetica Neue", "Arial", "sans-serif"],
                FontSize = "0.8125rem",
                FontWeight = "400",
                LineHeight = "1.43",
                LetterSpacing = "0.01em",
            },
            H1 = new H1Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            H2 = new H2Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            H3 = new H3Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            H4 = new H4Typography { FontSize = "1.5rem", FontWeight = "700", LineHeight = "1.4" },
            H5 = new H5Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            H6 = new H6Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            Subtitle1 = new Subtitle1Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            Subtitle2 = new Subtitle2Typography { FontSize = "0.8125rem", FontWeight = "700", LineHeight = "1.4" },
            Body1 = new Body1Typography { FontSize = "0.8125rem", LineHeight = "1.5" },
            Body2 = new Body2Typography { FontSize = "0.8125rem", LineHeight = "1.43" },
            Button = new ButtonTypography
            {
                FontSize = "0.8125rem",
                FontWeight = "500",
                TextTransform = "none",
                LetterSpacing = "0.06em",
            },
            Caption = new CaptionTypography { FontSize = "0.8125rem", LineHeight = "1.4" },
            Overline = new OverlineTypography
            {
                FontSize = "0.8125rem",
                FontWeight = "500",
                LineHeight = "2.66",
                LetterSpacing = "0.08333em",
                TextTransform = "none",
            },
        },

        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "0.625rem",
            DrawerWidthLeft  = "15.625rem",
            DrawerWidthRight = "15.625rem",
            AppbarHeight     = "3.5rem",
        }
    };
}
