/* Copyright(C) 2019-2026 Rob  Morgan (robert.morgan.e@gmail.com)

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
using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;
using GreenSwamp.Alpaca.Shared.Transport;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;

namespace GreenSwamp.Alpaca.Mount.SkyWatcher
{
    /// <summary>
    /// Main SkyWatcher class for movements, status, and information.
    /// Based on the original skyWatcher-pacific project 5/31/2011: release C# basic API 1.0
    /// Constructor takes a connected AsCom serial object. if AsCom isn't needed replace with
    /// standard serial object and remove AsCom references. 
    /// </summary>
    public class SkyWatcher
    {
        #region Events
        public event EventHandler LowVoltageEvent; // Low voltage event

        protected virtual void OnLowVoltageEvent(bool state)
        {
            LowVoltageEvent?.Invoke(this, new LowVoltageEventArgs(state));
        }
        #endregion

        #region Fields

        private readonly Commands _commands;
        // 128.9 steps per sidereal second * rads per second = steps per rad second
        private const double LowSpeedMargin = (128 * Constant.SiderealRate);
        //private readonly double[] _slewingSpeed = { 0, 0 }; // store for last used speed in radians
        //private readonly double[] _targetPositions = { 0, 0 }; //  Store for last used target coordinate 
        private readonly double[] _trackingRates = [0, 0];
        private readonly long[] _trackingSpeeds = [0, 0];
        private double[] _factorRadRateToInt = [0, 0];
        private long[] _highSpeedRatio = new long[2];
        private long[] _axisVersion = new long[2];
        private long[] _lowSpeedGotoMargin = new long[2];
        private long[] _breakSteps = new long[2];
        private readonly double[] _stepsPerSecond = new double[2];
        private bool _lowVoltageEventState; // Low voltage event state
        private Action<double[], DateTime>? _stepsCallback;
        private Action<bool>? _pulseGuideRaCallback;
        private Action<bool>? _pulseGuideDecCallback;

        #endregion

        #region Properties

        internal bool IsConnected => _commands.IsConnected;

        private bool _pPecOn;
        internal bool IsPPecOn
        {
            get
            {
                ParseCapabilities();
                return _pPecOn;
            }
            private set => _pPecOn = value;
        }

        private bool _pPecTraining;
        internal bool IsPPecInTrainingOn
        {
            get
            {
                ParseCapabilities();
                return _pPecTraining;
            }
            private set => _pPecTraining = value;
        }
        internal bool DecPulseGoTo { get; set; }
        internal bool AlternatingPPec { get; set; }
        internal bool CanAzEq { get; private set; }
        internal bool CanHomeSensors { get; private set; }
        internal bool CanPPec { get; private set; }
        internal bool CanDualEncoders { get; private set; }
        internal bool CanWifi { get; private set; }
        internal bool CanHalfTrack { get; private set; }
        internal bool CanAxisSlewsIndependent { get; private set; }
        internal bool CanPolarLed { get; private set; }
        private string Capabilities { get; set; }
        private bool LowVoltageEventState { 
            //get => _lowVoltageEventState; not used
            set
            {
                if (value == _lowVoltageEventState) return; // No change
                _lowVoltageEventState = value;
                OnLowVoltageEvent(value);
            }
        }
        internal bool MonitorPulse { private get; set; } = true;
        internal string MountType { get; private set; }
        private int MountNum { get; set; }
        internal string[] MountVersion { get; private set; } = [string.Empty, string.Empty];
        internal bool SouthernHemisphere { private get; set; }
        internal int MinPulseDurationRa { get; set; }
        internal int MinPulseDurationDec { get; set; }

        /// <summary>Alpaca device number stamped onto every MonitorEntry/PulseEntry this instance creates.</summary>
        internal int DeviceNumber
        {
            get => _deviceNumber;
            set
            {
                _deviceNumber = value;
                _commands.DeviceNumber = value;
            }
        }
        private int _deviceNumber;

        #endregion

        #region Server Methods

        /// <summary>
        /// Constructor
        /// </summary>
        internal SkyWatcher()
        {
            _commands = new Commands();
            // _commands.TestSerial();
            MinPulseDurationRa = 20;
            MinPulseDurationDec = 20;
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

        /// <summary>
        /// Set callbacks used to report steps and pulse-guide state to the owning queue instance.
        /// Called by SkyQueueImplementation.InitializeExecutor() during queue start.
        /// </summary>
        internal void SetCallbacks(Action<double[], DateTime>? stepsCallback, Action<bool>? pulseGuideRaCallback, Action<bool>? pulseGuideDecCallback)
        {
            _stepsCallback = stepsCallback;
            _pulseGuideRaCallback = pulseGuideRaCallback;
            _pulseGuideDecCallback = pulseGuideDecCallback;
        }

        /// <summary>
        /// Provide the serial port to the hardware command layer.
        /// Called by SkyQueueImplementation.InitializeExecutor during queue start.
        /// </summary>
        internal void Initialize(ISerialPort serial)
        {
            _commands.Initialize(serial);
        }

        /// <summary>
        /// Set custom gear ratio overrides on the hardware command layer.
        /// Called by SkyQueueImplementation.InitializeExecutor during queue start.
        /// </summary>
        internal void SetCustomGearing(int[] customMount360Steps, double[] customRaWormSteps)
        {
            _commands.SetCustomGearing(customMount360Steps, customRaWormSteps);
        }

        /// <summary>
        /// Allows the new advanced command set to be used instead of old commands.
        /// </summary>
        /// <param name="on"></param>
        internal void AllowAdvancedCommandSet(bool on)
        {
            _commands.AllowAdvancedCommandSet = on;
        }

        /// <summary>
        /// Start tracking based degree rate.  Use for tracking and guiding, not go tos
        /// </summary>
        /// <param name="axis">>Axis.Axis1 or Axis.Axis2</param>
        /// <param name="rate">Rate in degrees per arc sec</param>
        internal void AxisSlew(Axis axis, double rate)
        {
            var monitorItem = new MonitorEntry // Log the slew
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Telescope,
                Category = MonitorCategory.Mount,
                Type = MonitorType.Debug,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"{axis}|{rate}"
            };
            LogMonitor(monitorItem);

            rate = Units.Deg2Rad1(rate);

            if (_commands.SupportAdvancedCommandSet && _commands.AllowAdvancedCommandSet)
            {
                var forward = rate > 0.0; // figures out the direction of motion
                const bool highSpeed = false;

                SetRates(axis, rate);
                _commands.AxisSlew_Advanced(axis, rate);
                _commands.SetSlewing((int)axis, forward, highSpeed); // Set the axis status
            }
            else
            {
                var internalSpeed = Math.Abs(rate); // set up a positive speed
                if (internalSpeed > 500) { internalSpeed = 500; }

                var forward = rate > 0.0; // figures out the direction of motion
                var highSpeed = false;

                // Stop if speed is too slow
                if (internalSpeed <= Constant.SiderealRate / 1000.0)
                {
                    AxisStop(axis);

                    // Wait until the axis stops or counter runs out
                    var stopwatch = Stopwatch.StartNew();
                    var counter = 1;
                    while (stopwatch.Elapsed.TotalMilliseconds <= 3500)
                    {
                        var axesStop = _commands.GetAxisStatus(axis);
                        // Return if the axis has stopped.
                        if (axesStop.FullStop) { break; }
                        // issue new stop
                        if (counter % 5 == 0) { AxisStop(axis); }
                        counter++;
                        Thread.Sleep(25);
                    }
                    return;
                }

                // Calculate and set step period. 
                if (internalSpeed > LowSpeedMargin)
                {
                    internalSpeed /= _highSpeedRatio[(int)axis]; // High speed adjustment
                    highSpeed = true;
                }

                var speedInt = CalculateSpeed(axis, internalSpeed); // Calculate mount speed
                speedInt = Math.Min(speedInt, (long)0x00ffffff); // I command parameter must fit in 24 bits

                SetRates(axis, rate);

                var axesStatus = _commands.GetAxisStatus(axis); // Get axis status

                var rateChangeOnly = axesStatus.Slewing && // In motion slewing
                                     (axesStatus.HighSpeed == highSpeed) && // Not in high speed
                                     !highSpeed && // High speed not required
                                     (axesStatus.SlewingForward == forward); // No direction change

                // Fix 5: If only the rate is changing (no direction or speed mode change), 
                // update speed on-the-fly without stopping the axis
                if (rateChangeOnly)
                {
                    _commands.SetStepSpeed(axis, speedInt); // I: Update speed without stopping
                    return;
                }

                if (axesStatus.FullStop || // Already stopped
                    (axesStatus.HighSpeed != highSpeed) || // Change high speed
                    highSpeed ||
                    (axesStatus.SlewingForward && !forward) || // Change direction 
                    (!axesStatus.SlewingForward && forward) // Change direction
                   )
                {
                    if (!axesStatus.FullStop)
                    {
                        // stop the motor to change motion
                        AxisStop(axis);

                        // Wait until the axis stops or counter runs out
                        var stopwatch = Stopwatch.StartNew();
                        var counter = 1;
                        while (stopwatch.Elapsed.TotalMilliseconds <= 3500)
                        {
                            axesStatus = _commands.GetAxisStatus(axis);
                            // Return if the axis has stopped.
                            if (axesStatus.FullStop) { break; }
                            // issue new stop
                            if (counter % 5 == 0) { AxisStop(axis); }
                            counter++;
                            Thread.Sleep(25);
                        }
                    }

                    // Once stopped start a new motion mode
                    _commands.SetMotionMode(axis, highSpeed ? 3 : 1, forward ? 0 : 1, SouthernHemisphere); // G
                }

                _commands.SetStepSpeed(axis, speedInt); // I Set the axis step count
                if (!rateChangeOnly)
                {
                    StartMotionChecked(axis); // J Start motion
                    _commands.SetSlewing((int)axis, forward, highSpeed); // Set the axis status
                }
            }

            //_slewingSpeed[(int)axis] = rate; //store axis rate
        }

        /// <summary>
        /// Directs a pulse guide command to an axis, hemisphere and tracking rate needs to be set first
        /// </summary>
        /// <param name="axis">Axis 1 or 2</param>
        /// <param name="guideRate">Guide rate degrees, 15.041/3600*.5, negative value denotes direction</param>
        /// <param name="duration">length of pulse in milliseconds, always positive numbers</param>
        /// <param name="backlashSteps">Positive micro steps added for backlash</param>
        /// <param name="token">Token source used to cancel pulse guide operation</param>
        internal void AxisPulse(Axis axis, double guideRate, int duration, int backlashSteps, CancellationToken token)
        {
            Task.Run(() =>
            {
                var datetime = HiResDateTime.UtcNow;
                var monitorItem = new MonitorEntry // setup to log the pulse
                { Datetime = datetime, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Debug, Method = MonitorLog.GetCurrentMethod(), Thread = Environment.CurrentManagedThreadId, Message = $"{axis}|{guideRate}|{duration}|{backlashSteps}|{MinPulseDurationRa}|{MinPulseDurationDec}|{DecPulseGoTo}" };
                LogMonitor(monitorItem);

                var pulseEntry = new PulseEntry // setup to graph the pulse
                { Axis = (int)axis, Duration = duration, Rate = guideRate, Rejected = false, StartTime = datetime, };

                backlashSteps = Math.Abs(backlashSteps);
                var arcSecs = duration / 1000.0 * Math.Abs(guideRate) * 3600.0;

                switch (axis)
                {
                    case Axis.Axis1:
                        _pulseGuideRaCallback?.Invoke(true);
                        var trackingRateRa = _trackingRates[0];    // current speed set from AxisSlew
                        var trackingSpeedRa = _trackingSpeeds[0];   // current speed set from AxisSlew
                        bool changeDirection = false; // change direction of motion
                        bool slewingForward = true; // current axis direction of motion
                        bool wasStopped = false; // axis was at rest before the pulse
                        try
                        {

                            if (backlashSteps > 0) // Convert lash to extra pulse duration in milliseconds
                            {
                                var lashDuration = backlashSteps / _stepsPerSecond[0] / 3600 / Math.Abs(guideRate) * 1000;
                                duration += (int)lashDuration;
                            }

                            if (duration < MinPulseDurationRa)
                            {
                                _pulseGuideRaCallback?.Invoke(false);

                                if (!MonitorPulse) { return; }
                                pulseEntry.Rejected = true;
                                LogPulse(pulseEntry);
                                return;
                            }

                            var rate = SouthernHemisphere ? -Math.Abs(_trackingRates[0]) : Math.Abs(_trackingRates[0]);

                            var radRate = BasicMath.DegToRad(guideRate);
                            var applyRate = rate + radRate;
                            if (Math.Abs(applyRate) < 0.000001)               // When guide rate is 100% check to avoid possible zero                        
                            {                                                // small numbers will mess up the CalculateSpeed.
                                applyRate = Constant.SiderealRate / 1000.0;   // assign a number so mount looks like it's stopped
                            }

                            if (_pPecOn && AlternatingPPec) { SetPPec(Axis.Axis1, false); } // implements the alternating pPEC 

                            // check for cancellation
                            token.ThrowIfCancellationRequested();
                            // Change speed of the R.A. axis
                            if (_commands.SupportAdvancedCommandSet && _commands.AllowAdvancedCommandSet)
                            {
                                _commands.AxisSlew_Advanced(Axis.Axis1, applyRate);
                            }
                            else
                            {
                                var speedInt = CalculateSpeed(Axis.Axis1, applyRate);  // Calculate required mount speed
                                AxisStatus axesStatus = _commands.GetAxisStatus(Axis.Axis1); // Get axis status
                                wasStopped = axesStatus.FullStop;
                                slewingForward = axesStatus.SlewingForward; // Get current direction of motion
                                changeDirection = slewingForward != (applyRate >= 0.0);
                                if (changeDirection) // Need to change direction of motion
                                {
                                    _commands.AxisStop(Axis.Axis1); // Stop axis motion
                                    _commands.SetMotionMode(Axis.Axis1, 1, axesStatus.SlewingForward ? 1 : 0, false);
                                    _commands.SetStepSpeed(Axis.Axis1, speedInt); // :I Send pulse to axis
                                    _commands.StartMotion(Axis.Axis1);
                                }
                                else
                                {
                                    _commands.SetStepSpeed(Axis.Axis1, speedInt); // :I Send pulse to axis
                                }
                            }

                            pulseEntry.StartTime = _commands.LastI1RunTime; // get the last :I start time

                            var raPulseTime = HiResDateTime.UtcNow - pulseEntry.StartTime; // possible use for min pulse duration time
                            var raSpan = duration - raPulseTime.TotalMilliseconds;

                            if (raSpan > 0 && raSpan < duration) // checking duration is met
                            {
                                var sw1 = Stopwatch.StartNew();
                                while (sw1.Elapsed.TotalMilliseconds < raSpan)
                                {
                                    // check for cancellation
                                    token.ThrowIfCancellationRequested();
                                    Thread.Sleep(10);
                                    // if (sw1.ElapsedMilliseconds % 200 == 0) { UpdateSteps(); } // Process positions while waiting
                                }
                                UpdateSteps();
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            monitorItem = new MonitorEntry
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
                            // Restore rate tracking
                            if (_commands.SupportAdvancedCommandSet && _commands.AllowAdvancedCommandSet)
                            {
                                _commands.AxisSlew_Advanced(Axis.Axis1, trackingRateRa);    
                            }
                            else if (wasStopped || trackingSpeedRa < 3)
                            {
                                // No valid tracking speed to restore (a period below 3 is never valid), leave the axis at rest
                                _commands.AxisStop(Axis.Axis1);
                            }
                            else
                            {
                                if (changeDirection)
                                {
                                    _commands.AxisStop(Axis.Axis1); // Stop axis motion
                                    _commands.SetMotionMode(Axis.Axis1, 1, slewingForward ? 0 : 1, false);
                                    _commands.SetStepSpeed(Axis.Axis1, trackingSpeedRa); // :I Send pulse to axis
                                    _commands.StartMotion(Axis.Axis1);
                                }
                                else
                                {
                                    _commands.SetStepSpeed(Axis.Axis1, trackingSpeedRa); // :I set speed back to previous tracking speed
                                }
                            }

                            if (_pPecOn && AlternatingPPec) { SetPPec(Axis.Axis1, true); } // implements the alternating pPEC

                            _pulseGuideRaCallback?.Invoke(false);
                        }
                        break;
                    case Axis.Axis2:
                        _pulseGuideDecCallback?.Invoke(true);
                        //SkyQueue.IsPulseGuidingRa = false;

                        if (DecPulseGoTo)
                        {
                            try
                            {
                                // Turns the pulse into steps and does a goto which is faster than using guide rate
                                var stepsNeeded = (int)(arcSecs * _stepsPerSecond[1]);
                                stepsNeeded += backlashSteps;

                                if (backlashSteps > 0) // Convert lash to pulse duration in milliseconds
                                {
                                    var lashDuration = backlashSteps / _stepsPerSecond[1] / 3600 / Math.Abs(guideRate) * 1000;
                                    duration += (int)lashDuration;
                                }

                                if (stepsNeeded < 1 || duration < MinPulseDurationDec)
                                {
                                    _pulseGuideDecCallback?.Invoke(false);
                                    if (!MonitorPulse) return;
                                    pulseEntry.Rejected = true;
                                    LogPulse(pulseEntry);
                                    return;
                                }

                                if (guideRate < 0)
                                {
                                    stepsNeeded = -stepsNeeded;
                                }

                                pulseEntry.StartTime = HiResDateTime.UtcNow;

                                // check for cancellation
                                token.ThrowIfCancellationRequested();
                                AxisMoveSteps(Axis.Axis2, stepsNeeded);

                                var axesStatus = _commands.GetAxisStatus(Axis.Axis2);
                                if (!axesStatus.FullStop)
                                {
                                    // Wait until the axis stops or counter runs out
                                    var stopwatch = Stopwatch.StartNew();
                                    while (stopwatch.Elapsed.TotalMilliseconds <= 3500)
                                    {
                                        // check for cancellation
                                        token.ThrowIfCancellationRequested();
                                        axesStatus = _commands.GetAxisStatus(Axis.Axis2);
                                        // Return if the axis has stopped.
                                        if (axesStatus.FullStop) { break; }
                                        Thread.Sleep(10);
                                    }
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                monitorItem = new MonitorEntry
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
                                _pulseGuideDecCallback?.Invoke(false);
                            }
                        }
                        else
                        {
                            try
                            {
                                if (backlashSteps > 0) // Convert lash to extra pulse duration in milliseconds
                                {
                                    var lashDuration = Convert.ToInt32(backlashSteps / _stepsPerSecond[1] / 3600 / Math.Abs(guideRate) * 1000);
                                // phd2 will error if pulse doesn't return within 2 seconds.
                                    if (lashDuration > 1000) { lashDuration = 1000; }
                                    duration += lashDuration; // add the lash time to duration
                                }

                                if (duration < MinPulseDurationDec)
                                {
                                    _pulseGuideDecCallback?.Invoke(false);
                                    if (!MonitorPulse) { return; }
                                    pulseEntry.Rejected = true;
                                    LogPulse(pulseEntry);
                                    return;
                                }
                                // check for cancellation
                                token.ThrowIfCancellationRequested();
                                AxisSlew(Axis.Axis2, guideRate); // Send pulse to axis 
                                pulseEntry.StartTime = _commands.LastJ2RunTime; // last :J2 start time
                                var decPulseTime = HiResDateTime.UtcNow - pulseEntry.StartTime; // possible use for min pulse duration time
                                var decSpan = duration - decPulseTime.TotalMilliseconds;

                                if (decSpan > 0 && decSpan < duration) // checking duration is met
                                {
                                    var sw3 = Stopwatch.StartNew();
                                    while (sw3.Elapsed.TotalMilliseconds < decSpan)
                                    {
                                        // check for cancellation
                                        token.ThrowIfCancellationRequested();
                                        Thread.Sleep(10);
//                                      if (sw3.ElapsedMilliseconds % 200 == 0) { UpdateSteps(); } // Process positions while waiting
                                    }
                                    UpdateSteps();
                                }
                            }
                            catch (OperationCanceledException)
                            {
                                monitorItem = new MonitorEntry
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
                                AxisStop(Axis.Axis2);
                                _pulseGuideDecCallback?.Invoke(false);
                            }
                        }
                        break;
                    default:
                    _pulseGuideRaCallback?.Invoke(false);
                    _pulseGuideDecCallback?.Invoke(false);
                        throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
                }

                if (!MonitorPulse) return;
                pulseEntry.Duration = duration;
                LogPulse(pulseEntry);//send to monitor
            }, token);
        }

        /// <summary>
        /// Stop the target axis normally
        /// </summary>
        /// <param name="axis">>Axis.Axis1 or Axis.Axis2</param>
        internal void AxisStop(Axis axis)
        {
            //_slewingSpeed[(int)axis] = 0;
            RunWithStatusCheck(axis, "Stop", () => _commands.AxisStop(axis), status => status.FullStop);
        }

        /// <summary>
        /// Runs a command that changes mount state. If the reply is lost the command may still have run, so read the
        /// axis status once: if the effect is visible accept it, otherwise resend once, then let the failure propagate.
        /// </summary>
        private void RunWithStatusCheck(Axis axis, string name, Action command, Func<AxisStatus, bool> tookEffect)
        {
            try
            {
                command();
            }
            catch (MountControlException ex) when (ex.ErrorCode is ErrorCode.ErrNoResponseAxis1 or ErrorCode.ErrNoResponseAxis2)
            {
                // a failed status read propagates as the failure of this command
                var effective = tookEffect(_commands.GetAxisStatus(axis));
                var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{name}|{axis}|reply lost|{(effective ? "took effect, no resend" : "no effect, resending once")}" };
                LogMonitor(monitorItem);
                if (effective) { return; }
                command();
            }
        }

        /// <summary>
        /// Stop the target axis instantly
        /// </summary>
        /// <param name="axis">>Axis.Axis1 or Axis.Axis2</param>
        internal void AxisStopInstant(Axis axis)
        {
            //_slewingSpeed[(int)axis] = 0;
            RunWithStatusCheck(axis, "StopInstant", () => _commands.AxisStopInstant(axis), status => status.FullStop);
        }

        /// <summary>
        /// Use goto mode to target position
        /// </summary>
        /// <param name="axis">>Axis.Axis1 or Axis.Axis2</param>
        /// <param name="movingSteps">Micro steps to move</param>
        internal void AxisMoveSteps(Axis axis, long movingSteps)
        {
            var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Debug, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{axis}|{movingSteps}" };
            LogMonitor(monitorItem);

            if (_commands.SupportAdvancedCommandSet && _commands.AllowAdvancedCommandSet)
            {
                long targetPositionInSteps = _commands.GetAxisPositionCounter(axis) + movingSteps;
                _commands.AxisSlewTo_Advanced(axis, _commands.StepToAngle(axis, targetPositionInSteps));
            }
            else
            {
                int direction;

                // If there is no increment, return directly.
                if (movingSteps == 0)
                {
                    return;
                }

                // Set moving direction
                if (movingSteps > 0)
                {
                    direction = 0;
                }
                else
                {
                    direction = 1;
                    movingSteps = Math.Abs(movingSteps);
                }

                //Might need to check whether motor has stopped.
                var axesStatus = _commands.GetAxisStatus(axis);
                if (!axesStatus.FullStop)
                {
                    AxisStop(axis);

                    // Wait until the axis stops or counter runs out
                    var stopwatch = Stopwatch.StartNew();
                    var counter = 1;
                    while (stopwatch.Elapsed.TotalMilliseconds <= 3500)
                    {
                        axesStatus = _commands.GetAxisStatus(axis);
                        // Return if the axis has stopped.
                        if (axesStatus.FullStop) { break; }
                        // issue new stop
                        if (counter % 5 == 0) { AxisStop(axis); }
                        counter++;
                        Thread.Sleep(100);
                    }
                }

                _commands.SetMotionMode(axis, 2, direction, SouthernHemisphere); // G: '2' low  speed GOTO mode, '0'  +CW  and Nth Hemisphere
                // Sky Watcher Discovery AzAlt mount seems not to move in either direction if steps is less than 10 - not backlash?
                // Lookup table maps steps in range 0 to 18 to values that will move the mount
                var model = _commands.GetModel();
                if ((movingSteps < 19) && (model[(int)axis] == (int)McModel.StarDiscovery))
                {
                    {
                        int[] lookup = [0, 10, 10, 10, 10, 10, 11, 12, 13, 14, 14, 15, 15, 16, 16, 17, 17, 18, 18];
                        movingSteps = lookup[movingSteps];
                    }
                }
                _commands.SetGotoTargetIncrement(axis, movingSteps); // H:
                _commands.SetBreakPointIncrement(axis, 0); // M: send 0 steps
                StartMotionChecked(axis); // J: Start moving
            }
        }

        /// <summary>
        /// Use goto mode to target position 
        /// </summary>
        /// <param name="axis">>Axis.Axis1 or Axis.Axis2</param>
        /// <param name="targetPosition">Total radians of target position</param>
        internal void AxisGoToTarget(Axis axis, double targetPosition) 
        {
            var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Debug, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{axis}|{targetPosition}" };
            LogMonitor(monitorItem);

            if (_commands.SupportAdvancedCommandSet && _commands.AllowAdvancedCommandSet)
            {
                monitorItem = new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Telescope,
                    Category = MonitorCategory.Mount,
                    Type = MonitorType.Information,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"axis|{axis}|Target|{targetPosition}"
                };
                LogMonitor(monitorItem);

                _commands.AxisSlewTo_Advanced(axis, targetPosition);
                _commands.SetSlewingTo((int)axis, false, false);  // Assume we do not need to care about slewing direction and speed when using advanced command set.
            }
            else
            {
                int direction;

                var curPosition = _commands.GetAxisPosition(axis); // :j Get current position (radians) of the axis.

                // Calculate slewing distance.
                // Note: For EQ mount, Positions[AXIS1] is offset( -PI/2 ) adjusted in GetAxisPosition().
                var movingAngle = targetPosition - curPosition;

                var movingSteps = _commands.AngleToStep(axis, movingAngle);// Convert distance in radian into steps.

                monitorItem = new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Telescope,
                    Category = MonitorCategory.Mount,
                    Type = MonitorType.Information,
                    Method = MethodBase.GetCurrentMethod()?.Name,
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"axis|{axis}|Target|{targetPosition}|curPosition|{curPosition}|movingSteps|{movingSteps}"
                };
                LogMonitor(monitorItem);

                bool forward;
                bool highSpeed;

                // If there is no increment, return directly.
                if (movingSteps == 0)
                {
                    return;
                }

                // Set moving direction
                if (movingSteps > 0)
                {
                    direction = 0;
                    forward = true;
                }
                else
                {
                    direction = 1;
                    movingSteps = Math.Abs(movingSteps);
                    forward = false;
                }

                //Might need to check whether motor has stopped.
                var axesStatus = _commands.GetAxisStatus(axis);
                if (!axesStatus.FullStop)
                {
                    // stop the motor to change motion
                    AxisStop(axis);

                    // Wait until the axis stops or counter runs out
                    var sw = Stopwatch.StartNew();
                    var counter = 1;
                    while (sw.Elapsed.TotalMilliseconds <= 3500)
                    {
                        axesStatus = _commands.GetAxisStatus(axis);
                        // Return if the axis has stopped.
                        if (axesStatus.FullStop) { break; }
                        if (counter % 5 == 0) { AxisStop(axis); }
                        counter++;
                        Thread.Sleep(100);
                    }
                }

                // Check if the distance is long enough to trigger a high speed GOTO.
                if (movingSteps > _lowSpeedGotoMargin[(int)axis])
                {
                    _commands.SetMotionMode(axis, 0, direction, SouthernHemisphere); // :G high speed GOTO slewing 
                    highSpeed = true;
                }
                else
                {
                    _commands.SetMotionMode(axis, 2, direction, SouthernHemisphere); // :G low speed GOTO slewing
                    highSpeed = false;
                }
                // Sky watcher Discovery AzAlt mount seems not to move in either direction if steps is less than 10 - not backlash?
                // Lookup table maps steps in range 0 to 18 to values that will move the mount
                var model =_commands.GetModel();
                if ((movingSteps < 19) && (model[(int)axis] == (int)McModel.StarDiscovery))
                {
                    {
                        int[] lookup = [0, 10, 10, 10, 10, 10, 11, 12, 13, 14, 14, 15, 15, 16, 16, 17, 17, 18, 18];
                        movingSteps = lookup[movingSteps];
                    }
                }
                _commands.SetGotoTargetIncrement(axis, movingSteps); // :H
                _commands.SetBreakPointIncrement(axis, _breakSteps[(int)axis]); // :M
                StartMotionChecked(axis); // :J

                _commands.SetSlewingTo((int)axis, forward, highSpeed);
            }

            //_targetPositions[(int)axis] = targetPosition;
        }

        /// <summary>
        /// Bypass for mount commands
        /// </summary>
        /// <param name="axis">1 or 2</param>
        /// <param name="cmd">The command char set</param>
        /// <param name="cmdData">The data need to send</param>
        /// <param name="ignoreWarnings">ignore serial response issues?</param>
        /// <returns>mount data, null for IsNullOrEmpty</returns>
        /// <example>CmdToMount(1,"X","0003","true")</example>
        internal string? CmdToMount(int axis, string cmd, string cmdData, string ignoreWarnings)
        {
            return  _commands.CmdToMount(axis, cmd, cmdData, ignoreWarnings);
        }

        /// <summary>
        /// Supports the new advanced command set
        /// </summary>
        /// <returns></returns>
        internal bool GetAdvancedCmdSupport()
        {
            return _commands.SupportAdvancedCommandSet;
        }

        /// <summary>
        /// Get axis position in degrees
        /// </summary>
        /// <returns>array in degrees, could return array of NaN if no responses returned</returns>
        internal double[] GetPositionsInDegrees()
        {
            var positions = _commands.GetAxisPositionsNaN();
            if (!double.IsNaN(positions[0])) { positions[0] = Units.Rad2Deg1(positions[0]); }
            if (!double.IsNaN(positions[1])) { positions[1] = Units.Rad2Deg1(positions[1]); }

            return positions;
        }

        /// <summary>
        /// Get axis position in steps
        /// </summary>
        /// <returns>array in steps, could return array of NaN if no responses returned</returns>
        internal double[] GetSteps()
        {
            _commands.TryGetSteps(out var x, out var y);
            return [x, y];
        }

        /// <summary>
        /// T3 gross-corruption guard on the advanced :X10F path: each axis step change between accepted samples must fit
        /// within MaxPlausibleDegPerSecond times the mount-timer interval plus a margin. On by default; set false to disable.
        /// </summary>
        internal bool PlausibilityCheckEnabled { get; set; } = true;

        private const double MaxPlausibleDegPerSecond = 15.0;   // well above any SkyWatcher slew rate; a coarse guard, not a tracker
        private const double PlausibleMarginDeg = 1.0;
        private readonly object _plausibleLock = new();
        private double[] _lastAcceptedSteps = [double.NaN, double.NaN];
        private long _lastAcceptedTimerUs = -1;

        private bool IsPlausible(double x, double y, long timerUs)
        {
            lock (_plausibleLock)
            {
                if (_lastAcceptedTimerUs < 0 || timerUs <= _lastAcceptedTimerUs) { return true; }
                var seconds = (timerUs - _lastAcceptedTimerUs) / 1e6;
                var stepsPerRev = GetStepsPerRevolution();
                double[] now = [x, y];
                for (var i = 0; i < 2; i++)
                {
                    if (double.IsNaN(_lastAcceptedSteps[i])) { continue; }
                    if (!IsStepChangePlausible(now[i] - _lastAcceptedSteps[i], stepsPerRev[i], seconds)) { return false; }
                }
                return true;
            }
        }

        /// <summary>True when a step change fits the coarse slew limit over the interval. Unknown resolution is not judged.</summary>
        internal static bool IsStepChangePlausible(double stepChange, long stepsPerRev, double seconds)
        {
            if (stepsPerRev <= 0) { return true; }
            var limit = (MaxPlausibleDegPerSecond * seconds + PlausibleMarginDeg) * stepsPerRev / 360.0;
            return Math.Abs(stepChange) <= limit;
        }

        /// <summary>
        /// Get axis positions in steps and update the property
        /// </summary>
        /// <returns>array in steps</returns>
        internal void UpdateSteps()
        {
            try
            {
                var pairStatus = _commands.TryGetSteps(out var x, out var y, out var timerUs, out var sampleTimeUtc);
                // a pair discarded for spanning too long is read once more so a position is still published
                if (pairStatus == Commands.TransactionStatus.PairGap) { _commands.TryGetSteps(out x, out y, out timerUs, out sampleTimeUtc); }
                if (double.IsNaN(x) || double.IsNaN(y)) { return; }

                if (PlausibilityCheckEnabled && timerUs >= 0 && !IsPlausible(x, y, timerUs))
                {
                    // one more read; if it also fails the last accepted position is kept and nothing is published
                    _commands.TryGetSteps(out x, out y, out timerUs, out sampleTimeUtc);
                    if (double.IsNaN(x) || double.IsNaN(y)) { return; }
                    if (!IsPlausible(x, y, timerUs))
                    {
                        LogMonitor(new MonitorEntry
                        {
                            Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount,
                            Type = MonitorType.Warning, Method = nameof(UpdateSteps), Thread = Environment.CurrentManagedThreadId,
                            Message = $"Position implausible|{x}|{y}|last {_lastAcceptedSteps[0]}|{_lastAcceptedSteps[1]}"
                        });
                        return;
                    }
                }

                lock (_plausibleLock)
                {
                    _lastAcceptedSteps = [x, y];
                    _lastAcceptedTimerUs = timerUs;
                }
                _stepsCallback?.Invoke([x, y], sampleTimeUtc);
                _commands.ResyncClockIfPending();
            }
            catch (Exception e)
            {
                var monitorItem = new MonitorEntry
                    { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{e.Message}" };
                LogMonitor(monitorItem);
            }
        }

        /// <summary>
        /// Gets axes board versions in a readable format
        /// </summary>
        /// <returns></returns>
        internal string[] GetAxisStringVersions()
        {
            var ret = _commands.GetAxisStringVersions();

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ret[0]}|{ret[1]}" };
            LogMonitor(monitorItem);

            return ret;
        }

        /// <summary>
        /// Gets the long format of the axes board versions
        /// </summary>
        /// <returns></returns>
        internal long[] GetAxisVersions()
        {
            var ret = _commands.GetAxisVersions();

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ret[0]}|{ret[1]}" };
            LogMonitor(monitorItem);

            return ret;
        }

        /// <summary>
        /// Gets a struct of status information from an axis
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns></returns>
        internal AxisStatus GetAxisStatus(Axis axis)
        {
            var axisStatus = _commands.GetAxisStatus(axis);
            LowVoltageEventState = axisStatus.LowVoltageEventState;
            return axisStatus;
        }

        /// <summary>
        /// Gets last struct of status information but does not run a new mount command
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns></returns>
        internal AxisStatus GetCacheAxisStatus(Axis axis)
        {
            return _commands.GetCacheAxisStatus(axis);
        }

        /// <summary>
        /// Get the sidereal rate in step counts
        /// </summary>
        /// <returns></returns>
        internal long GetSiderealRate(Axis axis)
        {
            return _commands.GetSiderealRate(axis);
        }

        /// <summary>
        /// reset the position of an axis
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="newValue">radians</param>
        internal void SetAxisPosition(Axis axis, double newValue)
        {
            _commands.SetAxisPosition(axis, newValue);
        }

        /// <summary>
        /// reset the position of an axis
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="newValue">steps</param>
        internal void SetAxisPositionCounter(Axis axis, int newValue)
        {
            _commands.SetAxisPositionCounter(axis, newValue);
        }

        /// <summary>
        /// Turn on/off individual axis encoders
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on">on=true,off=false</param>
        internal void SetEncoder(Axis axis, bool on)
        {
            if (!CanDualEncoders) { return; }
            _commands.SetEncoders(axis, on);
        }

        /// <summary>
        /// Turn on/off pPEC
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on">on=true,off=false</param>
        internal string? SetPPec(Axis axis, bool on)
        {
            return !CanPPec ? null : _commands.SetPPec(axis, on);
        }

        /// <summary>
        /// Turn on/off training pPEC
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on">on=true,off=false</param>
        internal void SetPPecTrain(Axis axis, bool on)
        {
            if (!CanPPec) { return; }
            _commands.SetPPecTrain(axis, on);
        }

        /// <summary>
        /// Enable or Disable Full Current Low speed
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on">on=true,off=false</param>
        internal void SetFullCurrent(Axis axis, bool on)
        {
            if (!CanHalfTrack) { return; }
            _commands.SetLowSpeedCurrent(axis, on);
        }

        /// <summary>
        /// Loads default settings directly from the mount
        /// </summary>
        internal void LoadDefaultMountSettings()
        {
            _commands.LoadMountDefaults();
            _highSpeedRatio = _commands.GetHighSpeedRatio();
            _axisVersion = _commands.GetAxisVersions();
            _lowSpeedGotoMargin = _commands.GetLowSpeedGotoMargin();
            _factorRadRateToInt = _commands.GetFactorRadRateToInt();
            _breakSteps = _commands.GetBreakSteps();
            ParseCapabilities();
            SetStepsPerSecond();
        }

        #endregion

        #region ScriptCommands

        /// <summary>
        /// Axis Position
        /// </summary>
        /// <param name="axis"></param>
        /// <returns>Degrees</returns>
        internal double GetAxisPosition(Axis axis)
        {
            return Units.Rad2Deg1(_commands.GetAxisPosition(axis));
        }

        /// <summary>
        /// j Gets axis position counter
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="raw">false to subtract 0x00800000</param>
        /// <returns>Cardinal encoder count</returns>
        internal long GetAxisPositionCounter(Axis axis, bool raw = false)
        {
            return _commands.GetAxisPositionCounter(axis, raw);
        }

        /// <summary>
        /// Gets the position and the timestamp
        /// </summary>
        /// <param name="axis"></param>
        /// <returns></returns>
        internal Tuple<double?, DateTime> GetAxisPositionDate(Axis axis)
        {
            if (axis is not (Axis.Axis1 or Axis.Axis2)) { throw new ArgumentOutOfRangeException(nameof(axis), axis, null); }

            // advanced set: one :X10F for both axes, timed by the mount clock (1 us = 10 ticks). Only differences between
            // samples are used, so the clock origin does not matter.
            if (_commands.EffectivePositionSource == Commands.PositionSource.Atomic)
            {
                var status = _commands.TryGetSteps(out var steps1, out var steps2, out var timerUs);
                if (status != Commands.TransactionStatus.Ok || timerUs < 0)
                {
                    throw Commands.StatusException(status == Commands.TransactionStatus.Ok ? Commands.TransactionStatus.BadReply : status, axis, ":X10F", pollRead: true);
                }
                return new Tuple<double?, DateTime>(axis == Axis.Axis1 ? steps1 : steps2, new DateTime(timerUs * 10));
            }

            return axis switch
            {
                Axis.Axis1 => new Tuple<double?, DateTime>(_commands.GetAxisPositionCounter(axis),
                                        _commands.LastJ1RunTime),
                Axis.Axis2 => new Tuple<double?, DateTime>(_commands.GetAxisPositionCounter(axis),
                                        _commands.LastJ2ARunTime),
                _ => throw new ArgumentOutOfRangeException(nameof(axis), axis, null),
            };
        }

        internal double GetControllerVoltage(Axis axis)
        {
            return _commands.GetControllerVoltage(axis);
        }

        internal double GetRampDownRange(Axis axis)
        {
            return _commands.GetRampDownRange(axis);
        }

        internal double GetEncoderCount(Axis axis)
        {
            return _commands.GetEncoderCount(axis);
        }

        internal double GetLastGoToTarget(Axis axis)
        {
            return _commands.GetLastGoToTarget(axis);
        }

        internal long GetLastSlewSpeed(Axis axis)
        {
            return _commands.GetLastSlewSpeed(axis);
        }

        internal long? GetHomePosition(Axis axis)
        {
            return !CanHomeSensors ? ((long?)null).GetValueOrDefault() : _commands.GetHomePosition(axis);
        }

        internal string GetMotorCardVersion(Axis axis)
        {
            _commands.GetAxisVersion(axis);
            var models = _commands.GetModel();
            var versions = _commands.GetAxisStringVersions();

            try
            {
                switch (axis)
                {
                    case Axis.Axis1:
                        MountVersion[0] = versions[0];
                        MountType = GetEnumDescription((McModel)models[0]);
                        MountNum = models[0];
                        break;
                    case Axis.Axis2:
                        MountVersion[1] = versions[1];
                        MountType = GetEnumDescription((McModel)models[1]);
                        MountNum = models[1];
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
                }
            }
            catch (Exception)
            {
                MountVersion = ["99", "99"];
            }

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{MountType}|{MountVersion}|{MountNum}" };
            LogMonitor(monitorItem);

            return MountVersion[(int)axis];
        }

        internal double GetPecPeriod(Axis axis)
        {
            return _commands.GetPecPeriod(axis);
        }

        internal string GetPositionsAndTime(bool raw, string pp = "00000000")
        {
            return _commands.GetPositionsAndTime(raw, pp);
        }

        internal void InitializeAxes()
        {
            _commands.InitializeAxes();

        }

        /// <summary>
        /// G Set the different motion mode
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="func">'0' high speed GOTO slewing,'1' low speed slewing mode,'2' low speed GOTO mode,'3' High slewing mode</param>
        /// <param name="direction">0=forward/right, 1=backward/left</param>
        internal void SetMotionMode(Axis axis, int func, int direction)
        {
            _commands.SetMotionMode(axis, func, direction, SouthernHemisphere);
        }

        internal void StartMotion(Axis axis)
        {
            StartMotionChecked(axis);
        }

        private void StartMotionChecked(Axis axis)
        {
            RunWithStatusCheck(axis, "StartMotion", () => _commands.StartMotion(axis), status => !status.FullStop);
        }

        internal void SetGotoTargetIncrement(Axis axis, long stepsCount)
        {
            _commands.SetGotoTargetIncrement(axis, stepsCount);
        }

        internal void SetStepSpeed(Axis axis, long stepSpeed)
        {
            _commands.SetStepSpeed(axis, stepSpeed);
        }

        internal void SetBreakPointIncrement(Axis axis, long stepsCount)
        {
            _commands.SetBreakPointIncrement(axis, stepsCount);
        }

        /// <summary>
        /// set ST4 guide rate
        /// </summary>
        /// <param name="rate"> 0..4 (1.0, 0.75, 0.50, 0.25, 0.125)</param>
        internal void SetSt4GuideRate(int rate)
        {
            var cmd = rate switch
            {
                0 => 0,
                1 => 1,
                2 => 2,
                3 => 3,
                4 => 4,
                _ => 2,
            };
            _commands.SetSt4GuideRate(cmd);
        }

        /// <summary>
        /// O on/off trigger
        /// </summary>
        /// <param name="port"></param>
        /// <param name="on"></param>
        internal bool SetSnapPort(int port, bool on)
        {
            Axis axis;
            switch (port)
            {
                case 1:
                    axis = Axis.Axis1;
                    break;
                case 2:
                    axis = Axis.Axis2;
                    break;
                default:
                    return false;
            }
            var a = _commands.SetSnapPort(axis, on).Trim();
            return a == "=";
        } 

        internal void SetTargetPosition(Axis axis, double position)
        {
            _commands.SetTargetPosition(axis, position);
        }

        internal void SetPolarLedLevel(Axis axis, int level)
        {
            if (CanPolarLed) { _commands.SetPolarLedLevel(axis, level); }
        }

        /// <summary>
        /// Store the rates to use later 
        /// </summary>
        /// <param name="axis">which axis</param>
        /// <param name="rate">arc seconds in rad</param>
        private void SetRates(Axis axis, double rate)
        {
            if (axis == Axis.Axis1)
            {
                _trackingRates[0] = rate;
                //_trackingSpeeds[0] = CalculateSpeed(Axis.Axis1, rate);
            }
            else
            {
                _trackingRates[1] = rate;
                //_trackingSpeeds[1] = CalculateSpeed(Axis.Axis2, rate);
            }

            if (_commands.SupportAdvancedCommandSet && _commands.AllowAdvancedCommandSet) return;

            if (axis == Axis.Axis1)
            {
                // _trackingRates[0] = rate;
                _trackingSpeeds[0] = CalculateSpeed(Axis.Axis1, rate);
            }
            else
            {
                //  _trackingRates[1] = rate;
                _trackingSpeeds[1] = CalculateSpeed(Axis.Axis2, rate);
            }
        }

        internal void SetHomePositionIndex(Axis axis)
        {
            _commands.SetHomePositionIndex(axis);
        }

        internal long[] GetStepsPerRevolution()
        {
            return _commands.GetStepsPerRevolution();
        }

        internal long[] GetStepTimeFreq()
        {
            return _commands.GetStepTimeFreq();
        }

        internal long[] GetHighSpeedRatio()
        {
            return _commands.GetHighSpeedRatio();
        }

        internal double Get_j(Axis axis, bool raw = false)
        {
            return _commands.Get_j(axis, raw);
        }

        internal long[] GetLowSpeedGotoMargin()
        {
            return _commands.GetLowSpeedGotoMargin();
        }

        internal double[] GetFactorRadRateToInt()
        {
            return _commands.GetFactorRadRateToInt();
        }

        internal double[] GetFactorStepToRad()
        {
            return _commands.GetFactorStepToRad();
        }

        internal string GetCapabilities()
        {
            return Capabilities;
        }

        internal int GetAngleToStep(Axis axis, double angleInRad)
        {
            return _commands.AngleToStep(axis, angleInRad);
        }

        internal double GetStepToAngle(Axis axis, long steps)
        {
            return _commands.StepToAngle(axis, steps);
        }

        #endregion

        #region Methods

        private void SetStepsPerSecond()
        {
            _stepsPerSecond[0] = Convert.ToDouble(GetStepsPerRevolution()[0] / 360.0 / 3600);
            _stepsPerSecond[1] = Convert.ToDouble(GetStepsPerRevolution()[1] / 360.0 / 3600);
        }

        /// <summary>
        /// Used as a multiplier to determine speed for the "I" command
        /// in general divide 1 by radians then multiply by this number 
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="rateInRad"></param>
        /// <returns></returns>
        private long RadSpeedToInt(Axis axis, double rateInRad)
        {
            try
            {
                _factorRadRateToInt = _commands.GetFactorRadRateToInt();
                var r = (rateInRad * _factorRadRateToInt[(int)axis]);
                var a = (long)Math.Round(r, 0, MidpointRounding.AwayFromZero);
                return a;
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                throw;
            }
        }

        /// <summary>
        /// parses status from the q command using =010000
        /// </summary>
        private void ParseCapabilities()
        {
            string? result = _commands.GetCapabilities(Axis.Axis1);
            Capabilities = result;
            if (result == null || result.Contains("!") || result.Length < 3 || !result.Contains("="))
            {
                var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{result}" };
                LogMonitor(monitorItem);
                return;
            }
            if (result.Contains("=")) { result = result.Replace("=", ""); }

            var code = result.ToCharArray();
            for (var i = 0; i < code.Length; i++)
            {
                var b = Enums.GetFlags((StatusBit)uint.Parse(code[i].ToString(), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

                switch (i)
                {
                    case 0:
                        foreach (var item in b)
                        {
                            switch (item)
                            {
                                case StatusBit.None: // 0
                                    IsPPecOn = false;
                                    IsPPecInTrainingOn = false;
                                    break;
                                case StatusBit.A: // 1
                                    IsPPecInTrainingOn = true;
                                    break;
                                case StatusBit.B: // 2
                                    IsPPecOn = true;
                                    break;
                                case StatusBit.C: // 4
                                case StatusBit.D: // 8
                                    //not defined
                                    break;
                            }
                        }
                        break;
                    case 1:
                        foreach (var item in b)
                        {
                            switch (item)
                            {
                                case StatusBit.None: // 0
                                    CanAzEq = false;
                                    CanHomeSensors = false;
                                    CanPPec = false;
                                    CanDualEncoders = false;
                                    break;
                                case StatusBit.A: // 1
                                    CanDualEncoders = true;
                                    break;
                                case StatusBit.B: // 2
                                    CanPPec = true;
                                    break;
                                case StatusBit.C: // 4
                                    CanHomeSensors = true;
                                    break;
                                case StatusBit.D: // 8
                                    CanAzEq = true;
                                    break;
                            }
                        }
                        break;
                    case 2:
                        foreach (var item in b)
                        {
                            switch (item)
                            {
                                case StatusBit.None: // 0
                                    CanWifi = false;
                                    CanHalfTrack = false;
                                    CanPolarLed = false;
                                    CanAxisSlewsIndependent = false;
                                    break;
                                case StatusBit.A: // 1
                                    CanPolarLed = true;
                                    break;
                                case StatusBit.B: // 2
                                    CanAxisSlewsIndependent = true;
                                    break;
                                case StatusBit.C: // 4
                                    CanHalfTrack = true;
                                    break;
                                case StatusBit.D: // 8
                                    CanWifi = true;
                                    break;
                            }
                        }
                        break;
                    case 3:
                    case 4:
                    case 5:
                        //not defined all zeros
                        break;
                }
            }
        }

        /// <summary>
        /// Converts a rate in radians to mount speed
        /// </summary>
        /// <param name="axis">which axis</param>
        /// <param name="rate">rate in radians</param>
        /// <returns></returns>
        private long CalculateSpeed(Axis axis, double rate)
        {
            var speed = Math.Abs(rate);

            // For using function RadSpeedToInt(), change to unit Seconds/Rad.
            // ie sending sidereal as internal speed will calculate how many rads per second
            speed = 1 / speed;

            //Conversion of radians to int which sets the speed in steps
            var speedInt = RadSpeedToInt(axis, speed);

            //Set maximum speed, The lower the number the faster speed
            if (_axisVersion[0] == 0x010600 || _axisVersion[0] == 0x010601)
            {
                // For special MC version.
                speedInt -= 3;
            }

            if (speedInt < 3)
            {
                speedInt = 3;
            }

            return speedInt;
        }

        private static string GetEnumDescription(Enum value)
        {
            var fi = value.GetType().GetField(value.ToString());

            if (fi.GetCustomAttributes(typeof(DescriptionAttribute), false) is DescriptionAttribute[] attributes && attributes.Any())
            {
                return attributes.First().Description;
            }

            return value.ToString();
        }

        #endregion
    }

    [Flags]
    public enum StatusBit
    {
        None = 0,
        A = 1,
        B = 1 << 1,
        C = 1 << 2,
        D = 1 << 3
    }
}

