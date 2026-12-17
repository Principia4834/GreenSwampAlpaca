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

using System.IO.Ports;

namespace GreenSwamp.Alpaca.Shared;

/// <summary>
/// Cross-platform helper for enumerating available serial ports.
/// On Windows this delegates to <see cref="SerialPort.GetPortNames"/>.
/// On Linux/Raspberry Pi the same call works but also returns ttyS* and ttyUSB* devices,
/// so duplicate results are deduplicated and sorted for display.
/// </summary>
public static class SerialPortDiscovery
{
    /// <summary>
    /// Returns a sorted, deduplicated list of available serial port names on the current OS.
    /// Returns an empty array if enumeration fails (e.g., no serial subsystem present).
    /// </summary>
    public static string[] GetPortNames()
    {
        try
        {
            return [.. SerialPort.GetPortNames()
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)];
        }
        catch
        {
            return [];
        }
    }
}
