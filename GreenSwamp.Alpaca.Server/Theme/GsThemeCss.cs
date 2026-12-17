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
using System.Text.Json;

namespace GreenSwamp.Alpaca.Server.Theme;

/// <summary>
/// Head content that makes the stored theme visible before the Blazor circuit is connected.
/// Both strings are generated from <see cref="GsThemeCatalog"/> so the catalog stays the single source of truth.
/// </summary>
public static class GsThemeCss
{
    /// <summary>Local storage key that <c>ThemeService</c> writes; the boot script reads the same key.</summary>
    public const string StorageKey = "gs.theme.v1";

    /// <summary>Set on the root element once the real theme is on screen.</summary>
    public const string ReadyClass = "gs-theme-ready";

    /// <summary>Root element attribute that selects the active theme.</summary>
    public const string ThemeAttribute = "data-gs-theme";

    /// <summary>
    /// Inline script for the head. Reads the stored theme id, sets the root attribute and exposes
    /// <c>window.gsTheme</c> for live changes. A non-default theme keeps the body hidden until
    /// <c>gsTheme.ready()</c> runs, or for three seconds at most.
    /// </summary>
    public static string BootScript { get; } = BuildBootScript();

    /// <summary>
    /// Inline style for the head: page background, text colour and native colour scheme for each theme,
    /// plus the rule that hides the body until the theme is ready.
    /// </summary>
    public static string Critical { get; } = BuildCritical();

    private static string BuildBootScript()
    {
        var ids = string.Join(",", GsThemeCatalog.All.Select(t => $"\"{t.Id}\""));
        var dims = string.Join(",", GsThemeCatalog.All
            .Where(t => t.Dimming is not null)
            .Select(t => $"\"{t.Id}\":[{t.Dimming!.Min},{t.Dimming.Default},{t.Dimming.Max},{t.Dimming.Step}]"));
        var variants = JsonSerializer.Serialize(GsThemeCatalog.Variants
            .SelectMany(variant => new[] { variant.Light.Id, variant.Dark.Id }.Distinct()
                .Select(id => new { Id = id, variant.Light, variant.Dark }))
            .DistinctBy(entry => entry.Id)
            .ToDictionary(entry => entry.Id, entry => new { light = entry.Light.Id, dark = entry.Dark.Id }));
        var baseFontPx = (int)GsZoom.BaseFontSizePx;
        return $$"""
            (function () {
                var ids = [{{ids}}], def = "{{GsThemeCatalog.Default.Id}}", root = document.documentElement, id = def, lvl = null, zoom = null;
                var dim = {{{dims}}}, variants = {{variants}};
                var media = window.matchMedia("(prefers-color-scheme: dark)"), observer = null;
                function systemChanged(event) {
                    if (observer) observer.invokeMethodAsync("SystemDarkChanged", event.matches).catch(function (error) { console.error("Theme system preference update failed", error); });
                }
                try {
                    var raw = window.localStorage.getItem("{{StorageKey}}");
                    if (raw) {
                        var o = JSON.parse(raw), v = o && (o.ThemeId || o.themeId);
                        if (ids.indexOf(v) >= 0) id = v;
                        var mode = o.Mode || o.mode;
                        if (mode === "{{GsThemeCatalog.System}}") {
                            id = variants[id][media.matches ? "dark" : "light"];
                        }
                        lvl = o.NightLevel != null ? o.NightLevel : o.nightLevel;
                        zoom = o.ZoomPercent != null ? o.ZoomPercent : o.zoomPercent;
                    }
                } catch (e) { }
                function paintLevel() {
                    var d = dim[root.getAttribute("{{ThemeAttribute}}")];
                    if (!d) return;
                    var n = (lvl === null || lvl === undefined || !isFinite(Number(lvl))) ? d[1] : Number(lvl);
                    n = Math.min(d[2], Math.max(d[0], n));
                    root.style.setProperty("--gs-dim-rgb", Math.round(255 * n / 100) + ",0,0");
                }
                function paintZoom() {
                    var z = Number(zoom);
                    if (zoom === null || zoom === undefined || !isFinite(z)) root.style.removeProperty("font-size");
                    else root.style.fontSize = ({{baseFontPx}} * Math.min({{GsZoom.MaxZoomPercent}}, Math.max({{GsZoom.MinZoomPercent}}, z)) / 100) + "px";
                }
                root.setAttribute("{{ThemeAttribute}}", id);
                paintLevel();
                paintZoom();
                if (id === def) root.classList.add("{{ReadyClass}}");
                else setTimeout(function () { root.classList.add("{{ReadyClass}}"); }, 3000);
                window.gsTheme = {
                    apply: function (v) { if (ids.indexOf(v) >= 0) { root.setAttribute("{{ThemeAttribute}}", v); paintLevel(); } },
                    watchSystem: function (dotnet) { observer = dotnet; media.addEventListener("change", systemChanged); return media.matches; },
                    unwatchSystem: function () { media.removeEventListener("change", systemChanged); observer = null; },
                    setLevel: function (n) { lvl = n; paintLevel(); },
                    setZoom: function (p) { zoom = p; paintZoom(); },
                    ready: function () {
                        requestAnimationFrame(function () {
                            requestAnimationFrame(function () { root.classList.add("{{ReadyClass}}"); });
                        });
                    }
                };
            })();
            """;
    }

    private static string BuildCritical()
    {
        var css = new StringBuilder();
        css.Append($"html:not(.{ReadyClass}) body{{visibility:hidden}}\n");
        css.Append("#gs-dim{display:none}\n");

        foreach (var theme in GsThemeCatalog.All)
        {
            var s = theme.Surfaces;
            var selector = $"html[{ThemeAttribute}=\"{theme.Id}\"]";
            css.Append(CultureInfo.InvariantCulture, $"{selector}{{color-scheme:{(theme.IsDark ? "dark" : "light")};background-color:{s.Background};color:{s.TextPrimary}");

            if (theme.Monochrome)
            {
                // Hero photo, brand mark and hero text follow the single hue.
                css.Append(CultureInfo.InvariantCulture, $";--gs-brand-green:rgb({s.TextRgb});--gs-brand-green-rgb:{s.TextRgb};--gs-hero-text-rgb:{s.TextRgb}");
            }

            css.Append("}\n");

            if (theme.Dimming is { } dimming)
            {
                // Red multiply dims every pixel and removes any green or blue; it sits above MudBlazor's popovers and ignores input.
                css.Append(CultureInfo.InvariantCulture, $"{selector} #gs-dim{{display:block;position:fixed;inset:0;z-index:2147483647;pointer-events:none;mix-blend-mode:multiply;background-color:rgb(var(--gs-dim-rgb,{GsDimming.OverlayRgb(dimming.Default)}))}}\n");
            }

            if (theme.Monochrome)
            {
                // MudBlazor's default scrollbar thumb is a fixed light grey; keep it, the selection and the track in the hue.
                css.Append(CultureInfo.InvariantCulture, $"{selector} ::-webkit-scrollbar-thumb{{background-color:{s.TextSecondary}}}\n");
                css.Append(CultureInfo.InvariantCulture, $"{selector} ::-webkit-scrollbar-track{{background-color:{s.Background}}}\n");
                css.Append(CultureInfo.InvariantCulture, $"{selector} ::selection{{background-color:rgb({s.TextRgb});color:{s.Background}}}\n");
            }
        }

        return css.ToString();
    }
}
