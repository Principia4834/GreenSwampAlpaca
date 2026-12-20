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
using GreenSwamp.Alpaca.Settings.Services;
using MountInstance = GreenSwamp.Alpaca.MountControl.Mount;

namespace GreenSwamp.Alpaca.Server.ViewModels
{
    /// <summary>
    /// Authoritative hand-controller state and commands for one device.
    /// One instance per device is shared by every view (in-page panel, and later any pop-out).
    /// </summary>
    public sealed partial class HandControllerViewModel : ObservableObject
    {
        private static readonly Dictionary<string, (SlewDirection RaStop, SlewDirection DecStop)> DiagonalStops = new()
        {
            ["NorthWest"] = (SlewDirection.SlewNoneRa, SlewDirection.SlewNoneDec),
            ["NorthEast"] = (SlewDirection.SlewNoneRa, SlewDirection.SlewNoneDec),
            ["SouthWest"] = (SlewDirection.SlewNoneRa, SlewDirection.SlewNoneDec),
            ["SouthEast"] = (SlewDirection.SlewNoneRa, SlewDirection.SlewNoneDec)
        };

        private static readonly Dictionary<string, SlewDirection> CardinalStops = new()
        {
            ["North"] = SlewDirection.SlewNoneDec,
            ["South"] = SlewDirection.SlewNoneDec,
            ["East"] = SlewDirection.SlewNoneRa,
            ["West"] = SlewDirection.SlewNoneRa
        };

        private static readonly Dictionary<string, SlewDirection> DirectionMap = new()
        {
            ["North"] = SlewDirection.SlewNorth,
            ["South"] = SlewDirection.SlewSouth,
            ["East"] = SlewDirection.SlewEast,
            ["West"] = SlewDirection.SlewWest,
            ["NorthEast"] = SlewDirection.SlewNorthEast,
            ["NorthWest"] = SlewDirection.SlewNorthWest,
            ["SouthEast"] = SlewDirection.SlewSouthEast,
            ["SouthWest"] = SlewDirection.SlewSouthWest
        };

        private readonly IVersionedSettingsService _settingsService;
        private readonly object _sync = new();
        // direction -> views currently holding it; a direction is only stopped when the last holder lets go
        private readonly Dictionary<string, HashSet<string>> _held = new();

        public HandControllerViewModel(int deviceNumber, IVersionedSettingsService settingsService)
        {
            DeviceNumber = deviceNumber;
            _settingsService = settingsService;
            LoadFromSettings();
        }

        public int DeviceNumber { get; }

        [ObservableProperty] private int _speed = 4;
        [ObservableProperty] private HcMode _mode = HcMode.Axes;
        [ObservableProperty] private bool _oneClickStart;
        [ObservableProperty] private bool _disableKeysOnGoTo;
        [ObservableProperty] private string? _activeOneClickDir;
        [ObservableProperty] private string _statusMessage = string.Empty;

        // Shared by every window showing this device; the focused window supplies the input
        [ObservableProperty] private bool _gamepadEnabled;
        [ObservableProperty] private bool _gamepadConnected;

        // Windows that currently see a pad; connected means any window sees one, so a new window
        // that has not received pad data yet cannot flip the shared status
        private readonly HashSet<string> _padSeenBy = new();

        public void SetGamepadSeen(string ownerId, bool seen)
        {
            lock (_padSeenBy)
            {
                if (seen) _padSeenBy.Add(ownerId); else _padSeenBy.Remove(ownerId);
                GamepadConnected = _padSeenBy.Count > 0;
            }
        }

        partial void OnGamepadEnabledChanged(bool value)
        {
            if (value) return;
            lock (_padSeenBy)
            {
                _padSeenBy.Clear();
                GamepadConnected = false;
            }
        }

        private MountInstance? Mount => MountRegistry.GetInstance(DeviceNumber);

        /// <summary>Reloads the option values from the mount settings (they may have been edited elsewhere).</summary>
        public void LoadFromSettings()
        {
            var settings = Mount?.Settings;
            if (settings == null) return;

            Speed = (int)settings.HcSpeed;
            Mode = settings.HcMode;
            OneClickStart = settings.HcOneClickStart;
            DisableKeysOnGoTo = settings.DisableKeysOnGoTo;
        }

        public string GetButtonClass(string direction) =>
            OneClickStart && ActiveOneClickDir == direction ? "hc-btn hc-active" : "hc-btn";

        // ---- Motion commands -------------------------------------------------

        public void PressDirection(string direction, string ownerId = "")
        {
            var mount = Mount;
            if (mount == null || !DirectionMap.TryGetValue(direction, out var slewDir)) return;

            lock (_sync)
            {
                try
                {
                    var speed = (SlewSpeed)Speed;

                    if (OneClickStart)
                    {
                        if (ActiveOneClickDir == direction)
                        {
                            StopDirection(mount, direction);
                            ActiveOneClickDir = null;
                            StatusMessage = "Stopped";
                        }
                        else
                        {
                            if (ActiveOneClickDir != null)
                                StopDirection(mount, ActiveOneClickDir);
                            mount.HcMoves(speed, slewDir);
                            ActiveOneClickDir = direction;
                            StatusMessage = $"Moving {direction} at speed {Speed}";
                        }
                    }
                    else
                    {
                        mount.HcMoves(speed, slewDir);
                        if (!_held.TryGetValue(direction, out var owners))
                            _held[direction] = owners = new HashSet<string>();
                        owners.Add(ownerId);
                        StatusMessage = $"Moving {direction} at speed {Speed}";
                    }
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Error: {ex.Message}";
                }
            }
        }

        public void ReleaseDirection(string direction, string ownerId = "")
        {
            var mount = Mount;
            if (mount == null || OneClickStart) return;

            lock (_sync)
            {
                try
                {
                    if (_held.TryGetValue(direction, out var owners))
                    {
                        owners.Remove(ownerId);
                        if (owners.Count > 0) return;
                        _held.Remove(direction);
                    }

                    StopDirection(mount, direction);
                    StatusMessage = "Stopped";
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Error: {ex.Message}";
                }
            }
        }

        public void Stop()
        {
            var mount = Mount;
            if (mount == null) return;

            lock (_sync)
            {
                try
                {
                    mount.AbortSlew(speak: false);
                    _held.Clear();
                    ActiveOneClickDir = null;
                    StatusMessage = "Emergency stop";
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Error: {ex.Message}";
                }
            }
        }

        /// <summary>Stops the press-and-hold directions held by one view (it went away or lost its connection).</summary>
        public void ReleaseHeld(string ownerId)
        {
            var mount = Mount;
            lock (_sync)
            {
                var released = new List<string>();
                foreach (var (direction, owners) in _held)
                {
                    if (owners.Remove(ownerId) && owners.Count == 0)
                        released.Add(direction);
                }

                StopDirections(mount, released);
            }
        }

        /// <summary>Stops every press-and-hold direction regardless of owner (shutdown).</summary>
        public void ReleaseAllHeld()
        {
            var mount = Mount;
            lock (_sync)
            {
                StopDirections(mount, _held.Keys.ToList());
            }
        }

        private void StopDirections(MountInstance? mount, List<string> directions)
        {
            foreach (var direction in directions)
                _held.Remove(direction);

            if (mount == null || directions.Count == 0) return;

            foreach (var direction in directions)
            {
                try { StopDirection(mount, direction); }
                catch (Exception ex) { StatusMessage = $"Error: {ex.Message}"; }
            }
            StatusMessage = "Stopped";
        }

        /// <summary>Hand-controller rate in degrees/second for the current <see cref="Speed"/>; null when there is no mount.</summary>
        public double? SpeedRateDegPerSec
        {
            get
            {
                var mount = Mount;
                if (mount == null) return null;
                return Speed switch
                {
                    1 => mount.SlewSpeedOne,
                    2 => mount.SlewSpeedTwo,
                    3 => mount.SlewSpeedThree,
                    4 => mount.SlewSpeedFour,
                    5 => mount.SlewSpeedFive,
                    6 => mount.SlewSpeedSix,
                    7 => mount.SlewSpeedSeven,
                    8 => mount.SlewSpeedEight,
                    _ => null
                };
            }
        }

        // ---- Option commands (persist to mount settings and settings file) ------

        public Task SetSpeedAsync(int value)
        {
            Speed = Math.Clamp(value, 1, 8);
            var mount = Mount;
            if (mount?.Settings != null) mount.Settings.HcSpeed = (SlewSpeed)Speed;
            return PersistAsync(p => p.HcSpeed = ((SlewSpeed)Speed).ToString());
        }

        public Task SetModeAsync(HcMode value)
        {
            Mode = value;
            var mount = Mount;
            if (mount?.Settings != null) mount.Settings.HcMode = Mode;
            return PersistAsync(p => p.HcMode = Mode.ToString());
        }

        public Task SetOneClickStartAsync(bool value)
        {
            OneClickStart = value;
            if (!value)
            {
                lock (_sync)
                {
                    if (ActiveOneClickDir != null)
                    {
                        var mount = Mount;
                        if (mount != null) StopDirection(mount, ActiveOneClickDir);
                        ActiveOneClickDir = null;
                    }
                }
            }

            var m = Mount;
            if (m?.Settings != null) m.Settings.HcOneClickStart = OneClickStart;
            return PersistAsync(p => p.HcOneClickStart = OneClickStart);
        }

        public Task SetDisableKeysOnGoToAsync(bool value)
        {
            DisableKeysOnGoTo = value;
            var mount = Mount;
            if (mount?.Settings != null) mount.Settings.DisableKeysOnGoTo = DisableKeysOnGoTo;
            return PersistAsync(p => p.DisableKeysOnGoTo = DisableKeysOnGoTo);
        }

        private async Task PersistAsync(Action<GreenSwamp.Alpaca.Settings.Models.SkySettings> apply)
        {
            var persisted = _settingsService.GetDeviceSettings(DeviceNumber);
            if (persisted != null)
            {
                apply(persisted);
                await _settingsService.SaveDeviceSettingsAsync(DeviceNumber, persisted);
            }
        }

        private void StopDirection(MountInstance mount, string direction)
        {
            var speed = (SlewSpeed)Speed;
            if (DiagonalStops.TryGetValue(direction, out var stops))
            {
                mount.HcMoves(speed, stops.RaStop);
                mount.HcMoves(speed, stops.DecStop);
            }
            else if (CardinalStops.TryGetValue(direction, out var stop))
            {
                mount.HcMoves(speed, stop);
            }
        }
    }
}
