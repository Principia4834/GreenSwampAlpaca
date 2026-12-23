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

namespace GreenSwamp.Alpaca.Mount.Simulator
{
    /// <summary>
    /// Provides configuration settings for the application's auto-home functionality.
    /// </summary>
    /// <remarks>This class contains static properties that define the default positions for the X and Y axes 
    /// during the auto-home operation. These settings can be used to configure or retrieve the  axis values as
    /// needed.</remarks>
    public static class Settings
    {
        public static double AutoHomeAxisX { get; set; }
        public static double AutoHomeAxisY { get; set; }
    }
}
