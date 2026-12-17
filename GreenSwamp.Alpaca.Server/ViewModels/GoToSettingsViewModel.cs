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

using CommunityToolkit.Mvvm.ComponentModel;
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Server.Models;
using MountInstance = GreenSwamp.Alpaca.MountControl.Mount;

namespace GreenSwamp.Alpaca.Server.ViewModels
{
    public enum GoToSettingsSaveResult
    {
        Saved,
        MountNotFound,
        ParkPositionNotFound
    }

    /// <summary>
    /// Draft/edit session for the GoTo &amp; Slew settings panel of one device.
    /// One instance per device, so every view of the panel shows the same session.
    /// </summary>
    public sealed partial class GoToSettingsViewModel : ObservableObject
    {
        private bool _suppressDirty;

        private string _initialParkPositionName = "—";
        private bool _initialVoiceActive;
        private LimitAction _initialHorizonTrackingAction;
        private LimitAction _initialMeridianTrackingAction;
        private double _initialFlipAngle;
        private double _initialTrackingLimitAfterFlipAngle;
        private double _initialHorizonTrackingLimit;
        private double _initialHorizonGoToLimit;

        public GoToSettingsViewModel(int deviceNumber)
        {
            DeviceNumber = deviceNumber;
        }

        public int DeviceNumber { get; }

        private MountInstance? Mount => MountRegistry.GetInstance(DeviceNumber);

        [ObservableProperty] private bool _isOpen;
        [ObservableProperty] private bool _isDirty;
        [ObservableProperty] private bool _showTrackingLimitSettings;
        [ObservableProperty] private bool _showHorizonLimitSettings;

        [ObservableProperty] private string _workingParkPositionName = "—";
        [ObservableProperty] private bool _workingVoiceActive;
        [ObservableProperty] private LimitAction _workingMeridianTrackingAction;
        [ObservableProperty] private LimitAction _workingHorizonTrackingAction;
        [ObservableProperty] private double _workingFlipAngle;
        [ObservableProperty] private double _workingTrackingLimitAfterFlipAngle;
        [ObservableProperty] private double _workingHorizonTrackingLimit;
        [ObservableProperty] private double _workingHorizonGoToLimit;

        partial void OnWorkingParkPositionNameChanged(string value) => UpdateDirty();
        partial void OnWorkingVoiceActiveChanged(bool value) => UpdateDirty();
        partial void OnWorkingMeridianTrackingActionChanged(LimitAction value) => UpdateDirty();
        partial void OnWorkingHorizonTrackingActionChanged(LimitAction value) => UpdateDirty();
        partial void OnWorkingFlipAngleChanged(double value) => UpdateDirty();
        partial void OnWorkingTrackingLimitAfterFlipAngleChanged(double value) => UpdateDirty();
        partial void OnWorkingHorizonTrackingLimitChanged(double value) => UpdateDirty();
        partial void OnWorkingHorizonGoToLimitChanged(double value) => UpdateDirty();

        /// <summary>Starts an edit session from the current mount settings and the live telescope state.</summary>
        public void Open(TelescopeStateModel state)
        {
            var names = state.ParkPositionNames;
            var parkName = (names.Count > 0 && names.Contains(state.ParkSelectedName))
                ? state.ParkSelectedName!
                : names.FirstOrDefault(p => string.Equals(p, "Default", StringComparison.OrdinalIgnoreCase))
                    ?? names.FirstOrDefault()
                    ?? "—";
            Open(parkName, state.VoiceActive);
        }

        /// <summary>Starts an edit session from the current mount settings. No-op if one is already open.</summary>
        public void Open(string effectiveParkPositionName, bool voiceActive)
        {
            if (IsOpen) return;

            var settings = Mount?.Settings;

            _initialParkPositionName = effectiveParkPositionName;
            _initialVoiceActive = voiceActive;
            _initialHorizonTrackingAction = settings?.HorizonTrackingAction ?? LimitAction.None;
            _initialMeridianTrackingAction = settings?.MeridianTrackingAction ?? LimitAction.None;
            _initialFlipAngle = settings?.HourAngleLimit ?? 0;
            _initialTrackingLimitAfterFlipAngle = settings?.AxisTrackingLimit ?? 0;
            _initialHorizonTrackingLimit = settings?.AxisHzTrackingLimit ?? 0;
            _initialHorizonGoToLimit = settings?.HorizonLimit ?? 0;

            ResetWorkingToInitial();
            ShowTrackingLimitSettings = false;
            ShowHorizonLimitSettings = false;
            IsOpen = true;
        }

        /// <summary>Closes the panel without saving (used when nothing has changed).</summary>
        public void Close() => IsOpen = false;

        /// <summary>Discards the draft and closes the panel.</summary>
        public void Cancel()
        {
            ResetWorkingToInitial();
            ShowTrackingLimitSettings = false;
            ShowHorizonLimitSettings = false;
            IsOpen = false;
        }

        public void ToggleTrackingLimitSettings() => ShowTrackingLimitSettings = !ShowTrackingLimitSettings;

        public void ToggleHorizonLimitSettings() => ShowHorizonLimitSettings = !ShowHorizonLimitSettings;

        /// <summary>Applies the draft to the mount. On failure the session stays open.</summary>
        public GoToSettingsSaveResult Save()
        {
            var mount = Mount;
            if (mount == null) return GoToSettingsSaveResult.MountNotFound;

            if (!string.Equals(WorkingParkPositionName, _initialParkPositionName, StringComparison.Ordinal))
            {
                var selectedPosition = mount.Settings.ParkPositions?.Find(p => p.Name == WorkingParkPositionName);
                if (selectedPosition == null) return GoToSettingsSaveResult.ParkPositionNotFound;
                mount.ParkSelected = selectedPosition;
            }

            if (WorkingVoiceActive != _initialVoiceActive)
                mount.Settings.VoiceActive = WorkingVoiceActive;

            if (WorkingMeridianTrackingAction != _initialMeridianTrackingAction)
                mount.Settings.MeridianTrackingAction = WorkingMeridianTrackingAction;

            if (WorkingHorizonTrackingAction != _initialHorizonTrackingAction)
                mount.Settings.HorizonTrackingAction = WorkingHorizonTrackingAction;

            if (!NearlyEqual(WorkingFlipAngle, _initialFlipAngle))
                mount.Settings.HourAngleLimit = WorkingFlipAngle;

            if (!NearlyEqual(WorkingTrackingLimitAfterFlipAngle, _initialTrackingLimitAfterFlipAngle))
                mount.Settings.AxisTrackingLimit = WorkingTrackingLimitAfterFlipAngle;

            if (!NearlyEqual(WorkingHorizonTrackingLimit, _initialHorizonTrackingLimit))
                mount.Settings.AxisHzTrackingLimit = WorkingHorizonTrackingLimit;

            if (!NearlyEqual(WorkingHorizonGoToLimit, _initialHorizonGoToLimit))
                mount.Settings.HorizonLimit = WorkingHorizonGoToLimit;

            _initialParkPositionName = WorkingParkPositionName;
            _initialVoiceActive = WorkingVoiceActive;
            _initialMeridianTrackingAction = WorkingMeridianTrackingAction;
            _initialHorizonTrackingAction = WorkingHorizonTrackingAction;
            _initialFlipAngle = WorkingFlipAngle;
            _initialTrackingLimitAfterFlipAngle = WorkingTrackingLimitAfterFlipAngle;
            _initialHorizonTrackingLimit = WorkingHorizonTrackingLimit;
            _initialHorizonGoToLimit = WorkingHorizonGoToLimit;

            ShowTrackingLimitSettings = false;
            ShowHorizonLimitSettings = false;
            IsDirty = false;
            IsOpen = false;
            return GoToSettingsSaveResult.Saved;
        }

        private void ResetWorkingToInitial()
        {
            _suppressDirty = true;
            try
            {
                WorkingParkPositionName = _initialParkPositionName;
                WorkingVoiceActive = _initialVoiceActive;
                WorkingMeridianTrackingAction = _initialMeridianTrackingAction;
                WorkingHorizonTrackingAction = _initialHorizonTrackingAction;
                WorkingFlipAngle = _initialFlipAngle;
                WorkingTrackingLimitAfterFlipAngle = _initialTrackingLimitAfterFlipAngle;
                WorkingHorizonTrackingLimit = _initialHorizonTrackingLimit;
                WorkingHorizonGoToLimit = _initialHorizonGoToLimit;
            }
            finally
            {
                _suppressDirty = false;
            }
            IsDirty = false;
        }

        private void UpdateDirty()
        {
            if (_suppressDirty) return;

            IsDirty = !string.Equals(WorkingParkPositionName, _initialParkPositionName, StringComparison.Ordinal)
                || WorkingVoiceActive != _initialVoiceActive
                || WorkingHorizonTrackingAction != _initialHorizonTrackingAction
                || WorkingMeridianTrackingAction != _initialMeridianTrackingAction
                || !NearlyEqual(WorkingFlipAngle, _initialFlipAngle)
                || !NearlyEqual(WorkingTrackingLimitAfterFlipAngle, _initialTrackingLimitAfterFlipAngle)
                || !NearlyEqual(WorkingHorizonTrackingLimit, _initialHorizonTrackingLimit)
                || !NearlyEqual(WorkingHorizonGoToLimit, _initialHorizonGoToLimit);
        }

        private static bool NearlyEqual(double left, double right) => Math.Abs(left - right) < 0.0001d;
    }
}
