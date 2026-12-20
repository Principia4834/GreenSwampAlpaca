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

using System.ComponentModel;
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Server.Components.Dialogs;
using GreenSwamp.Alpaca.Server.ViewModels;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace GreenSwamp.Alpaca.Server.Components
{
    /// <summary>
    /// Thin view over <see cref="HandControllerViewModel"/>: owns only JS interop and rendering.
    /// </summary>
    public partial class HandControllerPanel
    {
        [Parameter] public int DeviceNumber { get; set; }
        [Parameter] public bool IsEnabled { get; set; }
        [Parameter] public bool IsActive { get; set; } = true;

        private ElementReference _gridElement;
        private IJSObjectReference? _jsModule;
        private DotNetObjectReference<HandControllerPanel>? _dotNetRef;

        private HandControllerViewModel Vm { get; set; } = default!;

        // Identifies this view as the holder of press-and-hold motion in the shared view-model
        private readonly string _ownerId = Guid.NewGuid().ToString("N");

        protected override void OnInitialized()
        {
            Vm = Panels.HandController(DeviceNumber);
            Vm.LoadFromSettings();
            Vm.PropertyChanged += OnVmPropertyChanged;
            ConnectionWatch.Lost += OnConnectionLost;
        }

        private void OnConnectionLost() => Vm.ReleaseHeld(_ownerId);

        private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            _ = InvokeAsync(StateHasChanged);

        private string GetButtonClass(string direction) => Vm.GetButtonClass(direction);

        // Sidereal rate in degrees/second (15.0410671786691 arcsec/s)
        private const double SiderealDegPerSec = 15.0410671786691 / 3600.0;

        private string SpeedTooltipText
        {
            get
            {
                // IsEnabled changes on connect/disconnect and re-renders the panel
                var rate = IsEnabled ? Vm.SpeedRateDegPerSec : null;
                if (rate is null or <= 0) return Loc["HandCtl_SpeedTooltip"];
                return rate < 1.0
                    ? Loc["HandCtl_SpeedTooltip_Sidereal", (rate.Value / SiderealDegPerSec).ToString("0.#")]
                    : Loc["HandCtl_SpeedTooltip_Deg", rate.Value.ToString("0.##")];
            }
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
            {
                try
                {
                    _jsModule = await JS.InvokeAsync<IJSObjectReference>("import", "./js/handController.js");
                    _dotNetRef = DotNetObjectReference.Create(this);
                    await _jsModule.InvokeVoidAsync("init", _dotNetRef, _gridElement);
                }
                catch (Exception ex)
                {
                    Vm.StatusMessage = $"Failed to initialize controller: {ex.Message}";
                }
            }

            if (_dotNetRef != null) await SyncGamepadAsync();
        }

        [JSInvokable]
        public void OnButtonDown(string direction)
        {
            if (!IsEnabled) return;
            Vm.PressDirection(direction, _ownerId);
        }

        [JSInvokable]
        public void OnButtonUp(string direction)
        {
            if (!IsEnabled) return;
            Vm.ReleaseDirection(direction, _ownerId);
        }

        [JSInvokable]
        public void OnStopPressed()
        {
            if (!IsEnabled) return;
            Vm.Stop();
        }

        /// <summary>Opens the HC Pulse Guides editor dialog for this device.</summary>
        private async Task OpenHcPulseGuidesDialogAsync()
        {
            var maxRate = MountRegistry.GetInstance(DeviceNumber)?.Settings?.MaxSlewRate ?? 3.5;

            var parameters = new DialogParameters<HcPulseGuidesDialog>
            {
                { d => d.DeviceNumber, DeviceNumber },
                { d => d.MaxRate,      maxRate      }
            };

            var options = new DialogOptions { CloseButton = true, MaxWidth = MaxWidth.Small, FullWidth = true };
            await DialogService.ShowAsync<HcPulseGuidesDialog>(Loc["HandCtl_PulseGuidesTitle"], parameters, options);
        }

        public async ValueTask DisposeAsync()
        {
            Vm.PropertyChanged -= OnVmPropertyChanged;
            ConnectionWatch.Lost -= OnConnectionLost;

            // A held direction must not outlive the view that issued it
            Vm.ReleaseHeld(_ownerId);

            await DisposeGamepadAsync();
            if (_jsModule != null)
            {
                try
                {
                    await _jsModule.InvokeVoidAsync("dispose");
                    await _jsModule.DisposeAsync();
                }
                catch { /* Ignore disposal errors */ }
            }

            _dotNetRef?.Dispose();
        }
    }
}
