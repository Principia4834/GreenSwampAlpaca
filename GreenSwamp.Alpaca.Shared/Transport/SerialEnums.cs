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

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace GreenSwamp.Alpaca.Shared.Transport
{
    public enum SerialSpeed
    {
        ps300 = 300, // 0x0000012C
        ps1200 = 1200, // 0x000004B0
        ps2400 = 2400, // 0x00000960
        ps4800 = 4800, // 0x000012C0
        ps9600 = 9600, // 0x00002580
        ps14400 = 14400, // 0x00003840
        ps19200 = 19200, // 0x00004B00
        ps28800 = 28800, // 0x00007080
        ps38400 = 38400, // 0x00009600
        ps57600 = 57600, // 0x0000E100
        ps115200 = 115200, // 0x0001C200
        ps230400 = 230400, // 0x00038400
    }

}
