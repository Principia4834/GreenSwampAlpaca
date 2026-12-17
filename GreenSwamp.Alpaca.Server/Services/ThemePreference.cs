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

namespace GreenSwamp.Alpaca.Server.Services;

/// <summary>
/// Display preferences chosen in this browser, persisted in browser local storage under <c>gs.theme.v1</c>.
/// Only ids and plain numbers are stored so the colours can evolve without invalidating saved preferences.
/// </summary>
public sealed class ThemePreference
{
    public int Version { get; set; } = 1;

    public string? ThemeId { get; set; }

    /// <summary>Light, dark, or system; null means the default mode.</summary>
    public string? Mode { get; set; }

    /// <summary>Brightness percentage for themes that support dimming; null means the theme default.</summary>
    public int? NightLevel { get; set; }

    /// <summary>Zoom percentage for this browser; null means the server default.</summary>
    public int? ZoomPercent { get; set; }
}
