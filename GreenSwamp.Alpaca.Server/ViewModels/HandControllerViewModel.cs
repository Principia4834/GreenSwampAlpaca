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
        private readonly HashSet<string> _heldDirections = new();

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

        public void PressDirection(string direction)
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
                        _heldDirections.Add(direction);
                        StatusMessage = $"Moving {direction} at speed {Speed}";
                    }
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Error: {ex.Message}";
                }
            }
        }

        public void ReleaseDirection(string direction)
        {
            var mount = Mount;
            if (mount == null || OneClickStart) return;

            lock (_sync)
            {
                try
                {
                    _heldDirections.Remove(direction);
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
                    _heldDirections.Clear();
                    ActiveOneClickDir = null;
                    StatusMessage = "Emergency stop";
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Error: {ex.Message}";
                }
            }
        }

        /// <summary>Stops every press-and-hold direction still held (e.g. the owning view went away).</summary>
        public void ReleaseHeld()
        {
            var mount = Mount;
            lock (_sync)
            {
                if (_heldDirections.Count == 0) return;
                var held = _heldDirections.ToArray();
                _heldDirections.Clear();
                if (mount == null) return;

                foreach (var direction in held)
                {
                    try { StopDirection(mount, direction); }
                    catch (Exception ex) { StatusMessage = $"Error: {ex.Message}"; }
                }
                StatusMessage = "Stopped";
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
