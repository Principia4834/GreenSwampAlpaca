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
using GreenSwamp.Alpaca.Server.Components;
using GreenSwamp.Alpaca.Server.Components.Dialogs;
using GreenSwamp.Alpaca.Server.Helpers;
using GreenSwamp.Alpaca.Server.Models;
using GreenSwamp.Alpaca.Server.Services;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Utilities;

namespace GreenSwamp.Alpaca.Server.Pages
{
    public partial class MountControl
    {
        [Parameter] public int DeviceNumber { get; set; }

        [Inject] private NavigationManager NavManager { get; set; } = default!;
        [Inject] private ActiveDeviceViewRegistry ActiveViews { get; set; } = default!;
        [Inject] private Microsoft.JSInterop.IJSRuntime JsRuntime { get; set; } = default!;

        private readonly string _viewSessionId = Guid.NewGuid().ToString("N");
        private PeriodicTimer? _heartbeat;
        private CancellationTokenSource? _hbCts;
        private int ActiveTabIndex { get; set; }
        private List<AlpacaDevice> _alpacaDevices = [];
        private Dictionary<int, GreenSwamp.Alpaca.Settings.Models.SkySettings> _deviceSettings = [];

        private const string MountControlPanelZoneIdentifier = "mount-control-panels";

        private enum MountControlPanelKind
        {
            GoToSlew,
            HandController,
            MountInfo
        }

        private sealed class MountControlPanelItem(MountControlPanelKind kind, int order)
        {
            public MountControlPanelKind Kind { get; } = kind;
            public string Zone { get; set; } = MountControlPanelZoneIdentifier;
            public int Order { get; set; } = order;
        }

        private readonly List<MountControlPanelItem> _mountControlPanels =
        [
            new(MountControlPanelKind.GoToSlew, 0),
            new(MountControlPanelKind.HandController, 1),
            new(MountControlPanelKind.MountInfo, 2)
        ];

        private const long UiClientId = GreenSwamp.Alpaca.MountControl.Mount.UiInternalClientId;

        protected override void OnInitialized()
        {
            _alpacaDevices = SettingsService.GetAlpacaDevices();
            _deviceSettings = SettingsService.GetAllDeviceSettings()
                .ToDictionary(d => d.DeviceNumber);

            StateService.StateChanged += OnStateChanged;
            SettingsService.DeviceSettingsChanged += OnDeviceSettingsChanged;
            StartHeartbeat();
        }

        protected override void OnParametersSet()
        {
            _alpacaDevices = SettingsService.GetAlpacaDevices();
            var keys = GetConfiguredDeviceNumbers();
            var idx = keys.IndexOf(DeviceNumber);
            ActiveTabIndex = idx >= 0 ? idx : 0;

            // Navigation-driven update (URL route, browser back/forward, etc.)
            if (keys.Count > 0 && ActiveTabIndex >= 0 && ActiveTabIndex < keys.Count)
                ActiveViews.Touch(_viewSessionId, keys[ActiveTabIndex]);
        }

        private void OnDeviceTabChanged(int index)
        {
            var keys = GetConfiguredDeviceNumbers();
            if (index >= 0 && index < keys.Count)
            {
                ActiveViews.Touch(_viewSessionId, keys[index]);
                NavManager.NavigateTo($"/mount-control/{keys[index]}");
            }
        }

        private void OnMountControlPanelDropped(MudItemDropInfo<MountControlPanelItem> dropInfo)
        {
            dropInfo.Item.Zone = dropInfo.DropzoneIdentifier;
            _mountControlPanels.UpdateOrder(dropInfo, panel => panel.Order, 0);
        }

        private void OnStateChanged(object? sender, EventArgs e) =>
            InvokeAsync(StateHasChanged);

        private void OnDeviceSettingsChanged(object? sender, GreenSwamp.Alpaca.Settings.Models.SkySettings updated)
        {
            _deviceSettings[updated.DeviceNumber] = updated;
            InvokeAsync(StateHasChanged);
        }

        private void StartHeartbeat()
        {
            _hbCts = new CancellationTokenSource();
            _heartbeat = new PeriodicTimer(TimeSpan.FromSeconds(2));
            _ = Task.Run(async () =>
            {
                while (await _heartbeat.WaitForNextTickAsync(_hbCts.Token))
                {
                    var keys = GetConfiguredDeviceNumbers();
                    if (ActiveTabIndex >= 0 && ActiveTabIndex < keys.Count)
                        ActiveViews.Touch(_viewSessionId, keys[ActiveTabIndex]);
                }
            }, _hbCts.Token);
        }

        // -- Shutdown (replaces checkbox + plain button) -----------------------
        private async Task OpenShutdownDialogAsync()
        {
            await ShutdownDialogHelper.ShowShutdownDialogAsync(
                DialogService,
                Snackbar,
                JsRuntime,
                Loc);
        }

        // -- Stop (inline bottom bar) ------------------------------------------
        private async Task OnStopClickAsync(int dn)
        {
            var mount = MountRegistry.GetInstance(dn);
            if (mount == null) { Snackbar.Add(Loc["Common_MountNotFound", dn], Severity.Error); return; }
            try
            {
                await Task.Run(() => mount.EmergencyStopAll());
            }
            catch (Exception ex)
            {
                Snackbar.Add(Loc["MCtl_StopFailed", ex.Message], Severity.Error);
            }
        }

        private static readonly DialogOptions _confirmOptions = new()
        {
            MaxWidth = MaxWidth.ExtraSmall,
            CloseOnEscapeKey = true
        };

        public void Dispose()
        {
            StateService.StateChanged -= OnStateChanged;
            SettingsService.DeviceSettingsChanged -= OnDeviceSettingsChanged;
            _hbCts?.Cancel();
            _heartbeat?.Dispose();
            ActiveViews.Remove(_viewSessionId);
        }

        private async Task OpenExportDialog()
        {
            var parameters = new DialogParameters();
            var options = new DialogOptions { MaxWidth = MaxWidth.ExtraSmall, FullWidth = true};

            await DialogService.ShowAsync<SettingsExportDialog>(null, parameters, options);
        }

        /// <summary>Returns true when the UI's internal client is registered as connected.</summary>
        private bool IsUiClientConnected(int dn) =>
            MountRegistry.GetInstance(dn)?.IsClientConnected(UiClientId) ?? false;

        /// <summary>Returns true while the mount hardware handshake is in progress.</summary>
        private static bool IsConnecting(int dn) =>
            MountRegistry.GetInstance(dn)?.Connecting ?? false;

        private async Task OnConnectToggleAsync(int dn)
        {
            try
            {
                var mount = MountRegistry.GetInstance(dn) ?? throw new InvalidOperationException("Mount not found");
                var connect = !IsUiClientConnected(dn);
                await Task.Run(() => mount.SetConnected(UiClientId, connect));
            }
            catch (Exception ex)
            {
                Snackbar.Add(Loc["MCtl_ConnectFailed", ex.Message], Severity.Error);
            }
        }

        private List<int> GetConfiguredDeviceNumbers() =>
            [.. _alpacaDevices
                .Select(d => d.DeviceNumber)
                .OrderBy(d => d)];

        private string TabLabel(int deviceNumber)
        {
            var device = _alpacaDevices.FirstOrDefault(d => d.DeviceNumber == deviceNumber);
            return string.IsNullOrWhiteSpace(device?.DeviceName)
                ? Loc["Home_DefaultDeviceName", deviceNumber].Value
                : device.DeviceName;
        }

        private bool IsActiveMountSimulator
        {
            get
            {
                var deviceNumbers = GetConfiguredDeviceNumbers();
                if (deviceNumbers.Count == 0) return false;

                var activeIndex = ActiveTabIndex;
                if (activeIndex < 0 || activeIndex >= deviceNumbers.Count) activeIndex = 0;

                var activeDeviceNumber = deviceNumbers[activeIndex];
                var mountType = _deviceSettings.GetValueOrDefault(activeDeviceNumber)?.Mount;

                return string.Equals(mountType, "Simulator", StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string FormatHMS(double hours) => CoordinateFormatter.FormatHMS(hours);
        private static string FormatDMS(double degrees) => CoordinateFormatter.FormatDMS(degrees);
    }
}