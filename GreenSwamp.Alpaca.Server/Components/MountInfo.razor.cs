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

using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Server.Models;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;

namespace GreenSwamp.Alpaca.Server.Components
{
    public partial class MountInfo
    {
        [Parameter, EditorRequired] public TelescopeStateModel State { get; set; } = new();
        [Parameter, EditorRequired] public int DeviceNumber { get; set; }
        [Parameter] public bool IsConnected { get; set; }

        /// <summary>Alignment mode passed to the chart pages (SkySettings.AlignmentMode).</summary>
        [Parameter] public string? AlignmentMode { get; set; }

        /// <summary>Device name shown in the chart window label.</summary>
        [Parameter] public string? DeviceLabel { get; set; }

        /// <summary>Width of each axis dial in px at 100% zoom; AxisDial renders it in rem so it follows the UI zoom.</summary>
        [Parameter] public int DialSize { get; set; } = 160;

        /// <summary>Maximum axis slew rate in degrees per second; sets the top of the slew rate scale.</summary>
        [Parameter] public double MaxSlewRateDegPerSec { get; set; } = 3.5;

        /// <summary>Flip range half-width in degrees (the HourAngleLimit setting).</summary>
        [Parameter] public double HourAngleLimit { get; set; } = 15;

        /// <summary>Tracking limit beyond the flip range in degrees (the AxisTrackingLimit setting).</summary>
        [Parameter] public double AxisTrackingLimit { get; set; }

        /// <summary>Alt/Az axis 1 index position in degrees (the AxisIndexX setting).</summary>
        [Parameter] public double AxisIndexX { get; set; }

        /// <summary>Alt/Az axis 1 hardware limit either side of the index in degrees (the AxisLimitX setting).</summary>
        [Parameter] public double AxisLimitX { get; set; }

        private enum CoordMode { RaDec, AltAz, Optics }
        private CoordMode _coordMode = CoordMode.RaDec;

        // Referenced by chartWindowInterop.js callbacks; disposed with the component.
        private DotNetObjectReference<MountInfo>? _dotNetRef;

        // -- Plot ------------------------------------------------------------
        private async Task OpenChartWindowAsync(string chartType)
        {
            if (!MountExists()) return;

            var label = string.IsNullOrWhiteSpace(DeviceLabel) ? Loc["Home_DefaultDeviceName", DeviceNumber].Value : DeviceLabel;
            var path = $"/charts/{chartType}/{DeviceNumber}" +
                       $"?type={Uri.EscapeDataString(AlignmentMode ?? string.Empty)}" +
                       $"&label={Uri.EscapeDataString(label)}";

            await JS.InvokeVoidAsync(
                "chartWindowInterop.open",
                _dotNetRef ??= DotNetObjectReference.Create(this),
                path,
                $"gs-{chartType}-chart-{DeviceNumber}",
                1200,
                700);
        }

        // -- 3D View ---------------------------------------------------------
        private async Task OpenTelescopeViewAsync()
        {
            if (!MountExists()) return;

            await JS.InvokeVoidAsync(
                "chartWindowInterop.open",
                _dotNetRef ??= DotNetObjectReference.Create(this),
                $"/telescope-view/{DeviceNumber}",
                $"gs-telescope-view-{DeviceNumber}",
                900,
                700);
        }

        [JSInvokable]
        public void OnPopupBlocked(string url)
        {
            _ = InvokeAsync(() => Snackbar.Add(Loc["Nav_ChartPopupBlocked"], Severity.Warning));
        }

        [JSInvokable]
        public void OnChartWindowClosed(string windowKey)
        {
            // Chart window closed externally — nothing to update.
        }

        private bool MountExists()
        {
            if (MountRegistry.GetInstance(DeviceNumber) != null) return true;
            Snackbar.Add(Loc["Common_MountNotFound", DeviceNumber], Severity.Error);
            return false;
        }

        public void Dispose() => _dotNetRef?.Dispose();
    }
}
