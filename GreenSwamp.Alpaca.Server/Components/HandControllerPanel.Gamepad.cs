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

using ASCOM.Alpaca;
using GreenSwamp.Alpaca.MountControl;
using Microsoft.JSInterop;

namespace GreenSwamp.Alpaca.Server.Components
{
    public partial class HandControllerPanel
    {
        private IJSObjectReference? _gamepadModule;
        private IJSObjectReference? _gamepadClient;
        private bool _gamepadRunning;
        private readonly SemaphoreSlim _gamepadLock = new(1, 1);

        // Cache-busting suffix: bump when gamepadController.js changes so browsers do not reuse a stale module
        private const string GamepadModuleUrl = "./js/gamepadController.js?v=6";

        // Enabling is shared via the view-model, so every window for the device shows the same state
        private async Task ToggleGamepadAsync()
        {
            Vm.GamepadEnabled = !Vm.GamepadEnabled;
            await SyncGamepadAsync();
        }

        // Starts or stops this window's local poller to match the shared state (serialised: renders can overlap)
        private async Task SyncGamepadAsync()
        {
            await _gamepadLock.WaitAsync();
            try
            {
                var wanted = Vm.GamepadEnabled && IsEnabled && IsActive && _dotNetRef != null;
                if (wanted == _gamepadRunning) return;

                if (!wanted)
                {
                    _gamepadRunning = false;
                    if (_gamepadClient != null) await _gamepadClient.InvokeVoidAsync("stop");
                    Vm.SetGamepadSeen(_ownerId, false);
                    return;
                }

                _gamepadModule ??= await JS.InvokeAsync<IJSObjectReference>("import", GamepadModuleUrl);
                _gamepadClient ??= await _gamepadModule.InvokeAsync<IJSObjectReference>("create", _dotNetRef);
                await _gamepadClient.InvokeVoidAsync("start");
                _gamepadRunning = true;
            }
            catch (Exception ex)
            {
                _gamepadRunning = false;
                Vm.GamepadEnabled = false;
                Vm.StatusMessage = $"Error: {ex.Message}";
            }
            finally
            {
                _gamepadLock.Release();
            }
        }

        [JSInvokable]
        public void OnGamepadStatus(bool connected) => Vm.SetGamepadSeen(_ownerId, connected);

        [JSInvokable]
        public async Task GamepadAction(string action)
        {
            var mount = MountRegistry.GetInstance(DeviceNumber);
            if (!IsEnabled || mount == null) return;

            try
            {
                if (action is "slower" or "faster")
                {
                    await Vm.SetSpeedAsync(Vm.Speed + (action == "faster" ? 1 : -1));
                    return;
                }

                var telescope = DeviceManager.GetTelescope((uint)DeviceNumber);
                await Task.Run(() =>
                {
                    switch (action)
                    {
                        case "home": telescope.FindHome(); break;
                        case "park":
                            if (mount.AtPark) telescope.Unpark(); else telescope.Park();
                            break;
                        case "tracking": telescope.Tracking = !telescope.Tracking; break;
                    }
                });
            }
            catch (Exception ex)
            {
                Vm.StatusMessage = $"Error: {ex.Message}";
            }
        }

        private async ValueTask DisposeGamepadAsync()
        {
            Vm.SetGamepadSeen(_ownerId, false);
            try
            {
                if (_gamepadClient != null)
                {
                    await _gamepadClient.InvokeVoidAsync("stop");
                    await _gamepadClient.DisposeAsync();
                }
                if (_gamepadModule != null) await _gamepadModule.DisposeAsync();
            }
            catch { /* Ignore disposal errors */ }
        }
    }
}
