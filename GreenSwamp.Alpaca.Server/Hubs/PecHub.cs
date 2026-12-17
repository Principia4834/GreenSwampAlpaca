/* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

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

using GreenSwamp.Alpaca.Server.Services;
using Microsoft.AspNetCore.SignalR;
using System.Collections.Concurrent;

namespace GreenSwamp.Alpaca.Server.Hubs
{
    /// <summary>
    /// SignalR hub that streams live PEC/PPEC status to PEC windows, one group "Pec-{n}" per device.
    /// Like <see cref="ChartHub"/> it tracks each connection's groups so an abrupt disconnect still closes the
    /// device's subscriber gate.
    /// </summary>
    public class PecHub(PecDataService pecData) : Hub
    {
        private readonly PecDataService _pecData = pecData;

        // Static so it survives across the transient hub instances SignalR creates per call.
        private static readonly ConcurrentDictionary<string, HashSet<int>> _connectionDevices = new();

        /// <summary>Subscribes the caller to PEC status broadcasts for the device.</summary>
        public async Task JoinPecGroupAsync(int deviceNumber)
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, PecDataService.GroupName(deviceNumber));
            var devices = _connectionDevices.GetOrAdd(Context.ConnectionId, _ => []);
            bool added;
            lock (devices) added = devices.Add(deviceNumber);
            if (added) _pecData.OnClientJoined(deviceNumber);
        }

        /// <summary>Unsubscribes the caller from PEC status broadcasts for the device.</summary>
        public async Task LeavePecGroupAsync(int deviceNumber)
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, PecDataService.GroupName(deviceNumber));
            if (_connectionDevices.TryGetValue(Context.ConnectionId, out var devices))
            {
                bool removed;
                lock (devices) removed = devices.Remove(deviceNumber);
                if (removed) _pecData.OnClientLeft(deviceNumber);
            }
        }

        /// <summary>Sends the caller the current status and the live readings so far, to fill a window that has just opened.</summary>
        public async Task RequestPecStateAsync(int deviceNumber)
        {
            await Clients.Caller.SendAsync("ReceivePecStatus", _pecData.GetStatus(deviceNumber));
            await Clients.Caller.SendAsync("ReceivePecLiveHistory", _pecData.GetLiveHistory(deviceNumber));
        }

        /// <summary>Sends the caller a saved model as chart data, or null if there is no such model.</summary>
        public async Task RequestPecCurveAsync(int deviceNumber, string name)
        {
            await Clients.Caller.SendAsync("ReceivePecCurve", _pecData.GetCurve(deviceNumber, name));
        }

        /// <summary>Closes the subscriber gates for a connection that went without leaving.</summary>
        public override Task OnDisconnectedAsync(Exception? exception)
        {
            if (_connectionDevices.TryRemove(Context.ConnectionId, out var devices))
            {
                int[] left;
                lock (devices) left = [.. devices];
                foreach (var dn in left) _pecData.OnClientLeft(dn);
            }
            return base.OnDisconnectedAsync(exception);
        }
    }
}
