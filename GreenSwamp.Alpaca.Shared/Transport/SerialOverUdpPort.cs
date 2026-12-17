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
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;

namespace GreenSwamp.Alpaca.Shared.Transport
{
    public sealed class SerialOverUdpPort(IPEndPoint remoteEndpoint, TimeSpan readTimeout) : UdpClient, ISerialPort
    {
        private readonly IPEndPoint _remoteEndpoint = remoteEndpoint;
        private SendReceiveState _state;

        public int ReadTimeout { get; } = (int)readTimeout.TotalMilliseconds;
        public bool IsOpen => Client.Connected;
        public void DiscardInBuffer(){}
        public void DiscardOutBuffer(){}
        public void Open()
        {
            try
            {
                Connect(_remoteEndpoint);
            }
            catch (Exception ex)
            {
                var monitorItem = new MonitorEntry
                {
                    Type = MonitorType.Error,
                    Category = MonitorCategory.Other,
                    Datetime = DateTime.UtcNow,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Device = MonitorDevice.Server,
                    Message = $"{_remoteEndpoint}|{ex.Message}"
                };
                // DeviceNumber intentionally 0 — transport layer has no device context
                MonitorLog.LogToMonitor(monitorItem);
                throw;
            }
        }
        public string ReadExisting()
        {
            var a = _state?.Cts?.IsCancellationRequested == false && _state?.Received is string received
                ? received
                : string.Empty;
            //Debug.WriteLine("Read: " + _state?.Received);
            return a;
        }
        public void Write(string data)
        {
            try
            {
                var bytes = new byte[data.Length];
                for (var i = 0; i < bytes.Length; i++)
                {
                    bytes[i] = (byte)data[i];
                }

                var newState = new SendReceiveState(ReadTimeout);
                var prevState = Interlocked.Exchange(ref _state, newState);
                prevState?.Cts?.Cancel(false);

                _ = BeginSend(bytes, bytes.Length, EndSendCb, newState);
                // Debug.WriteLine("Cmd: " + Encoding.Default.GetString(bytes));
            }
            catch (Exception ex)
            {
                var monitorItem = new MonitorEntry
                {
                    Type = MonitorType.Error,
                    Category = MonitorCategory.Other,
                    Datetime = DateTime.UtcNow,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Device = MonitorDevice.Server,
                    Message = $"|{_remoteEndpoint}|Error|{ex.Message}"
                };
                // DeviceNumber intentionally 0 — transport layer has no device context
                MonitorLog.LogToMonitor(monitorItem);
                throw;
            }
        }
        private void EndSendCb(IAsyncResult result)
        {
            try
            {
                if (result.IsCompleted
                    && result.AsyncState is SendReceiveState state
                    && EndSend(result) > 0
                )
                {
                    _ = BeginReceive(EndReceiveCb, state);
                }
            }
            catch (Exception ex)
            {
                var monitorItem = new MonitorEntry
                {
                    Type = MonitorType.Error,
                    Category = MonitorCategory.Other,
                    Datetime = DateTime.UtcNow,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Device = MonitorDevice.Server,
                    Message = $"SerialOverUdpPort|{_remoteEndpoint}|Send|{ex.Message}"
                };
                // DeviceNumber intentionally 0 — transport layer has no device context
                MonitorLog.LogToMonitor(monitorItem);
            }
        }
        private void EndReceiveCb(IAsyncResult result)
        {
            try
            {
                if (result == null){return;}
                if (!result.IsCompleted){return;}
                IPEndPoint ep = null;
                var bytes = EndReceive(result, ref ep);
                if (!(bytes?.Length > 0)){return;}
                _state.Received = Encoding.Default.GetString(bytes);
            }
            catch (Exception ex)
            {
                var monitorItem = new MonitorEntry
                {
                    Type = MonitorType.Error,
                    Category = MonitorCategory.Other,
                    Datetime = DateTime.UtcNow,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Device = MonitorDevice.Server,
                    Message = $"SerialOverUdpPort|{_remoteEndpoint}|Receive|{ex.Message}"
                };
                // DeviceNumber intentionally 0 — transport layer has no device context
                MonitorLog.LogToMonitor(monitorItem);
                Client?.Close();
            }
        }
    }

    internal class SendReceiveState(int timeoutMs)
    {
        public string Received { get; set; }
        public CancellationTokenSource Cts { get; } = new CancellationTokenSource(timeoutMs);
    }
}

