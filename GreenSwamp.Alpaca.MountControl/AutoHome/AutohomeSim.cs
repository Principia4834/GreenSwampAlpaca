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

using System.Reflection;
using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.Simulator;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;

namespace GreenSwamp.Alpaca.MountControl.AutoHome
{
    public class AutoHomeSim
    {
        private const int MaxSteps = Int32.MaxValue;
        private const int MinSteps = Int32.MinValue;
        private int TripPosition { get; set; }
        private bool HasHomeSensor { get; set; }
        private readonly SkySettings _settings;
        private readonly ICommandQueue<Actions> _mountQueue;
        private readonly MountControl.Mount _mount;

        /// <summary>
        /// auto home for the simulator
        /// </summary>
        /// <param name="settings"></param>
        /// <param name="mountQueue"></param>
        /// <param name="mount"></param>
        public AutoHomeSim(SkySettings settings, ICommandQueue<Actions> mountQueue, MountControl.Mount mount)
        {
            var monitorItem = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = "Start"
            };
            mount.LogMount(monitorItem);
            this._settings = settings;
            _mountQueue = mountQueue;
            _mount = mount;
        }

        /// <summary>
        /// Check for home sensor capability
        /// </summary>
        private void HomeSensorCapabilityCheck()
        {
            HasHomeSensor = false;
            var canHomeCmdA = new GetHomeSensorCapability(_mountQueue.NewId, _mountQueue);
            bool.TryParse(Convert.ToString(_mountQueue.GetCommandResult(canHomeCmdA).Result), out bool hasHome);
            HasHomeSensor = hasHome;
        }

        /// <summary>
        /// Gets the direction to home sensor or if null then TripPosition was set
        /// </summary>
        /// <param name="axis"></param>
        /// <returns></returns>
        private bool? GetHomeSensorStatus(Axis axis)
        {
            var sensorStatusCmd = new CmdHomeSensor(_mountQueue.NewId, _mountQueue, axis);
            var sensorStatus = (int)_mountQueue.GetCommandResult(sensorStatusCmd).Result;
            switch (sensorStatus)
            {
                case MaxSteps:
                    return false;
                case MinSteps:
                    return true;
                default:
                    TripPosition = sensorStatus;
                    return null;
            }
        }

        /// <summary>
        /// Checks for valid home sensor status after a reset
        /// </summary>
        /// <param name="axis"></param>
        /// <returns></returns>
        private bool? GetValidStatus(Axis axis)
        {
            for (var i = 0; i < 2; i++)
            {
                ResetHomeSensor(axis);
                var status = GetHomeSensorStatus(axis);
                // If status is valid, return it
                if (status == true || status == false)
                    return status;
                // If not, slew a small amount and try again
                SlewAxis(1, axis);
            }
            return null;
        }

        /// <summary>
        /// Reset home sensor :Wx080000[0D]
        /// </summary>
        /// <param name="axis"></param>
        private void ResetHomeSensor(Axis axis)
        {
            var reset = new CmdHomeSensorReset(_mountQueue.NewId, _mountQueue, axis);

            var monitorItem = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{reset.Successful}|{axis}"
            };
            _mount.LogMount(monitorItem);
        }

        /// <summary>
        /// Start auto home process per axis with max degrees default at 90
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="offSetDec"></param>
        /// <param name="maxMove"></param>
        /// <returns></returns>
        public AutoHomeResult StartAutoHome(Axis axis, int maxMove = 100, int offSetDec = 0)
        {
            // Reset AutoHomeStop flag before starting
            _mount.AutoHomeStop = false;

            HomeSensorCapabilityCheck();
            if (!HasHomeSensor) return AutoHomeResult.HomeCapabilityCheckFailed;
            _ = new CmdAxisStop(_mountQueue.NewId, _mountQueue, axis);

            if (_mount.Tracking)
            {
                _mount.ApplyTracking(false);
            }

            var totalMove = 0.0;
            // ReSharper disable once RedundantAssignment
            var clockwise = false;
            var startOvers = 0;
            bool? loopStatus = null;

            _mount.AutoHomeProgressBar += 5;
            Alpaca.Mount.Simulator.Settings.AutoHomeAxisX = (int)_settings.AutoHomeAxisX;
            Alpaca.Mount.Simulator.Settings.AutoHomeAxisY = (int)_settings.AutoHomeAxisY;

            // slew away from those that start at home position
            var slewResult = SlewAxis(3.3, axis);
            totalMove += 3.3;
            if (slewResult != AutoHomeResult.Success) return slewResult;

            // 5 degree loops to look for sensor
            for (var i = 0; i <= (maxMove / 5); i++)
            {
                if (_mount.AutoHomeStop) return AutoHomeResult.StopRequested;
                if (totalMove >= maxMove) return AutoHomeResult.HomeSensorNotFound;
                if (startOvers >= 2) return AutoHomeResult.TooManyRestarts;

                var lastStatus = GetValidStatus(axis);

                // check status last loop vs this loop and see if status changed
                if (lastStatus.HasValue && loopStatus.HasValue && lastStatus != loopStatus)
                {
                    // status changed but no detection of home
                    slewResult = SlewAxis(2.7, axis, clockwise);
                    if (slewResult != AutoHomeResult.Success) return slewResult;

                    var deadZoneStatus = GetHomeSensorStatus(axis);
                    if (deadZoneStatus != null)
                    {
                        // should be far enough from the dead zone to start over.
                        i = 0;
                        startOvers++;
                        continue; // start over
                    }
                    break; // found home
                }

                if (lastStatus == null)
                    return _mount.AutoHomeStop ? AutoHomeResult.StopRequested : AutoHomeResult.FailedHomeSensorReset;

                clockwise = lastStatus == true;
                _mount.AutoHomeProgressBar += 1;

                slewResult = SlewAxis(5.0, axis, clockwise);
                if (slewResult != AutoHomeResult.Success) return slewResult;

                totalMove += 5.0;
                var sensorStatus = GetHomeSensorStatus(axis);
                loopStatus = sensorStatus;

                if (sensorStatus != null)
                {
                    if (sensorStatus == lastStatus) continue;

                    slewResult = SlewAxis(7.5, axis, clockwise);
                    if (slewResult != AutoHomeResult.Success) return slewResult;

                    sensorStatus = GetHomeSensorStatus(axis);
                    loopStatus = sensorStatus;
                    if (sensorStatus != null)
                    {
                        i = 0;
                        startOvers++;
                        continue; // start over
                    }
                }
                break; // found home
            }

            if (_mount.AutoHomeStop) return AutoHomeResult.StopRequested;
            if (totalMove >= maxMove) return AutoHomeResult.HomeSensorNotFound;
            if (startOvers >= 2) return AutoHomeResult.TooManyRestarts;

            // slew to detected home
            slewResult = SlewToHome(axis);
            if (slewResult != AutoHomeResult.Success) return slewResult;

            _mount.AutoHomeProgressBar += 5;

            // 3.7 degree slew away from home for a validation move
            slewResult = SlewAxis(3.7, axis);
            if (slewResult != AutoHomeResult.Success) return slewResult;

            var validationStatus = GetValidStatus(axis);
            switch (validationStatus)
            {
                case null:
                    return _mount.AutoHomeStop ? AutoHomeResult.StopRequested : AutoHomeResult.FailedHomeSensorReset;
                case true:
                case false:
                    clockwise = validationStatus.Value;
                    break;
            }

            _mount.AutoHomeProgressBar += 5;

            // slew back over home to validate home position
            slewResult = SlewAxis(5, axis, clockwise);
            if (slewResult != AutoHomeResult.Success) return slewResult;

            var homeStatus = GetHomeSensorStatus(axis);
            switch (homeStatus)
            {
                case null:
                    // home found
                    break;
                case true:
                case false:
                    return AutoHomeResult.HomeSensorNotFound;
            }

            _mount.AutoHomeProgressBar += 5;

            // slew back to remove backlash
            slewResult = SlewAxis(3, axis, !clockwise);
            if (slewResult != AutoHomeResult.Success) return slewResult;

            _mount.AutoHomeProgressBar += 5;

            // slew to home
            slewResult = SlewToHome(axis);
            if (slewResult != AutoHomeResult.Success) return slewResult;

            // Dec offset for side saddles
            if (Math.Abs(offSetDec) > 0 && axis == Axis.Axis2)
            {
                slewResult = SlewAxis(Math.Abs(offSetDec), axis, offSetDec < 0);
                if (slewResult != AutoHomeResult.Success) return slewResult;
            }

            return AutoHomeResult.Success;
        }
        
        /// <summary>
                 /// Slew to home based on TripPosition already being set
                 /// </summary>
                 /// <param name="axis"></param>
        private AutoHomeResult SlewToHome(Axis axis)
        {
            if (_mount.AutoHomeStop) return AutoHomeResult.StopRequested;

            var a = TripPosition / 36000;
            // ToDo AWW replace with proper context - needs change to autohome signature, may need updates for each invocation
            var positions = Axes.MountAxis2Mount(_settings, _mount.AppAxes.X, _mount.AppAxes.Y);
            // The trip position is a raw mount value and SlewSync takes app axes; AxesAppToMount is its own inverse on each axis
            var raw = Axes.AxesAppToMount(positions, _settings);
            switch (axis)
            {
                case Axis.Axis1:
                    raw[0] = a;
                    _mount.SlewSync(Axes.AxesAppToMount(raw, _settings), SlewType.SlewMoveAxis);
                    break;
                case Axis.Axis2:
                    raw[1] = a;
                    _mount.SlewSync(Axes.AxesAppToMount(raw, _settings), SlewType.SlewMoveAxis);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
            }

            _ = new CmdAxisStop(_mountQueue.NewId, _mountQueue, axis);
            //Thread.Sleep(1000);
            return AutoHomeResult.Success;
        }

        /// <summary>
        /// Slews degrees from current position using the goto from the server
        /// </summary>
        /// <param name="degrees"></param>
        /// <param name="direction"></param>
        /// <param name="axis"></param>
        private AutoHomeResult SlewAxis(double degrees, Axis axis, bool direction = false)
        {
            if (_mount.AutoHomeStop) return AutoHomeResult.StopRequested;

            if (_mount.Tracking)
            {
                // ToDo - implement if needed
                // SkyServer.TrackingSpeak = false;
                _mount.ApplyTracking(false);
            }

            // ToDo AWW replace with proper context - needs change to autohome signature, may need updates for each invocation
            var positions = Axes.MountAxis2Mount(_settings, _mount.AppAxes.X, _mount.AppAxes.Y);

            // The simulator home sensor is geometric in raw degrees: true means above the trip point, so move negative.
            // Move in raw degrees and convert back; AxesAppToMount is its own inverse on each axis.
            var raw = Axes.AxesAppToMount(positions, _settings);
            degrees = direction ? -Math.Abs(degrees) : Math.Abs(degrees);

            switch (axis)
            {
                case Axis.Axis1:
                    raw[0] += degrees;
                    _mount.SlewSync(Axes.AxesAppToMount(raw, _settings), SlewType.SlewMoveAxis);
                    break;
                case Axis.Axis2:
                    raw[1] += degrees;
                    _mount.SlewSync(Axes.AxesAppToMount(raw, _settings), SlewType.SlewMoveAxis);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
            }

            _ = new CmdAxisStop(_mountQueue.NewId, _mountQueue, axis);
            return AutoHomeResult.Success;
        }
    }
}