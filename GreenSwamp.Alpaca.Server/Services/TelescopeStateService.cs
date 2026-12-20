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

using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Server.Models;

namespace GreenSwamp.Alpaca.Server.Services
{
    /// <summary>
    /// Service that provides telescope state snapshots for the Blazor UI.
    /// A background loop snapshots every registered device into an internal cache
    /// every 250 ms and then fires <see cref="StateChanged"/>. Subscribers call
    /// <see cref="GetCurrentState"/> to read the pre-built snapshot — no mount
    /// properties are read by the caller.
    /// The loop uses Task.Delay so each iteration only starts after the previous
    /// one fully completes, making re-entrancy structurally impossible.
    /// </summary>
    public class TelescopeStateService : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();

        // Keyed by device number. Replaced atomically each tick; never mutated in place.
        private Dictionary<int, TelescopeStateModel> _cache = [];

        /// <summary>
        /// Fired every ~200 ms after the internal snapshot cache has been refreshed.
        /// </summary>
        public event EventHandler? StateChanged;
        private readonly ActiveDeviceViewRegistry _activeViews;
        private readonly ILogger _diag;
        private readonly AxisRateCalculator _axisRates = new();

        public sealed class TelescopeStateChangedEventArgs(int deviceNumber, string propertyName, TelescopeStateModel state) : EventArgs
        {
            public int DeviceNumber { get; } = deviceNumber;
            public string PropertyName { get; } = propertyName;
            public TelescopeStateModel State { get; } = state;
        }

        public event EventHandler<TelescopeStateChangedEventArgs>? DeviceStateChanged;

        /// <summary>
        /// Initializes a new instance of the <see cref="TelescopeStateService"/> class and starts the background loop.
        /// </summary>
        /// <param name="activeViews"></param>
        /// <param name="loggerFactory"></param>
        public TelescopeStateService(ActiveDeviceViewRegistry activeViews, ILoggerFactory loggerFactory)
        {
            _activeViews = activeViews;
            _diag = loggerFactory.CreateLogger("GS.Diag");
            _ = RunLoopAsync(_cts.Token);
        }

        /// <summary>
        /// Background loop that runs every ~250 ms, snapshots all active devices, and fires <see cref="StateChanged"/>.
        /// </summary>
        /// <param name="ct">Cancellation token to stop the loop.</param>
        /// <returns>A task representing the background loop.</returns>
        private async Task RunLoopAsync(CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    await Task.Delay(250, ct).ConfigureAwait(false);

                    try
                    {
                        var active = _activeViews.GetActiveDeviceNumbers(TimeSpan.FromSeconds(10));
                        if (active.Count == 0)
                        {
                            continue;
                        }

                        var next = new Dictionary<int, TelescopeStateModel>(active.Count);
                        foreach (var dn in active)
                        {
                            var snapshot = BuildSnapshot(dn);
                            snapshot.AxisRateSidereal = _axisRates.Update(dn, snapshot);
                            next[dn] = snapshot;

                            DeviceStateChanged?.Invoke(
                                this,
                                new TelescopeStateChangedEventArgs(dn, nameof(TelescopeStateModel.AxisSteps), snapshot));
                        }

                        _cache = next;

                        StateChanged?.Invoke(this, EventArgs.Empty);
                    }
                    catch (OperationCanceledException) when (ct.IsCancellationRequested)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        // Previously an exception here ended the loop silently (fire-and-forget task).
                        _diag.LogError(ex, "[GS.Diag] TelescopeStateService tick failed");
                    }
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
            }
            // finally
            // {
            //     _diag.LogWarning("[GS.Diag] TelescopeStateService loop EXITED (cancelled={Cancelled})", ct.IsCancellationRequested);
            // }
        }

        /// <summary>
        /// Returns the most recent cached snapshot for the given device number.
        /// Returns an empty model when the device is not registered.
        /// This is always a dictionary lookup — no mount properties are read.
        /// </summary>
        public TelescopeStateModel GetCurrentState(int deviceNumber) =>
            _cache.TryGetValue(deviceNumber, out var cached) ? cached : new TelescopeStateModel();

        /// <summary>
        /// Reads all mount properties and builds a new snapshot.
        /// Called once per device per tick, inside OnTimerTick.
        /// </summary>
        private static TelescopeStateModel BuildSnapshot(int deviceNumber)
        {
            try
            {
                var mount = MountRegistry.GetInstance(deviceNumber);
                if (mount == null) return new TelescopeStateModel();

                return new TelescopeStateModel
                {
                    Altitude = mount.Altitude,
                    Azimuth = mount.Azimuth,
                    Declination = mount.Declination,
                    RightAscension = mount.RightAscension,
                    SideOfPier = mount.SideOfPier,
                    LocalHourAngle = mount.Lha,
                    LocalSiderealTime = mount.SiderealTime,
                    UTCDate = HiResDateTime.UtcNow,
                    LocalDate = DateTime.Now,
                    Slewing = mount.IsSlewing,
                    Tracking = mount.Tracking,
                    LimitsOn = mount.LimitsOn,
                    LimitWarningActive = mount.LimitWarningActive,
                    LimitWarningMessage = mount.LimitWarningMessage,
                    LimitWarningSequence = mount.LimitWarningSequence,
                    AtPark = mount.AtPark,
                    AtHome = mount.AtHome,
                    LimitTriggered = mount.LimitTriggered,
                    IsMountRunning = mount.IsMountRunning,
                    ComPort = mount.Settings.Port ?? string.Empty,
                    ConnectedClientCount = mount.ConnectedClientCount,
                    HasEverBeenConnected = mount.HasEverBeenConnected,
                    ParkSelectedName = mount.ParkSelected?.Name,
                    ParkPositionNames = mount.Settings.ParkPositions?.Select(p => p.Name).ToList() ?? [],
                    TargetRightAscension = mount.TargetRa,
                    TargetDeclination = mount.TargetDec,
                    ActualAxisX = mount.ActualAxisX,
                    ActualAxisY = mount.ActualAxisY,
                    AppAxisX = mount.AppAxisX,
                    AppAxisY = mount.AppAxisY,
                    AxisSteps = mount.Steps ?? new double[2],
                    TrackingRate = mount.Settings.TrackingRate,
                    IsPulseGuidingRa = mount.IsPulseGuidingRa,
                    IsPulseGuidingDec = mount.IsPulseGuidingDec,
                    SlewState = mount.SlewState,
                    LoopCounter = mount.LoopCounter,
                    TimerOverruns = mount.TimerOverruns,
                    LastUpdate = DateTime.UtcNow,
                    ControllerVoltage = mount.ControllerVoltage,
                    LowVoltageEvent = mount.LowVoltageEvent,
                    VoiceActive = mount.Settings.VoiceActive,
                    VoiceName = mount.Settings.VoiceName,
                    VoiceVolume = mount.Settings.VoiceVolume,
                    IsAutoHomeRunning = mount.IsAutoHomeRunning,
                    AutoHomeProgressBar = mount.AutoHomeProgressBar,
                    IsGermanPolarMode = mount.Settings.AlignmentMode == AlignmentMode.GermanPolar,
                    FlipOnNextGoto = mount.FlipOnNextGoto,
                    AutoHomeAxisX = mount.Settings.AutoHomeAxisX,
                    AutoHomeAxisY = mount.Settings.AutoHomeAxisY,
                    StepsPerRevolution = mount.StepsPerRevolution,
                    StepsWormPerRevolution = mount.StepsWormPerRevolution,
                    StepsTimeFreq = mount.StepsTimeFreq,
                    TrackingOffsetRate = mount.TrackingOffsetRate,
                    CanPPec = mount.CanPPec,
                    CanHomeSensor = mount.CanHomeSensor,
                    CanPolarLed = mount.CanPolarLed,
                    CanAdvancedCmdSupport = mount.CanAdvancedCmdSupport,
                    MountName = mount.MountName,
                    MountVersion = mount.MountVersion,
                    Capabilities = mount.Capabilities,
                    SiteLatitude  = mount.Settings.Latitude,
                    SiteLongitude = mount.Settings.Longitude,
                    SiteElevation = mount.Settings.Elevation,
                    AlignmentMode = mount.Settings.AlignmentMode,
                    MountType     = mount.Settings.Mount,
                    PolarMode     = mount.Settings.PolarMode
                };
            }
            catch (Exception)
            {
                return new TelescopeStateModel();
            }
        }



        public void Dispose()
        {
            _cts.Cancel();
            _cts.Dispose();
        }
    }
}
