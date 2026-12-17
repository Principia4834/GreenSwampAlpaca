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

namespace GreenSwamp.Alpaca.Server.Theme;

/// <summary>
/// Status colours (Success, Warning, Error, Info) before the contrast guard is applied.
/// </summary>
public sealed record GsStatusColours(string Success, string Warning, string Error, string Info)
{
    public static readonly GsStatusColours Standard = new("#66bb6a", "#ffa726", "#f44336", "#42a5f5");

    // Night theme: red family only. States are told apart by brightness and glyph, never by hue.
    public static readonly GsStatusColours Red = new("#ff0000", "#e00000", "#ff0000", "#cc0000");
}

/// <summary>
/// Dimming range for a theme that offers a brightness slider. Levels are percentages; 100 is undimmed.
/// Dimming multiplies the screen by a red overlay, so the minimum is chosen for legibility, not for WCAG contrast.
/// </summary>
public sealed record GsDimming(int Min = 40, int Default = 80, int Max = 100, int Step = 5)
{
    /// <summary>Clamps to the range and snaps to the nearest step.</summary>
    public int Normalize(int level)
    {
        var clamped = Math.Clamp(level, Min, Max);
        var snapped = (int)Math.Round((clamped - Min) / (double)Step) * Step + Min;
        return Math.Clamp(snapped, Min, Max);
    }

    /// <summary>The red-only multiply colour for a level, as an <c>r,g,b</c> triple.</summary>
    public static string OverlayRgb(int level) => $"{(int)Math.Round(255 * level / 100.0)},0,0";
}

/// <summary>
/// One selectable theme: a Theme Colour, its surfaces and the knobs the palette builder needs.
/// </summary>
/// <param name="Id">Stable identifier persisted in browser storage.</param>
/// <param name="NameKey">Localisation key for the display name.</param>
/// <param name="ThemeColour">Seed colour from which Primary (control) and Tertiary (accent) are derived.</param>
/// <param name="Surfaces">Background surfaces and text colours.</param>
/// <param name="ControlSaturation">Fraction of the seed saturation kept for the control colour.</param>
/// <param name="ControlContrast">Minimum contrast of the control colour against every surface.</param>
/// <param name="Monochrome">True for single-hue themes: contrast text is black and no palette slot may leave the hue.</param>
/// <param name="Status">Status colours; null uses <see cref="GsStatusColours.Standard"/>.</param>
/// <param name="Dimming">Brightness slider range; null means the theme cannot be dimmed.</param>
public sealed record GsThemeDefinition(
    string Id,
    string NameKey,
    string ThemeColour,
    GsSurfaces Surfaces,
    double ControlSaturation = 0.65,
    double ControlContrast = 3.0,
    bool Monochrome = false,
    GsStatusColours? Status = null,
    GsDimming? Dimming = null)
{
    public bool IsDark => Surfaces.IsDark;
}

/// <summary>A selectable colour and its light and dark palette definitions.</summary>
public sealed record GsThemeColour(string Id, string NameKey, GsThemeDefinition Light, GsThemeDefinition Dark);

/// <summary>The four background surfaces a tint replaces. Text colours stay those of the base surfaces.</summary>
public sealed record GsTint(string Background, string Surface, string BackgroundGray, string Appbar);

/// <summary>
/// A selectable background, chosen independently of the Theme Colour. A null tint keeps the neutral grey surfaces.
/// </summary>
public sealed record GsBackground(string Id, string NameKey, GsTint? Dark, GsTint? Light);

/// <summary>One Theme Colour on one background, in both appearance modes.</summary>
public sealed record GsThemeVariant(string Colour, string Background, GsThemeDefinition Light, GsThemeDefinition Dark);

/// <summary>
/// The themes offered to the user. The first entry is the default for a browser with no stored preference.
/// </summary>
public static class GsThemeCatalog
{
    // Astronomical red-light theme. Pure red hue throughout; control colour reaches 4.5:1 so black text on it passes.
    public static readonly GsThemeDefinition NightRed = new(
        Id: "night-red",
        NameKey: "Theme_RedLight",
        ThemeColour: "#ff0000",
        Surfaces: GsSurfaces.NightRed,
        ControlSaturation: 1.0,
        ControlContrast: 4.6,
        Monochrome: true,
        Status: GsStatusColours.Red,
        Dimming: new GsDimming());

    public const string Green = "green";
    public const string Ocean = "ocean";
    public const string Forest = "forest";
    public const string Steel = "steel";
    public const string Nebula = "nebula";
    public const string Copper = "copper";
    public const string Amber = "amber";
    public const string Aqua = "aqua";
    public const string Red = "red";
    public const string Light = "light";
    public const string Dark = "dark";
    public const string System = "system";

    private static GsThemeColour CreateColour(string id, string nameKey, string seed) => new(
        id, nameKey,
        new GsThemeDefinition($"light-{id}", nameKey, seed, GsSurfaces.Light with { TextPrimary = "#000000" }, ControlContrast: 3.05),
        new GsThemeDefinition($"dark-{id}", nameKey, seed, GsSurfaces.Dark with { TextPrimary = "#ffffff" }, ControlContrast: 3.05));

    // Bright highlight themes. Seed is used as-is for the accent (about 10:1 amber, 7.7:1 aqua on the dark surfaces). Control colour is kept
    // bright: dark mode needs 7.5:1 so it stays near the seed; light mode needs 4.6:1 so fills carry readable text.
    private static GsThemeColour CreateBrightColour(string id, string nameKey, string seed) => new(
        id, nameKey,
        new GsThemeDefinition($"light-{id}", nameKey, seed, GsSurfaces.Light with { TextPrimary = "#000000" }, ControlSaturation: 1.0, ControlContrast: 4.6),
        new GsThemeDefinition($"dark-{id}", nameKey, seed, GsSurfaces.Dark with { TextPrimary = "#ffffff" }, ControlSaturation: 1.0, ControlContrast: 7.5));

    public static IReadOnlyDictionary<string, GsThemeColour> Colours { get; } =
        new Dictionary<string, GsThemeColour>(StringComparer.Ordinal)
        {
            [Green] = CreateColour(Green, "Theme_Green", "#4caf50"),
            [Forest] = CreateColour(Forest, "Theme_Forest", "#52745b"),
            [Ocean] = CreateColour(Ocean, "Theme_Ocean", "#009688"),
            [Steel] = CreateColour(Steel, "Theme_Steel", "#58768e"),
            [Nebula] = CreateColour(Nebula, "Theme_Nebula", "#746485"),
            [Copper] = CreateColour(Copper, "Theme_Copper", "#a16d4d"),
            [Amber] = CreateBrightColour(Amber, "Theme_Amber", "#f0c33c"),
            [Aqua] = CreateBrightColour(Aqua, "Theme_Aqua", "#1fd6a6"),
            [Red] = new(Red, "Theme_RedLight", NightRed, NightRed)
        };

    // Subtle tints: each surface keeps the luminance of the neutral grey it replaces, so text and accent contrast are unchanged
    // (the palette builder still checks every accent and control colour against the tinted surfaces).
    public const string Neutral = "neutral";
    public const string GreenTint = "green";
    public const string BlueTint = "blue";

    // Neutral first: it must win when a single-hue theme maps every background to the same id.
    // The other two are tints of the neutral grey surfaces, so they can be used with any Theme Colour.
    // GsTint values are background, surface, backgroundGray, appbar. Text colours are unchanged.
    public static IReadOnlyDictionary<string, GsBackground> Backgrounds { get; } =
        new Dictionary<string, GsBackground>(StringComparer.Ordinal)
        {
            [Neutral] = new(Neutral, "Bg_Neutral", null, null),
            [GreenTint] = new(GreenTint, "Bg_Green",
                Dark: new GsTint("#101512", "#19201c", "#252d28", "#0c110e"),
                Light: new GsTint("#f0f4f1", "#f7faf8", "#e7eee9", "#e7eee9")),
            [BlueTint] = new(BlueTint, "Bg_Blue",
                Dark: new GsTint("#101318", "#1a1f27", "#262d38", "#0c1016"),
                Light: new GsTint("#eff3f8", "#f6f9fc", "#e6ecf3", "#e6ecf3"))
        };

    private static GsThemeDefinition Tinted(GsThemeDefinition theme, GsBackground background)
    {
        var tint = theme.IsDark ? background.Dark : background.Light;
        if (tint is null || theme.Monochrome)
        {
            return theme;
        }

        return theme with
        {
            Id = $"{theme.Id}-{background.Id}",
            Surfaces = theme.Surfaces with
            {
                Background = tint.Background,
                Surface = tint.Surface,
                BackgroundGray = tint.BackgroundGray,
                Appbar = tint.Appbar
            }
        };
    }

    public static IReadOnlyList<GsThemeVariant> Variants { get; } = Colours.Values
        .SelectMany(colour => Backgrounds.Values.Select(background =>
            new GsThemeVariant(colour.Id, background.Id, Tinted(colour.Light, background), Tinted(colour.Dark, background))))
        .ToArray();

    public static IReadOnlyList<GsThemeDefinition> All { get; } = Variants
        .SelectMany(variant => new[] { variant.Dark, variant.Light }).Distinct().ToArray();

    private static readonly IReadOnlyDictionary<string, GsThemeVariant> VariantsByThemeId = Variants
        .SelectMany(variant => new[] { (variant.Dark.Id, Variant: variant), (variant.Light.Id, Variant: variant) })
        .DistinctBy(entry => entry.Id)
        .ToDictionary(entry => entry.Id, entry => entry.Variant, StringComparer.Ordinal);

    public static GsThemeDefinition Default => Colours[Green].Dark;

    /// <summary>Returns the theme with the given id, or the default when the id is missing or unknown.</summary>
    public static GsThemeDefinition Resolve(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal)) ?? Default;

    public static string ColourOf(GsThemeDefinition theme) => VariantsByThemeId[theme.Id].Colour;

    public static string BackgroundOf(GsThemeDefinition theme) => VariantsByThemeId[theme.Id].Background;

    public static GsThemeDefinition ForColour(string colour, bool isDark, string background = Neutral)
    {
        var entry = Variants.First(v => v.Colour == colour && v.Background == (Backgrounds.ContainsKey(background) ? background : Neutral));
        return isDark ? entry.Dark : entry.Light;
    }
}
