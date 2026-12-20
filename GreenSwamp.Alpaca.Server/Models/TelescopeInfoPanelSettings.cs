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

namespace GreenSwamp.Alpaca.Server.Models;

/// <summary>Per-browser, per-telescope settings for the floating info panel on the 3D telescope view.</summary>
public sealed class TelescopeInfoPanelSettings
{
    /// <summary>When true the floating panel replaces the full-width position bar.</summary>
    public bool ShowPanelInsteadOfBar { get; set; }

    public bool ShowRa { get; set; } = true;
    public bool ShowDec { get; set; } = true;
    public bool ShowLha { get; set; } = true;
    public bool ShowAz { get; set; }
    public bool ShowAlt { get; set; }
    public bool ShowLst { get; set; }
    public bool ShowUtc { get; set; }
    public bool ShowLocalTime { get; set; }
    public bool ShowAxis1 { get; set; }
    public bool ShowAxis2 { get; set; }
    public bool ShowSteps1 { get; set; }
    public bool ShowSteps2 { get; set; }

    /// <summary>Panel offset in pixels from the top-left of the view area; null means the default corner.</summary>
    public double? X { get; set; }
    public double? Y { get; set; }

    public static string GetStorageKey(int deviceNumber)
        => $"greenswamp.ui.telescope-view.v1.device.{deviceNumber}.info-panel";

    public void Normalize()
    {
        if (X is { } x && (!double.IsFinite(x) || x < 0)) X = null;
        if (Y is { } y && (!double.IsFinite(y) || y < 0)) Y = null;
        if (X is null || Y is null) { X = null; Y = null; }
    }
}
