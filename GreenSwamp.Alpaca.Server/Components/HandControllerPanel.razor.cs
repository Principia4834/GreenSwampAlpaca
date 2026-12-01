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

        protected override void OnInitialized()
        {
            Vm = Panels.HandController(DeviceNumber);
            Vm.LoadFromSettings();
            Vm.PropertyChanged += OnVmPropertyChanged;
        }

        private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            _ = InvokeAsync(StateHasChanged);

        private string GetButtonClass(string direction) => Vm.GetButtonClass(direction);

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
        }

        [JSInvokable]
        public void OnButtonDown(string direction)
        {
            if (!IsEnabled) return;
            Vm.PressDirection(direction);
        }

        [JSInvokable]
        public void OnButtonUp(string direction)
        {
            if (!IsEnabled) return;
            Vm.ReleaseDirection(direction);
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

            // A held direction must not outlive the view that issued it
            Vm.ReleaseHeld();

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
