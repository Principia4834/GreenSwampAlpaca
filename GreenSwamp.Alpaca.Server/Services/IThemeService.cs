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

using GreenSwamp.Alpaca.Server.Theme;

namespace GreenSwamp.Alpaca.Server.Services;

/// <summary>
/// Holds the active theme for one browser circuit and persists the choice in browser local storage.
/// </summary>
public interface IThemeService
{
    /// <summary>The active theme. Dark Green until <see cref="InitializeAsync"/> has read the stored preference.</summary>
    GsThemeDefinition Current { get; }

    /// <summary>The selected light, dark, or system appearance mode.</summary>
    string Mode { get; }

    /// <summary>The selected theme colour.</summary>
    string Colour { get; }

    /// <summary>The selected background id (neutral, green or blue); chosen independently of the colour.</summary>
    string Background { get; }

    /// <summary>Raised after <see cref="Current"/> changes. May be raised on any thread; marshal to the renderer before use.</summary>
    event Action? Changed;

    /// <summary>Brightness percentage of the active theme; 100 when the theme cannot be dimmed.</summary>
    int NightLevel { get; }

    /// <summary>Zoom percentage chosen in this browser, or null to use the server default.</summary>
    int? ZoomPercent { get; }

    /// <summary>Raised after <see cref="NightLevel"/> or <see cref="ZoomPercent"/> changes. Does not imply a theme change.</summary>
    event Action? DisplayChanged;

    /// <summary>Reads the stored preference once. Call from <c>OnAfterRenderAsync(firstRender)</c>; storage is unavailable during prerendering.</summary>
    Task InitializeAsync();

    /// <summary>Applies a theme immediately, then stores it. Returns false when the id is unknown or storage failed.</summary>
    Task<bool> SetThemeAsync(string themeId);

    /// <summary>Sets the appearance mode and stores it in this browser.</summary>
    Task<bool> SetModeAsync(string mode);

    /// <summary>Sets the theme colour and stores it in this browser.</summary>
    Task<bool> SetColourAsync(string colour);

    /// <summary>Sets the background tint and stores it in this browser.</summary>
    Task<bool> SetBackgroundAsync(string background);

    /// <summary>Applies a brightness level at once and stores it shortly afterwards. Returns false when the active theme cannot be dimmed.</summary>
    Task<bool> SetNightLevelAsync(int level);

    /// <summary>Applies a zoom for this browser, or null for the server default, then stores it. Returns false when storage failed.</summary>
    Task<bool> SetZoomPercentAsync(int? percent);

    /// <summary>Returns to the default theme and removes the stored preference.</summary>
    Task<bool> ResetAsync();
}
