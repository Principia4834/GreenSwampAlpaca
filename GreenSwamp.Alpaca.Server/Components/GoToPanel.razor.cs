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

using ASCOM;
using System.ComponentModel;
using GreenSwamp.Alpaca.Server.ViewModels;
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Server.Components.Dialogs;
using GreenSwamp.Alpaca.Server.Helpers;
using GreenSwamp.Alpaca.Server.Models;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace GreenSwamp.Alpaca.Server.Components
{
    public partial class GoToPanel
    {
        [Parameter, EditorRequired] public TelescopeStateModel State { get; set; } = new();
        [Parameter] public int DeviceNumber { get; set; }
        [Parameter] public bool IsUiClientConnected { get; set; }
        [Parameter] public RenderFragment? ChildContent { get; set; }
        [Parameter] public RenderFragment? ConnectContent { get; set; }

        private enum CoordMode { RaDec, AltAz }

        private GreenSwamp.Alpaca.MountControl.Mount? _mount;
        private bool _isMountRunning;
        private double _horizonLimit => _mount?.Settings.HorizonLimit ?? 0.0;
        private bool _canSync => _mount?.Settings.CanSync ?? false;

        private CoordMode _coordMode = CoordMode.RaDec;

        private string _raSmart = string.Empty;
        private string _decSmart = string.Empty;
        private string _azSmart = string.Empty;
        private string _altSmart = string.Empty;

        private string? _raSmartError;
        private string? _decSmartError;
        private string? _azSmartError;
        private string? _altSmartError;
        private bool IsParkSelectorDisabled => !IsUiClientConnected || !(_mount?.Settings.CanPark ?? false);
        private GoToSettingsViewModel Settings { get; set; } = default!;

        protected override void OnInitialized()
        {
            _mount = MountRegistry.GetInstance(DeviceNumber);
            _isMountRunning = _mount?.IsMountRunning ?? false;
            Settings = Panels.GoToSettings(DeviceNumber);
            Settings.PropertyChanged += OnSettingsPropertyChanged;
        }

        private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e) =>
            _ = InvokeAsync(StateHasChanged);

        public void Dispose() => Settings.PropertyChanged -= OnSettingsPropertyChanged;

        private async Task OnGoTo()
        {
            _isMountRunning = _mount?.IsMountRunning ?? false;
            if (_mount == null || !_isMountRunning)
            {
                Snackbar.Add(Loc["GoTo_MountNotRunning"], Severity.Error);
                return;
            }

            // Resolve target coordinates from active entry fields only
            double coord1;
            double coord2;
            string parseError;
            if (_coordMode == CoordMode.RaDec)
            {
                if (!TryGetRaDecCoordinates(out coord1, out coord2, out parseError))
                {
                    Snackbar.Add(parseError, Severity.Warning);
                    return;
                }
            }
            else
            {
                if (!TryGetAltAzCoordinates(out coord1, out coord2, out parseError))
                {
                    Snackbar.Add(parseError, Severity.Warning);
                    return;
                }
            }

            double[] AltAz;
            if (_coordMode == CoordMode.RaDec)
            {
                AltAz = Coordinate.RaDec2AltAz(coord1, coord2, _mount.SiderealTime, _mount.Settings.Latitude);
            }
            else
            {
                AltAz = [coord2, coord1]; // signature: (alt, az)
            }

            // Check if the target coordinates are below the mount's horizon limit
            if (AltAz[0] < _horizonLimit)
            {
                Snackbar.Add(Loc["GoTo_BelowHorizon"], Severity.Warning);
                return;
            }

            // Show confirmation dialog
            var parameters = new DialogParameters
            {
                [nameof(AcceptCoordinatesDialog.Title)] = Loc["GoTo_AcceptTitle"].Value,
                [nameof(AcceptCoordinatesDialog.Coord1)] = coord1,
                [nameof(AcceptCoordinatesDialog.Coord2)] = coord2,
                [nameof(AcceptCoordinatesDialog.IsRaDec)] = _coordMode == CoordMode.RaDec
            };
            var options = new DialogOptions
            {
                MaxWidth = MaxWidth.ExtraSmall,
                CloseOnEscapeKey = true,
                BackdropClick = false
            };
            var dialog = await DialogService.ShowAsync<AcceptCoordinatesDialog>("", parameters, options);
            var result = await dialog.Result;
            if (result is null || result.Canceled) return;

            // Execute slew
            try
            {
                SlewResult slewResult;
                if (_coordMode == CoordMode.RaDec)
                    slewResult = await _mount.SlewRaDecAsync(coord1, coord2, tracking: true);
                else
                    slewResult = await _mount.SlewAltAzAsync(coord2, coord1);   // signature: (alt, az)

                if (slewResult.CanProceed)
                    Snackbar.Add(Loc["GoTo_InProgress"], Severity.Info);
                else
                    Snackbar.Add(Loc["GoTo_Rejected", slewResult.ErrorMessage], Severity.Warning);
            }
            catch (Exception ex)
            {
                Snackbar.Add(Loc["GoTo_Failed", ex.Message], Severity.Error);
            }
        }

        private void OpenSettingsPanel() => Settings.Open(State);

        private void CloseSettingsPanelWithoutSave() => Settings.Close();

        private void CancelSettingsChanges() => Settings.Cancel();

        private Task SaveSettingsChangesAsync()
        {
            var parkName = Settings.WorkingParkPositionName;
            switch (Settings.Save())
            {
                case GoToSettingsSaveResult.MountNotFound:
                    Snackbar.Add(Loc["Common_MountNotFound", DeviceNumber], Severity.Error);
                    break;
                case GoToSettingsSaveResult.ParkPositionNotFound:
                    Snackbar.Add(Loc["GoTo_ParkNotFound", parkName], Severity.Warning);
                    break;
                default:
                    Snackbar.Add(Loc["GoTo_SettingsSaved"], Severity.Success);
                    break;
            }
            return Task.CompletedTask;
        }

        private void OnParkPositionDraftSelected(string positionName) => Settings.WorkingParkPositionName = positionName;

        private async Task OpenManageParkPositionsDialogFromPanelAsync()
        {
            var parameters = new DialogParameters
            {
                [nameof(ManageParkPositionsDialog.DeviceNumber)] = DeviceNumber
            };
            var options = new DialogOptions
            {
                MaxWidth = MaxWidth.Small,
                FullWidth = false,
                CloseOnEscapeKey = true,
                CloseButton = true
            };
            await DialogService.ShowAsync<ManageParkPositionsDialog>(Loc["ParkPos_Title"], parameters, options);
        }

        private Task UpdateVoiceActive(bool value)
        {
            Settings.WorkingVoiceActive = value;
            return Task.CompletedTask;
        }

        private Task ToggleTrackingLimitSettings()
        {
            Settings.ToggleTrackingLimitSettings();
            return Task.CompletedTask;
        }

        private Task ToggleHorizonLimitSettings()
        {
            Settings.ToggleHorizonLimitSettings();
            return Task.CompletedTask;
        }

        private Task UpdateMeridianLimitAction(LimitAction value)
        {
            Settings.WorkingMeridianTrackingAction = value;
            return Task.CompletedTask;
        }

        private Task UpdateHorizonLimitAction(LimitAction value)
        {
            Settings.WorkingHorizonTrackingAction = value;
            return Task.CompletedTask;
        }

        private Task OnFlipAngleChanged(double value)
        {
            Settings.WorkingFlipAngle = value;
            return Task.CompletedTask;
        }

        private Task OnTrackingLimitAfterFlipAngleChanged(double value)
        {
            Settings.WorkingTrackingLimitAfterFlipAngle = value;
            return Task.CompletedTask;
        }

        private Task OnHorizonTrackingLimitChanged(double value)
        {
            Settings.WorkingHorizonTrackingLimit = value;
            return Task.CompletedTask;
        }

        private Task OnHorizonGoToLimitChanged(double value)
        {
            Settings.WorkingHorizonGoToLimit = value;
            return Task.CompletedTask;
        }

        private Task OnSettingsPrimaryActionClicked()
        {
            if (Settings.IsDirty)
            {
                return SaveSettingsChangesAsync();
            }

            CloseSettingsPanelWithoutSave();
            return Task.CompletedTask;
        }

        /// <summary>
        /// Determines if two double values are nearly equal, within a small tolerance.
        /// </summary>
        /// <param name="left">The first double value to compare.</param>
        /// <param name="right">The second double value to compare.</param>
        /// <returns>True if the values are nearly equal; otherwise, false.</returns>
        private static bool NearlyEqual(double left, double right)
            => Math.Abs(left - right) < 0.0001d;

        /// <summary>Copies the current live mount position into all entry fields.</summary>
        private void OnCopy()
        {
            var state = StateService.GetCurrentState(DeviceNumber);

            _raSmart = FormatRaSmart(state.RightAscension);
            _decSmart = FormatAngleSmart(state.Declination);
            _azSmart = FormatAngleSmart(state.Azimuth);
            _altSmart = FormatAngleSmart(state.Altitude);

            _raSmartError = null;
            _decSmartError = null;
            _azSmartError = null;
            _altSmartError = null;
        }

        /// <summary>Syncs the mount to the entered RA/Dec coordinates.</summary>
        private async Task OnSync()
        {
            _isMountRunning = _mount?.IsMountRunning ?? false;
            if (_mount == null || !_isMountRunning)
            {
                Snackbar.Add(Loc["GoTo_MountNotRunning"], Severity.Error);
                return;
            }

            // Resolve target coordinates from active entry fields only
            double coord1;
            double coord2;
            string parseError;
            if (_coordMode == CoordMode.RaDec)
            {
                if (!TryGetRaDecCoordinates(out coord1, out coord2, out parseError))
                {
                    Snackbar.Add(parseError, Severity.Warning);
                    return;
                }
            }
            else
            {
                if (!TryGetAltAzCoordinates(out coord1, out coord2, out parseError))
                {
                    Snackbar.Add(parseError, Severity.Warning);
                    return;
                }
            }

            // Show confirmation dialog
            var parameters = new DialogParameters
            {
                [nameof(AcceptCoordinatesDialog.Title)] = Loc["GoTo_AcceptSyncTitle"].Value,
                [nameof(AcceptCoordinatesDialog.Coord1)] = coord1,
                [nameof(AcceptCoordinatesDialog.Coord2)] = coord2,
                [nameof(AcceptCoordinatesDialog.IsRaDec)] = _coordMode == CoordMode.RaDec
            };
            var options = new DialogOptions
            {
                MaxWidth = MaxWidth.ExtraSmall,
                CloseOnEscapeKey = true,
                BackdropClick = false
            };
            var dialog = await DialogService.ShowAsync<AcceptCoordinatesDialog>("", parameters, options);
            var result = await dialog.Result;
            if (result is null || result.Canceled) return;

            try
            {
                _mount.TargetRa = coord1;
                _mount.TargetDec = coord2;
                await Task.Run(() => _mount.SyncToTargetRaDec());
                Snackbar.Add(Loc["GoTo_SyncComplete"], Severity.Success);
            }
            catch (Exception ex)
            {
                Snackbar.Add(Loc["GoTo_SyncFailed", ex.Message], Severity.Error);
            }
        }

        private bool TryGetRaDecCoordinates(out double ra, out double dec, out string error)
        {
            ra = 0;
            dec = 0;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(_raSmart)) _raSmartError = RequiredMessage;
            if (string.IsNullOrWhiteSpace(_decSmart)) _decSmartError = RequiredMessage;
            if (!TryParseSmartRa(_raSmart, out ra, out error)) return false;
            if (!TryParseSmartAngle(_decSmart, out dec, out error)) return false;
            return true;
        }

        private string RequiredMessage => Loc["Coord_Required"];

        private bool TryGetAltAzCoordinates(out double az, out double alt, out string error)
        {
            az = 0;
            alt = 0;
            error = string.Empty;
            if (string.IsNullOrWhiteSpace(_azSmart)) _azSmartError = RequiredMessage;
            if (string.IsNullOrWhiteSpace(_altSmart)) _altSmartError = RequiredMessage;
            if (!TryParseSmartAz(_azSmart, out az, out error)) return false;
            if (!TryParseSmartAngle(_altSmart, out alt, out error)) return false;
            return true;
        }

        private static string FormatRaSmart(double hours) => CoordinateParser.FormatRa(hours);

        private static string FormatAngleSmart(double degrees) => CoordinateParser.FormatAngle(degrees);

        private bool TryParseSmartRa(string input, out double hours, out string error)
        {
            return TryParseSmartCoordinate(input, out hours, out error, isRa: true);
        }

        private bool TryParseSmartAngle(string input, out double degrees, out string error)
        {
            return TryParseSmartCoordinate(input, out degrees, out error, isRa: false);
        }

        private bool TryParseSmartAz(string input, out double degrees, out string error)
        {
            return TryParseSmartCoordinate(input, out degrees, out error, isRa: false, isAz: true);
        }

        private Task OnRaSmartChanged(string? value) => ApplySmartInputAsync(value, v => _raSmart = v, isRa: true, setError: e => _raSmartError = e);
        private Task OnDecSmartChanged(string? value) => ApplySmartInputAsync(value, v => _decSmart = v, isRa: false, setError: e => _decSmartError = e);
        private Task OnAzSmartChanged(string? value) => ApplySmartInputAsync(value, v => _azSmart = v, isRa: false, setError: e => _azSmartError = e, isAz: true);
        private Task OnAltSmartChanged(string? value) => ApplySmartInputAsync(value, v => _altSmart = v, isRa: false, setError: e => _altSmartError = e);

        private Task OnRaSmartBlur() => ApplySmartBlurAsync(v => _raSmart = v, _raSmart, isRa: true, canonicalizeSign: false, setError: e => _raSmartError = e);
        private Task OnDecSmartBlur() => ApplySmartBlurAsync(v => _decSmart = v, _decSmart, isRa: false, canonicalizeSign: true, setError: e => _decSmartError = e);
        private Task OnAzSmartBlur() => ApplySmartBlurAsync(v => _azSmart = v, _azSmart, isRa: false, canonicalizeSign: false, setError: e => _azSmartError = e, isAz: true);
        private Task OnAltSmartBlur() => ApplySmartBlurAsync(v => _altSmart = v, _altSmart, isRa: false, canonicalizeSign: true, setError: e => _altSmartError = e);

        private Task ApplySmartInputAsync(string? incoming, Action<string> assign, bool isRa, Action<string?> setError, bool isAz = false)
        {
            var next = incoming ?? string.Empty;
            assign(next);
            setError(ValidateSmartPartial(next, isRa, isAz));
            return Task.CompletedTask;
        }

        private Task ApplySmartBlurAsync(Action<string> assign, string current, bool isRa, bool canonicalizeSign, Action<string?> setError, bool isAz = false)
        {
            var canonical = CanonicalizeSmartValue(current, isRa, canonicalizeSign, isAz);
            assign(canonical);
            setError(ValidateSmartPartial(canonical, isRa, isAz));
            return Task.CompletedTask;
        }

        private string? ValidateSmartPartial(string input, bool isRa, bool isAz = false)
        {
            return CoordinateParser.ValidatePartial(input, isRa, isAz) switch
            {
                CoordinateParseError.NotInteger => isRa ? Loc["Coord_HoursInteger"].Value : Loc["Coord_DegreesInteger"].Value,
                CoordinateParseError.OutOfRange => isRa ? Loc["Coord_HoursRange"].Value : isAz ? Loc["Coord_AzRange"].Value : Loc["Coord_DegreesRange"].Value,
                CoordinateParseError.MinutesNotInteger => Loc["Coord_MinutesInteger"].Value,
                CoordinateParseError.SecondsRange => Loc["Coord_SecondsRange"].Value,
                _ => string.Empty
            };
        }

        private static string CanonicalizeSmartValue(string input, bool isRa, bool canonicalizeSign, bool isAz = false)
        {
            return CoordinateParser.Canonicalize(input, isRa, canonicalizeSign, isAz);
        }

        private bool TryParseSmartCoordinate(string input, out double value, out string error, bool isRa, bool isAz = false)
        {
            if (CoordinateParser.TryParse(input, isRa, out value, out var parseError, isAz))
            {
                error = string.Empty;
                return true;
            }

            error = parseError switch
            {
                CoordinateParseError.Required => isRa ? Loc["Coord_RaRequired"].Value : Loc["Coord_AngleRequired"].Value,
                CoordinateParseError.OutOfRange => isRa ? Loc["Coord_RaRange"].Value : isAz ? Loc["Coord_AzRange"].Value : Loc["Coord_DegreesRange"].Value,
                CoordinateParseError.MinutesRange => Loc["Coord_MinutesRange"].Value,
                CoordinateParseError.SecondsRange => Loc["Coord_SecondsRange"].Value,
                _ => isRa ? Loc["Coord_InvalidRa"].Value : Loc["Coord_InvalidAngle"].Value
            };
            return false;
        }
    }
}
