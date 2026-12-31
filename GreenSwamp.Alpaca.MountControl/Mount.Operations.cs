 /* Copyright(C) 2019-2026 Rob Morgan (robert.morgan.e@gmail.com)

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
using GreenSwamp.Alpaca.Mount.AutoHome;
using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.Simulator;
using GreenSwamp.Alpaca.Mount.SkyWatcher;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Shared;
using System.Reflection;
using GreenSwamp.Alpaca.MountControl.AutoHome;

namespace GreenSwamp.Alpaca.MountControl
{
    public partial class Mount
    {
        #region Core Operations

        /// <summary>Stop axes in a normal motion.</summary>
        private void StopAxes()
        {
            if (!IsMountRunning) return;
            AutoHomeStop = true;
            var monitorItem = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{_slewState}"
            };
            LogMount(monitorItem);
            CancelAllAsync();
            PrepareMoveAxisStopChecks();
            _moveAxisActive = false;
            _rateMoveAxes.X = 0.0;
            _rateMoveAxes.Y = 0.0;
            RateRa = 0.0;
            RateDec = 0.0;
            if (!AxesStopValidate())
            {
                switch (Settings.Mount)
                {
                    case MountType.Simulator:
                        SimTasks(MountTaskName.StopAxes);
                        break;
                    case MountType.SkyWatcher:
                        SkyTasks(MountTaskName.StopAxes);
                        break;
                    default:
                        throw new InvalidOperationException();
                }
            }
            _slewState = SlewType.SlewNone;
            Tracking = false;
            TrackingMode = TrackingMode.Off;
            StartMoveAxisStopChecks();
        }

        /// <summary>Abort any active slew with optional start notification — instance version.</summary>
        public void AbortSlew(bool speak, EventWaitHandle? abortSlewStarted = null)
        {
            if (!IsMountRunning)
            {
                abortSlewStarted?.Set();
                return;
            }
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{_slewState}|{Tracking}"
            });
            abortSlewStarted?.Set();
            var tracking = Tracking || _slewState == SlewType.SlewRaDec || _moveAxisActive;
            // Abort path is synchronous for all alignment modes — bypasses the tracking queue
            // to avoid consumer-dispatch latency during an abort.
            ApplyTracking(false);
            if (_slewController != null)
            {
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Information,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Message = "Cancelling SlewController operation"
                });
                // Use RequestCancellation (fire-and-forget signal) rather than
                // CancelCurrentSlewAsync().Wait() — the latter blocks for up to 5 s waiting
                // for HandleCancellationAsync/ForceStopAxesAsync to complete. The explicit
                // SkyTasks(StopAxes) call below already issues the hardware stop directly,
                // so waiting for the background task's own stop path is redundant.
                _slewController.RequestCancellation();
            }
            CancelAllAsync();
            PrepareMoveAxisStopChecks();
            _moveAxisActive = false;
            _rateMoveAxes.X = 0.0;
            _rateMoveAxes.Y = 0.0;
            RateRa = 0.0;
            RateDec = 0.0;
            switch (Settings.Mount)
            {
                case MountType.Simulator:
                    SimTasks(MountTaskName.StopAxes);
                    break;
                case MountType.SkyWatcher:
                    SkyTasks(MountTaskName.StopAxes);
                    break;
                default:
                    throw new InvalidOperationException();
            }
            if (Settings.AlignmentMode == AlignmentMode.AltAz)
            {
                AxesRateOfChange.Reset();
                SkyPredictor.Set(RightAscensionXForm, DeclinationXForm);
            }
            ApplyTracking(tracking);
            StartMoveAxisStopChecks();
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = "AbortSlew completed"
            });
        }

        /// <summary>GoTo park slew — synchronous version.</summary>
        private void GoToPark()
        {
            ApplyTracking(false);
            var ps = _parkSelected;
            if (ps == null || double.IsNaN(ps.X) || double.IsNaN(ps.Y)) return;
            SetParkAxis(ps.Name, ps.X, ps.Y);
            Settings.ParkAxes = [ps.X, ps.Y];
            Settings.ParkName = ps.Name;
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Slew to Park: {ps.Name}|{ps.X}|{ps.Y}"
            });
            SlewSync([ps.X, ps.Y], SlewType.SlewPark, tracking: false);
        }

        /// <summary>Complete park — delegates to InstanceCompletePark.</summary>
        public void CompletePark() => InstanceCompletePark();

        /// <summary>Auto home using mount home sensor — instance version.</summary>
        public async void AutoHomeAsync(int degreeLimit = 100, int offSetDec = 0)
        {
            try
            {
                if (!IsMountRunning) return;
                IsAutoHomeRunning = true;
                LastAutoHomeError = null;
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Information,
                    Method = MonitorLog.GetCurrentMethod(),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = "Started"
                });
                if (degreeLimit < 20) degreeLimit = 100;
                AutoHomeProgressBar = 0;
                var encoderTemp = Settings.Encoders;
                if (Tracking) ApplyTracking(false);
                AutoHomeResult raResult, decResult;
                switch (Settings.Mount)
                {
                    case MountType.Simulator:
                        var autoHomeSim = new AutoHomeSim(Settings, SimQueue!, this);
                        raResult = await Task.Run(() => autoHomeSim.StartAutoHome(Axis.Axis1, degreeLimit));
                        AutoHomeProgressBar = 50;
                        decResult = await Task.Run(() => autoHomeSim.StartAutoHome(Axis.Axis2, degreeLimit, offSetDec));
                        break;
                    case MountType.SkyWatcher:
                        var autoHomeSky = new AutoHomeSky(Settings, SkyQueue!, this);
                        raResult = await Task.Run(() => autoHomeSky.StartAutoHome(Axis.Axis1, degreeLimit));
                        AutoHomeProgressBar = 50;
                        decResult = await Task.Run(() => autoHomeSky.StartAutoHome(Axis.Axis2, degreeLimit, offSetDec));
                        break;
                    default:
                        throw new InvalidOperationException();
                }
                Settings.Encoders = encoderTemp;
                StopAxes();
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Information,
                    Method = MonitorLog.GetCurrentMethod(),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"Complete: {raResult}|{decResult}"
                });
                if (raResult == AutoHomeResult.Success && decResult == AutoHomeResult.Success)
                {
                    // The setting is the raw axis position at the sensor; ReSyncAxes converts from app axes and the conversion is its own inverse
                    var autoHomeRaw = Axes.AxesAppToMount([Settings.AutoHomeAxisX, Settings.AutoHomeAxisY], Settings);
                    ReSyncAxes(new ParkPosition("AutoHome", autoHomeRaw[0], autoHomeRaw[1]), false);
                    Thread.Sleep(1500);
                    // The mount is now synced at the sensor position, so a normal home slew places it at the true home
                    var homeResult = await GoToHome();
                    LogMount($"AutoHome|GoToHome|{homeResult.CanProceed}|{homeResult.ErrorMessage}");
                    if (!homeResult.CanProceed)
                        throw new Exception($"Slew to home failed: {homeResult.ErrorMessage}");
                }
                else if (raResult == AutoHomeResult.StopRequested || decResult == AutoHomeResult.StopRequested)
                {
                    return;
                }
                else
                {
                    string raMsg = GetAutoHomeResultMessage(raResult, "RA");
                    string decMsg = GetAutoHomeResultMessage(decResult, "Dec");
                    var ex = new Exception($"Incomplete: {raMsg} ({raResult}), {decMsg} ({decResult})");
                    LastAutoHomeError = ex;
                    _mountError = ex;
                    throw ex;
                }
            }
            catch (Exception ex)
            {
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Error,
                    Method = MonitorLog.GetCurrentMethod(),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"{ex.Message}|{ex.StackTrace}"
                });
                LastAutoHomeError = ex;
                _mountError = ex;
            }
            finally
            {
                AutoHomeProgressBar = 100;
                IsAutoHomeRunning = false;
            }
        }

        private static string GetAutoHomeResultMessage(AutoHomeResult result, string axisName)
        {
            return result switch
            {
                AutoHomeResult.Success => $"{axisName} homed successfully",
                AutoHomeResult.FailedHomeSensorReset => $"{axisName} failed home sensor reset",
                AutoHomeResult.HomeSensorNotFound => $"{axisName} home sensor not found",
                AutoHomeResult.TooManyRestarts => $"{axisName} too many restarts",
                AutoHomeResult.HomeCapabilityCheckFailed => $"{axisName} home capability check failed",
                AutoHomeResult.StopRequested => $"{axisName} auto home stopped",
                _ => $"{axisName} unknown error",
            };
        }

        /// <summary>Public wrapper — resets axes to home or a named park position.</summary>
        public void ReSync(ParkPosition? parkPosition = null, bool saveParkPosition = true)
            => ReSyncAxes(parkPosition, saveParkPosition);

        /// <summary>Reset axes positions — instance version.</summary>
        private void ReSyncAxes(ParkPosition? parkPosition = null, bool saveParkPosition = true)
        {
            if (!IsMountRunning) return;
            ApplyTracking(false);
            StopAxes();
            double[] position = [_homeAxes.X, _homeAxes.Y];
            var name = "home";
            if (parkPosition != null)
            {
                position = Axes.AxesAppToMount([parkPosition.X, parkPosition.Y], Settings);
                name = parkPosition.Name;
            }
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{name}|{position[0]}|{position[1]}"
            });
            switch (Settings.Mount)
            {
                case MountType.Simulator:
                    SimTasks(MountTaskName.StopAxes);
                    var mq = SimQueue!;
                    _ = new CmdAxisToDegrees(mq.NewId, mq, Axis.Axis1, position[0]);
                    _ = new CmdAxisToDegrees(mq.NewId, mq, Axis.Axis2, position[1]);
                    break;
                case MountType.SkyWatcher:
                    SkyTasks(MountTaskName.StopAxes);
                    var sq = SkyQueue!;
                    _ = new SkySetAxisPosition(sq.NewId, sq, Axis.Axis1, position[0]);
                    _ = new SkySetAxisPosition(sq.NewId, sq, Axis.Axis2, position[1]);
                    break;
                default:
                    throw new InvalidOperationException();
            }
            IgnoreAxisMotion();
            if (parkPosition != null && saveParkPosition)
            {
                _parkSelected = parkPosition;
                GoToPark();
            }
            _hcPrevMoveRa = null;
            _hcPrevMoveDec = null;
        }

        /// <summary>Get default startup positions — instance version of GetDefaultPositions_Internal.</summary>
        private double[] GetDefaultPositions()
        {
            double[] positions = [0, 0];
            var homeAxes = GetHomeAxes(Settings.HomeAxisX, Settings.HomeAxisY);
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Home|{homeAxes.X}|{homeAxes.Y}|{Settings.HomeAxisX}|{Settings.HomeAxisY}"
            });
            if (AtPark)
            {
                if (Settings.AutoTrack)
                {
                    AtPark = false;
                    ApplyTracking(Settings.AutoTrack);
                }
                positions = Axes.AxesAppToMount(Settings.ParkAxes, Settings);
                _parkSelected = GetStoredParkPosition();
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Server,
                    Type = MonitorType.Information,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"Parked,{Settings.ParkName}|{Settings.ParkAxes[0]}|{Settings.ParkAxes[1]}"
                });
            }
            else
            {
                positions = [homeAxes.X, homeAxes.Y];
            }
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Load:{positions[0]}|{positions[1]}"
            });
            return positions;
        }

        /// <summary>Get stored park position from settings — instance version.</summary>
        private ParkPosition GetStoredParkPosition()
            => new(Settings.ParkName, Settings.ParkAxes[0], Settings.ParkAxes[1]);

        /// <summary>Set park axis by coordinates — private instance helper.</summary>
        private void SetParkAxis(string name, double x, double y)
        {
            if (string.IsNullOrEmpty(name)) name = "Empty";
            _parkSelected = new ParkPosition(name, x, y);
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{name}|{x}|{y}"
            });
        }

        /// <summary>Add a new named park position captured from the current mount position.</summary>
        public async Task AddParkPositionAsync(string name)
        {
            if (!IsMountRunning) throw new InvalidOperationException("Mount is not running.");
            name = string.IsNullOrWhiteSpace(name) ? "Park" : name.Trim();

            if (Settings.ParkPositions?.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) == true)
                throw new ArgumentException($"A park position named '{name}' already exists.");

            var park = Axes.MountAxis2Mount(Settings, _appAxes.X, _appAxes.Y) ?? throw new InvalidOperationException("Could not compute mount axis position.");
            var list = new List<ParkPosition>(Settings.ParkPositions ?? [])
            {
                new(name, Math.Round(park[0], 6), Math.Round(park[1], 6))
            };
            Settings.ParkPositions = list;
            await Settings.SaveAsync();
            LogMount($"AddParkPosition|{name}|{park[0]}|{park[1]}");
        }

        /// <summary>Update an existing named park position to the current mount position.</summary>
        public async Task UpdateParkPositionAsync(string name)
        {
            if (!IsMountRunning) throw new InvalidOperationException("Mount is not running.");

            var park = Axes.MountAxis2Mount(Settings, _appAxes.X, _appAxes.Y) ?? throw new InvalidOperationException("Could not compute mount axis position.");
            var list = new List<ParkPosition>(Settings.ParkPositions ?? []);
            var idx = list.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (idx < 0) throw new ArgumentException($"Park position '{name}' not found.");

            list[idx] = new ParkPosition(name, Math.Round(park[0], 6), Math.Round(park[1], 6));
            Settings.ParkPositions = list;
            await Settings.SaveAsync();
            LogMount($"UpdateParkPosition|{name}|{park[0]}|{park[1]}");
        }

        /// <summary>Delete a named park position. Throws if it would leave zero positions.</summary>
        public async Task DeleteParkPositionAsync(string name)
        {
            var list = new List<ParkPosition>(Settings.ParkPositions ?? []);
            if (list.Count <= 1) throw new InvalidOperationException("Cannot delete the last park position.");

            var removed = list.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) throw new ArgumentException($"Park position '{name}' not found.");

            if (string.Equals(ParkSelected?.Name, name, StringComparison.OrdinalIgnoreCase) && list.Count > 0)
                ParkSelected = list[0];

            Settings.ParkPositions = list;
            await Settings.SaveAsync();
            LogMount($"DeleteParkPosition|{name}");
        }

        /// <summary>Start axes slew using SlewController.</summary>
        public void SlewAxes(double primaryAxis, double secondaryAxis, SlewType slewState, bool slewAsync = true)
        {
            if (!IsMountRunning) return;
            if (slewAsync)
                _ = SlewAsync([primaryAxis, secondaryAxis], slewState);
            else
                SlewSync([primaryAxis, secondaryAxis], slewState);
        }

        #endregion
    }
}
