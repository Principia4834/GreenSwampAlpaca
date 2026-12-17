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
using System.IO.Ports;

namespace GreenSwamp.Alpaca.Shared.Transport
{
    [Flags]
    public enum SerialOptions
    {
        None = 0,
        DtrEnable = 1,
        RtsEnable = 1 << 1,
        DiscardNull = 1 << 2
    }

    public sealed class GsSerialPort : SerialPort, ISerialPort
    {
        public GsSerialPort(
            string portName,
            int baudRate,
            TimeSpan readTimeout,
            Handshake handshake,
            Parity parity,
            StopBits stopBits,
            int dataBits,
            SerialOptions options
        )
        {
            Encoding = System.Text.Encoding.ASCII;
            PortName = portName;
            BaudRate = baudRate;
            ReadTimeout = (int)readTimeout.TotalMilliseconds;
            StopBits = stopBits;
            DataBits = dataBits;
            Handshake = handshake;
            Parity = parity;
            DtrEnable = options.HasFlag(SerialOptions.DtrEnable);
            RtsEnable = options.HasFlag(SerialOptions.RtsEnable);
            DiscardNull = options.HasFlag(SerialOptions.DiscardNull);
        }
    }
}
