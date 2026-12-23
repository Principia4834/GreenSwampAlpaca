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

using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;
using GreenSwamp.Alpaca.Mount.Commands;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace GreenSwamp.Alpaca.Mount.Simulator
{
    /// <summary>
    /// Actions or commands send to the mount  
    /// </summary>
    public class Actions
    {
        #region Fields

        private readonly IoSerial _ioSerial;
        //private readonly double[] _stepsPerSec = { 0.0, 0.0 };
        //private readonly int[] _revSteps = { 0, 0 };
        private Action<double[], DateTime>? _stepsCallback;
        private Action<bool>? _pulseGuideRaCallback;
        private Action<bool>? _pulseGuideDecCallback;

        #endregion

        #region Properties
        internal static bool IsConnected => IoSerial.IsConnected;
        internal MountInfo MountInfo { get; private set; }
        internal bool MonitorPulse { private get; set; } = true;

        /// <summary>Alpaca device number stamped onto every MonitorEntry/PulseEntry this instance creates.</summary>
        internal int DeviceNumber { get; set; }
        #endregion

        internal Actions()
        {
            _ioSerial = new IoSerial();
        }

        /// <summary>Stamps DeviceNumber on a MonitorEntry and logs it.</summary>
        private void LogMonitor(MonitorEntry entry)
        {
            entry.DeviceNumber = DeviceNumber;
            MonitorLog.LogToMonitor(entry);
        }

        /// <summary>Stamps DeviceNumber on a PulseEntry and logs it.</summary>
        private void LogPulse(PulseEntry entry)
        {
            entry.DeviceNumber = DeviceNumber;
            MonitorLog.LogToMonitor(entry);
        }

        internal void SetCallbacks(Action<double[], DateTime>? stepsCallback, Action<bool>? pulseGuideRaCallback, Action<bool>? pulseGuideDecCallback)
        {
            _stepsCallback = stepsCallback;
            _pulseGuideRaCallback = pulseGuideRaCallback;
            _pulseGuideDecCallback = pulseGuideDecCallback;
        }

        #region Action Commands

        ///// <summary>
        ///// Angle to step
        ///// </summary>
        ///// <param name="axis"></param>
        ///// <param name="angle"></param>
        ///// <returns></returns>
        //internal long AngleToStep(Axis axis, double angle)
        //{
        //    switch (axis)
        //    {
        //        case Axis.Axis1:
        //            return (long)(angle * 36000);
        //        case Axis.Axis2:
        //            return (long)(angle * 36000);
        //        default:
        //            throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
        //    }
        //}

        /// <summary>
        /// Get axes in degrees
        /// </summary>
        /// <returns></returns>
        internal double[] AxesDegrees()
        {
            var x = Convert.ToDouble(_ioSerial.Send($"degrees|{Axis.Axis1}"), CultureInfo.InvariantCulture);

            //put in for capture tracking in charts
            var stepsx = _ioSerial.Send($"steps|{Axis.Axis1}");
            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"steps1|{null}|{stepsx}" };
            LogMonitor(monitorItem);

            var y = Convert.ToDouble(_ioSerial.Send($"degrees|{Axis.Axis2}"), CultureInfo.InvariantCulture);

            //put in for capture tracking in charts
            var stepsy = _ioSerial.Send($"steps|{Axis.Axis2}");
            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"steps2|{null}|{stepsy}" };
            LogMonitor(monitorItem);


            var d = new[] { x, y };
            return d;
        }

        /// <summary>
        /// Get axes in degrees
        /// </summary>
        /// <returns></returns>
        internal void AxesSteps()
        {
            var z = FactorSteps();
            // "degreesx|degreesy|ticks", read as one so the two axes and the time belong together
            var position = _ioSerial.Send("position").Split('|');
            var x = Convert.ToDouble(position[0], CultureInfo.InvariantCulture) * z;
            var sampleTimeUtc = new DateTime(Convert.ToInt64(position[2], CultureInfo.InvariantCulture), DateTimeKind.Utc);

            //put in for capture tracking in charts
            var stepsx = _ioSerial.Send($"steps|{Axis.Axis1}");
            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"steps1|{null}|{stepsx}" };
            LogMonitor(monitorItem);

            var y = Convert.ToDouble(position[1], CultureInfo.InvariantCulture) * z;

            //put in for capture tracking in charts
            var stepsy = _ioSerial.Send($"steps|{Axis.Axis2}");
            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"steps2|{null}|{stepsy}" };
            LogMonitor(monitorItem);

            var d = new[] { x , y };
            _stepsCallback?.Invoke(d, sampleTimeUtc);
        }

        /// <summary>
        /// Slew to target
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="target"></param>
        internal void AxisGoToTarget(Axis axis, double target)
        {
            _ioSerial.Send($"gototarget|{axis}|{target}");
        }

        /// <summary>
        /// Set an axis in degrees
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="degrees"></param>
        internal void AxisToDegrees(Axis axis, double degrees)
        {
            _ioSerial.Send($"setdegrees|{axis}|{degrees}");
        }

        /// <summary>
        /// Send pulse
        /// </summary>
        /// <param name="axis">Axis 1 or 2</param>
        /// <param name="guideRate">>Guide rate degrees, 15.041/3600*.5, negative value denotes direction</param>
        /// <param name="duration">length of pulse in milliseconds, always positive numbers</param>
        /// <param name="token">Token source used to cancel pulse guide operation</param>
        /// <returns></returns>
        internal void AxisPulse(Axis axis, double guideRate, int duration, CancellationToken token)
        {
            Task.Run(() =>
            {
                var arcSecs = duration / 1000.0 * Conversions.Deg2ArcSec(Math.Abs(guideRate));
                bool deltaOk = arcSecs > 0.0002;
                if (axis == Axis.Axis1)
                {
                    _pulseGuideRaCallback?.Invoke(deltaOk);
//                    MountQueue.IsPulseGuidingDec = false;
                }
                else
                {
                    _pulseGuideDecCallback?.Invoke(deltaOk);
//                    MountQueue.IsPulseGuidingRa = false;
                }

                //if (arcSecs < .0002)
                //{
                //    MountQueue.IsPulseGuidingRa = false;
                //    MountQueue.IsPulseGuidingDec = false;
                //}

                // check for cancellation
                token.ThrowIfCancellationRequested();

                // setup to log and graph the pulse
                var pulseEntry = new PulseEntry();
                if (MonitorPulse)
                {
                    pulseEntry.Axis = (int)axis;
                    pulseEntry.Duration = duration;
                    pulseEntry.Rate = guideRate;
                    pulseEntry.StartTime = HiResDateTime.UtcNow;
                    if (duration < 20) pulseEntry.Rejected = true;
                }

                // execute pulse
                var sw = Stopwatch.StartNew();
                try
                {
                    _ioSerial.Send($"pulse|{axis}|{guideRate}");
                    while (sw.Elapsed.TotalMilliseconds < duration)
                    {
                        // check for cancellation
                        token.ThrowIfCancellationRequested();
                        Thread.Sleep(10);
                        //if (sw.ElapsedMilliseconds % 200 == 0) { AxesSteps(); } // Process positions while waiting
                    }
                    AxesSteps();
                }
                catch (OperationCanceledException)
                {
                    var monitorItem = new MonitorEntry
                    {
                        Datetime = HiResDateTime.UtcNow,
                        Device = MonitorDevice.Server,
                        Category = MonitorCategory.Server,
                        Type = MonitorType.Warning,
                        Method = MonitorLog.GetCurrentMethod(),
                        Thread = Environment.CurrentManagedThreadId,
                        Message = $"{axis}|Async operation cancelled"
                    };
                    LogMonitor(monitorItem);
                }
                finally
                {
                    sw.Reset();
                    _ioSerial.Send($"pulse|{axis}|{0}");

                    if (axis == Axis.Axis1)
                    {
                        _pulseGuideRaCallback?.Invoke(false);
                    }
                    else
                    {
                        _pulseGuideDecCallback?.Invoke(false);
                    }

                    if (MonitorPulse)
                    {
                        LogPulse(pulseEntry);
                    }
                }
            }, token);
        }

        /// <summary>
        /// Start axis tracking
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="degrees"></param>
        internal void AxisTracking(Axis axis, double degrees)
        {
            _ioSerial.Send($"tracking|{axis}|{degrees}");
        }

        ///// <summary>
        ///// Slew an axis
        ///// </summary>
        ///// <param name="axis"></param>
        ///// <param name="degrees"></param>
        //internal void AxisSlew(Axis axis, double degrees)
        //{
        //    _ioSerial.Send($"slew|{axis}|{degrees}");
        //}

        /// <summary>
        /// Get axis status
        /// </summary>
        /// <param name="axis"></param>
        /// <returns></returns>
        internal AxisStatus AxisStatus(Axis axis)
        {
            var a = _ioSerial.Send($"axisstatus|{axis}");
            var strings = a.Split('|');
            var b = new AxisStatus()
            {
                //Axis = axis,
                Slewing = Convert.ToBoolean(strings[0]),
                Stopped = Convert.ToBoolean(strings[1]),
                //Tracking = Convert.ToBoolean(strings[2]),
                //Rate = Convert.ToBoolean(strings[3])
            };
            return b;
        }

        /// <summary>
        /// Stop an axis
        /// </summary>
        /// <param name="axis"></param>
        internal void AxisStop(Axis axis)
        {
            _ioSerial.Send($"stop|{axis}");
        }

        /// <summary>
        /// Get axis in steps
        /// </summary>
        /// <returns></returns>
        internal int[] AxisSteps()
        {
            var x = Convert.ToInt32(_ioSerial.Send($"steps|{Axis.Axis1}"), CultureInfo.InvariantCulture);
            var y = Convert.ToInt32(_ioSerial.Send($"steps|{Axis.Axis2}"), CultureInfo.InvariantCulture);
            var i = new[] { x, y};
            return i;
        }

        internal Tuple<double?, DateTime> AxisStepsDt(Axis axis)
        {
            return axis switch
            {
                Axis.Axis1 => new Tuple<double?, DateTime>(Convert.ToInt32(_ioSerial.Send($"steps|{Axis.Axis1}"), CultureInfo.InvariantCulture),
                                        HiResDateTime.UtcNow),
                Axis.Axis2 => new Tuple<double?, DateTime>(Convert.ToInt32(_ioSerial.Send($"steps|{Axis.Axis2}"), CultureInfo.InvariantCulture),
                                        HiResDateTime.UtcNow),
                _ => throw new ArgumentOutOfRangeException(nameof(axis), axis, null),
            };
        }

        /// <summary>
        /// Get factor to covert steps to degrees
        /// </summary>
        /// <returns></returns>
        internal int FactorSteps()
        {
            var x = Convert.ToInt32(_ioSerial.Send($"FactorSteps"), CultureInfo.InvariantCulture);
            return x;
        }

        /// <summary>
        /// Hand control slew
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="degrees"></param>
        internal void HcSlew(Axis axis, double degrees)
        {
            _ioSerial.Send($"hc|{axis}|{degrees}");
            AxesDegrees();
        }

        /// <summary>
        /// Initialize
        /// </summary>
        internal void InitializeAxes()
        {
            _ioSerial.Send("initialize");
            LoadDefaults();
        }

        /// <summary>
        /// Loads mount defaults, both axes are the same size
        /// </summary>
        private void LoadDefaults()
        {
            //steps per revolution
            //var a = Convert.ToInt32(_ioSerial.Send("getrevsteps"));
            //_revSteps[0] = a;
            //_revSteps[1] = a;
            //steps per second
            //var b = Conversions.StepPerArcSec(a);
            //_stepsPerSec[0] = b;
            //_stepsPerSec[1] = b;

            var c = _ioSerial.Send("capabilities");
            var d = c.Split('|');
            var mountInfo = new MountInfo
            {
                //CanAxisSlewsIndependent = Convert.ToBoolean(d[0]),
                //CanAzEq = Convert.ToBoolean(d[1]),
                //CanDualEncoders = Convert.ToBoolean(d[2]),
                //CanHalfTrack = Convert.ToBoolean(d[3]),
                CanHomeSensors = Convert.ToBoolean(d[4]),
                //CanPolarLed = Convert.ToBoolean(d[5]),
                //CanPPec = Convert.ToBoolean(d[6]),
                //CanWifi = Convert.ToBoolean(d[7]),
                //MountName = d[8],
                //MountVersion = d[9]
            };
            MountInfo = mountInfo;
        }

        /// <summary>
        /// home sensor status
        /// </summary>
        /// <param name="axis"></param>
        /// <returns></returns>
        internal int HomeSensor(Axis axis)
        {
            return Convert.ToInt32(_ioSerial.Send($"homesensor|{axis}"), CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// reset home sensor
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="sensorDegrees">Raw axis degrees at which the sensor trips</param>
        internal void HomeSensorReset(Axis axis, double sensorDegrees)
        {
            _ioSerial.Send(string.Create(CultureInfo.InvariantCulture, $"homesensorreset|{axis}|{sensorDegrees}"));
        }

        /// <summary>
        /// Get name
        /// </summary>
        /// <returns></returns>
        internal string MountName()
        {
            return _ioSerial.Send("mountname");
        }

        /// <summary>
        /// Gets version
        /// </summary>
        /// <returns></returns>
        internal string MountVersion(Axis axis)
        {
            var result = _ioSerial.Send("mountversion");

            var first = int.Parse(result.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            var second = int.Parse(result.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return $"{first}.{second:D2}";
        }

        internal void SnapPort(int port, bool on)
        {
            _ioSerial.Send($"snapport|{port}|{on}");
        }

        /// <summary>
        /// Gets Steps Per Revolution
        /// </summary>
        /// <returns></returns>
        internal long Spr()
        {
            return Convert.ToInt32(_ioSerial.Send("spr"), CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Gets Steps Per Worm Revolution
        /// </summary>
        /// <returns></returns>
        internal double Spw()
        {
            return Convert.ToDouble(_ioSerial.Send("spw"), CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// RA & Dec Rates from driver
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="degrees"></param>
        internal void RaDecRate(Axis axis, double degrees)
        {
            _ioSerial.Send($"radecrate|{axis}|{degrees}");
        }

        /// <summary>
        /// set simulator goto rate
        /// </summary>
        /// <param name="rate"></param>
        internal void GotoRate(int rate)
        {
            _ioSerial.Send($"gotorate|{rate}");
        }

        /// <summary>
        /// MoveAxis rates from driver
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="degrees"></param>
        internal void MoveAxisRate(Axis axis, double degrees)
        {
            _ioSerial.Send($"moveaxisrate|{axis}|{degrees}");
        }

        /// <summary>
        /// Shutdown
        /// </summary>
        internal void Shutdown()
        {
            _ioSerial.Send("shutdown");
        }

        #endregion
    }
}
