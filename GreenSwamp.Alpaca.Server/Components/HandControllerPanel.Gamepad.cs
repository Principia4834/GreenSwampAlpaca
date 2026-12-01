using ASCOM.Alpaca;
using GreenSwamp.Alpaca.MountControl;
using Microsoft.JSInterop;

namespace GreenSwamp.Alpaca.Server.Components
{
    public partial class HandControllerPanel
    {
        private IJSObjectReference? _gamepadModule;
        private IJSObjectReference? _gamepadClient;
        private bool _gamepadEnabled;

        private async Task ToggleGamepadAsync()
        {
            try
            {
                if (_gamepadEnabled)
                {
                    _gamepadEnabled = false;
                    if (_gamepadClient != null) await _gamepadClient.InvokeVoidAsync("stop");
                    return;
                }

                _gamepadModule ??= await JS.InvokeAsync<IJSObjectReference>("import", "./js/gamepadController.js");
                _gamepadClient ??= await _gamepadModule.InvokeAsync<IJSObjectReference>("create", _dotNetRef);
                await _gamepadClient.InvokeVoidAsync("start");
                _gamepadEnabled = true;
            }
            catch (Exception ex)
            {
                _gamepadEnabled = false;
                Vm.StatusMessage = $"Error: {ex.Message}";
            }
        }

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
