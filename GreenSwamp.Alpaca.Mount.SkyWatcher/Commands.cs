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
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text;

namespace GreenSwamp.Alpaca.Mount.SkyWatcher
{
    /// <summary>
    /// SkyWatcher Commands class
    /// Based on information from Andrew Johansen and the original skyWatcher-pacific project 5/31/2011: release C# basic API 1.0
    /// Constructor takes a connected serial object. 
    /// </summary>
    public class Commands
    {
        #region Fields

        private const char EndChar = (char)13;                         // Tailing character of command and response.
        private const int MaxSteps = Int32.MaxValue;
        private const int MinSteps = Int32.MinValue;
        private readonly AxisStatus[] _axesStatus = new AxisStatus[2];  // Status and state information for each axis
        private readonly double[] _positions = [0, 0];
        private readonly double[] _factorStepToRad = [0, 0];          // radians per step based on gear ratio
        private readonly double[] _factorRadToStep = [0, 0];          // steps per radian based on gear ratio
        private readonly long[] _breakSteps = new long[2];
        private readonly long[] _stepTimerFreq = new long[2];
        //private readonly double[] _peSteps = new double[2];
        private readonly long[] _axisGearRatios = new long[2];
        private readonly double[] _factorRadRateToInt = [0, 0];
        private readonly long[] _lowSpeedGotoMargin = new long[2];
        private readonly long[] _axisVersion = new long[2];             // Axes versions
        private readonly string[] _axisStringVersion = new string[2];   // Readable string version format
        private readonly int[] _axisModel = new int[2];                 // Mount Model Number
        private readonly long[] _highSpeedRatio = new long[2];          // HiSpeed multiplier  EQ6Pro, AZEeQ5, EQ8 = 16   AZeQ6 = 32
        private const int ThreadLockTimeout = 75; // milliseconds
        private readonly object _syncObject = new();
        private int _conErrCnt;                                         // Number of continuous errors
        private const int ConErrMax = 10; // Max number of allowed continuous failed commands
        private const int MaxCommandAttempts = 5;  // Attempts for a command that is safe to resend
        private const int ResyncQuietTime = 100;                        // ms the line must be quiet before a resend after an abandoned reply
        private const int ResyncMaxTime = 500;                          // ms cap on the quiet-line drain
        private const int ExtraDataWindow = 3;                          // ms to watch for extra data after a valid reply (one character time at 9600 baud plus 2)
        private const int MaxStallRetries = 3;                          // free retries per command after a host stall
        private bool _replyOutstanding;                                 // a command was sent and its CR-terminated reply has not been read
        private bool _trailingData;                                     // data followed the CR of the last frame read
        private int _lineEvents;                                        // incremented on every resync drain, failed attempt or stall retry; a pair spanning a change is discarded
        private const int PairSpanLimitMs = 250;                        // fixed: a pair whose two reads span longer than this is read again; allows for USB hub load, no adaptive tuning
        private const int ReplySpinTime = 20;                           // ms a reply wait spins (yielding) before it falls back to Thread.Sleep(1), which can sleep a whole 15.6 ms timer tick
        private const int BaseTime = 50;                                // ms added to the line time of a request and its reply to give the reply wait
        private const int WaitFloor = 100;                              // ms minimum reply wait
        private const int ReplyGapTime = 50;                            // ms of silence after some reply bytes arrived before the attempt is abandoned
        private const int SuspectLineTime = 2000; // ms after a resync, retry or stall during which every reply gets the extra-data window
        private long _suspectUntilTicks;                                // Environment.TickCount64 until which the line is treated as suspect
        private bool _pairReadActive;                                   // inside TryReadPair: replies always get the extra-data window, because nothing else tells axis 1 from axis 2 on the basic set
        private readonly HashSet<string> _unshapedCommandsLogged = [];  // commands without a reply shape, logged once

        internal enum TransactionStatus { Ok, Timeout, Rejected, LockTimeout, BadReply, BadShape, PairGap, TimerReject }

        /// <summary>Where position samples come from: one :X10F for both axes, :X10003/:X20003 per axis, or :j per axis.</summary>
        internal enum PositionSource { Atomic, SingleAxis, Basic }

        private const int PositionRejectLimit = 3;                   // consecutive rejected or malformed position replies before stepping down

        // :X10F mount timer checks. Every check uses differences between two readings, so clock drift and offset do not matter.
        private const long TimerResetUs = 60_000_000;                // a step back of more than this is a clock reset (power cycle or 0B), not a stale reply
        private const double TimerToleranceMs = 20;                  // slack on the host interval, plus TimerToleranceFraction of it
        private const double TimerToleranceFraction = 0.001;         // 0.1% covers any clock rate difference over long gaps
        private const int TimerRejectLimit = 3;                      // consecutive timer rejects before the baseline is replaced
        private readonly object _timerLock = new();
        private long _lastTimerUs = -1;
        private long _lastTimerSent;
        private long _lastTimerReplied;
        private int _timerRejects;
        private int _positionRejects;

        // Mount clock: set to UTC as Unix microseconds so the time in a :X10F reply is the time of the position
        private static readonly DateTime UnixEpoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        internal static readonly TimeSpan ClockPlausibleTolerance = TimeSpan.FromSeconds(1);     // a mount time further from the PC than this is not used
        internal static readonly TimeSpan ClockResyncThreshold = TimeSpan.FromMilliseconds(100);  // drift beyond the poll's own timing uncertainty that starts a resync
        internal static readonly TimeSpan ClockResyncInterval = TimeSpan.FromSeconds(30);         // least time between clock sets
        private const int ClockProbeCount = 3;                       // :X10B round trips timed before the clock is set
        private const long ClockLow16Max = 0xD900;                   // the mount recommends the low 16 bits of a set time are 0 to 0xD900
        private volatile bool _clockSet;                             // the mount clock holds UTC as Unix microseconds
        private bool _clockWarned;                                   // the implausible clock warning is given once per connection
        private bool _clockLimitLogged;                              // the resync rate limit is logged once until the next set
        private volatile bool _clockResyncPending;                   // drift was seen, resync after the poll that saw it
        private DateTime _lastClockSetUtc = DateTime.MinValue;

        /// <summary>Outcome of one command transaction. Reply is only set when Status is Ok.</summary>
        /// <summary>SentAt is taken as the request finishes writing and RepliedAt as the reply is read, for the successful attempt only (Stopwatch ticks).</summary>
        internal readonly record struct TransactionResult(TransactionStatus Status, string Reply, long SentAt = 0, long RepliedAt = 0);
        private readonly int[] _stepsPerRev = [0, 0];                 // From mount :a or :X0002
        private readonly int[] _resolutionFactor = [1, 1];            // Step division factor from :a and :X0002
        private ISerialPort _serial;
        private int[] _customMount360Steps = [0, 0];                  // Custom gear ratio overrides per axis
        private double[] _customRaWormSteps = [0, 0];                 // Custom worm step overrides per axis

        #endregion

        #region Properties

        public DateTime LastI1RunTime { get; private set; }
        public DateTime LastJ1RunTime { get; private set; }
        public DateTime LastJ2ARunTime { get; private set; }
        public DateTime LastJ2RunTime { get; private set; }
        private bool MountConnected { get; set; }

        /// <summary>
        /// Quick check to see if serial is connected and mount is receiving and sending data
        /// </summary> 
        internal bool IsConnected => (_serial?.IsOpen == true) && MountConnected;

        /// <summary>
        /// Indicate whether the motor controller supports advanced command set (Firmware version 3.22.xx or above)
        /// </summary> 
        public bool SupportAdvancedCommandSet { get; private set; }

        /// <summary>
        /// Indicate whether the advanced command set is allowed to be used
        /// </summary> 
        public bool AllowAdvancedCommandSet { get; set; }

        /// <summary>Alpaca device number stamped on every MonitorEntry created by this Commands instance.</summary>
        internal int DeviceNumber { get; set; }

        /// <summary>Line speed in bits per second, 0 if unknown. Set by Initialize.</summary>
        internal int LineBitRate { get; set; }

        #endregion

        #region Methods

        public Commands() { }

        /// <summary>Stamps DeviceNumber on a MonitorEntry and logs it.</summary>
        private void LogMonitor(MonitorEntry entry)
        {
            entry.DeviceNumber = DeviceNumber;
            MonitorLog.LogToMonitor(entry);
        }

        /// <summary>
        /// Provide the serial port; called by SkyWatcher. Initialize after queue creation.
        /// </summary>
        internal void Initialize(ISerialPort serial)
        {
            _serial = serial;
            LineBitRate = serial is System.IO.Ports.SerialPort sp ? sp.BaudRate : 0;
            if (_serial?.IsOpen == true)
            {
                //Serial.DataReceived += DataReceived;
                //Serial.ErrorReceived += ErrorReceived;
                //Serial.PinChanged += PinReceived;
                MountConnected = true;
            }
        }

        /// <summary>
        /// Set custom gear ratio overrides; called by SkyWatcher.SetCustomGearing during executor initialisation.
        /// </summary>
        internal void SetCustomGearing(int[] customMount360Steps, double[] customRaWormSteps)
        {
            if (customMount360Steps != null) _customMount360Steps = customMount360Steps;
            if (customRaWormSteps != null) _customRaWormSteps = customRaWormSteps;
        }

        /// <summary>
        /// Load settings from the mount
        /// </summary>
        internal void LoadMountDefaults()
        {
            MountConnected = true;
            GetAxisVersion(Axis.Axis2);
            GetAxisVersion(Axis.Axis1); // last so the primary axis sets the advanced command set flag
            //calculate resolution needed
            GetResolutionFactors();
            // Inquire Gear Rate
            GetStepsPerRevolution(Axis.Axis1);
            GetStepsPerRevolution(Axis.Axis2);
            // Inquire motor high speed ratio
            GetTimerInterruptFreq(Axis.Axis1);
            GetTimerInterruptFreq(Axis.Axis2);
            // Inquire motor high speed ratio
            GetHighSpeedRatio(Axis.Axis1);
            GetHighSpeedRatio(Axis.Axis2);
            //
            InitializeAxes();
            // Inquire Axis Position
            ProbePositionSource();
            // Atomic position reads report the mount time of each position, which needs the mount clock to be UTC
            SetMountClock();
            GetStartupPosition(Axis.Axis1);
            GetStartupPosition(Axis.Axis2);
            // encoders
            LogEncoderCount(Axis.Axis1);
            LogEncoderCount(Axis.Axis2);
            // These two LowSpeedGotoMargin are calculate from slewing for 5 seconds in 128x sidereal rate
            _lowSpeedGotoMargin[(int)Axis.Axis1] = (long)(640 * Constant.SiderealRate * _factorRadToStep[(int)Axis.Axis1]);
            _lowSpeedGotoMargin[(int)Axis.Axis2] = (long)(640 * Constant.SiderealRate * _factorRadToStep[(int)Axis.Axis2]);
            // Default break steps
            _breakSteps[(int)Axis.Axis1] = 3500;
            _breakSteps[(int)Axis.Axis2] = 3500;
        }

        /// <summary>
        /// Common readable format for the axes versions
        /// </summary>
        /// <returns></returns>
        internal string[] GetAxisStringVersions()
        {
            return (string[])_axisStringVersion.Clone();
        }

        /// <summary>
        /// Long format of axes versions
        /// </summary>
        /// <returns></returns>
        internal long[] GetAxisVersions()
        {
            return (long[])_axisVersion.Clone();
        }

        /// <summary>
        /// int of model number
        /// </summary>
        /// <returns></returns>
        internal int[] GetModel()
        {
            return (int[])_axisModel.Clone();
        }

        /// <summary>
        /// Gear ratios
        /// </summary>
        /// <returns></returns>
        internal long[] GetStepsPerRevolution()
        {
            return (long[])_axisGearRatios.Clone();
        }

        /// <summary>
        /// Time Frequency per step
        /// </summary>
        /// <returns></returns>
        internal long[] GetStepTimeFreq()
        {
            return (long[])_stepTimerFreq.Clone();
        }

        /// <summary>
        /// High Speed ratio
        /// </summary>
        /// <returns></returns>
        internal long[] GetHighSpeedRatio()
        {
            return (long[])_highSpeedRatio.Clone();
        }

        /// <summary>
        /// margin to move from high speed to low speed
        /// </summary>
        /// <returns></returns>
        internal long[] GetLowSpeedGotoMargin()
        {
            return (long[])_lowSpeedGotoMargin.Clone();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
        internal double[] GetFactorRadRateToInt()
        {
            return (double[])_factorRadRateToInt.Clone();
        }

        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
        internal double[] GetFactorStepToRad()
        {
            return (double[])_factorStepToRad.Clone();
        }

        /// <summary>
        /// Break Steps
        /// </summary>
        /// <returns></returns>
        internal long[] GetBreakSteps()
        {
            return (long[])_breakSteps.Clone();
        }

        /// <summary>
        /// Updates an axis status for slew movements
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="forward"></param>
        /// <param name="highSpeed"></param>
        internal void SetSlewing(int axis, bool forward, bool highSpeed)
        {
            _axesStatus[axis].SetSlewing(forward, highSpeed);
        }

        /// <summary>
        /// Updates an axis status for goto movements
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="forward"></param>
        /// <param name="highSpeed"></param>
        internal void SetSlewingTo(int axis, bool forward, bool highSpeed)
        {
            _axesStatus[axis].SetSlewingTo(forward, highSpeed);
        }

        /// <summary>
        /// return the last known status without polling the mount
        /// </summary>
        /// <param name="axis"></param>
        /// <returns></returns>
        internal AxisStatus GetCacheAxisStatus(Axis axis)
        {
            return _axesStatus[(int)axis];
        }

        #endregion

        #region Commands

        /// <summary>
        /// calculates the correct resolution needed to factor the advanced set into the correct steps and speeds
        /// </summary>
        private void GetResolutionFactors()
        {
            string response, msg;
            MonitorEntry monitorItem;
            var newMsg = $"Adv:N/A;N/A";
            long[] revOld = [0, 0];
            long[] revNew = [0, 0];

            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                // New
                response = CmdToMount(Axis.Axis1, 'X', "0002");
                revNew[0] = String32ToInt(response, true, 1);
                msg = $":X10002|{response}";
                monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = msg };
                LogMonitor(monitorItem);

                response = CmdToMount(Axis.Axis2, 'X', "0002");
                revNew[1] = String32ToInt(response, true, 1);
                msg = $":X20002|{response}";
                monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = msg };
                LogMonitor(monitorItem);

                newMsg = $"Adv:{revNew[0]};{revNew[1]}";
            }

            // Old
            response = CmdToMount(Axis.Axis1, 'a', null);
            revOld[0] = StringToLong(response);
            if ((_axisVersion[0] & 0x0000FF) == 0x80) { revOld[0] = 0x162B97; } // for 80GT mount
            if ((_axisGearRatios[0] & 0x0000FF) == 0x82) { revOld[0] = 0x205318; } // for 114GT mount
            msg = $":a1|{response}";
            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = msg };
            LogMonitor(monitorItem);

            response = CmdToMount(Axis.Axis2, 'a', null);
            revOld[1] = StringToLong(response);
            if ((_axisVersion[1] & 0x0000FF) == 0x80) { revOld[1] = 0x162B97; } // for 80GT mount
            if ((_axisGearRatios[1] & 0x0000FF) == 0x82) { revOld[1] = 0x205318; } // for 114GT mount
            msg = $":a2|{response}";
            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = msg };
            LogMonitor(monitorItem);

            // default _resolutionFactor is already set to 1
            if (revOld[0] > 0) { _resolutionFactor[0] = (int)(revNew[0] / revOld[0]); }
            if (_resolutionFactor[0] == 0) { _resolutionFactor[0] = 1; } //make sure its not 0

            if (revOld[1] > 0) { _resolutionFactor[1] = (int)(revNew[1] / revOld[1]); }
            if (_resolutionFactor[1] == 0) { _resolutionFactor[1] = 1; } //make sure it's not 0

            // log
            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{newMsg}|Old:{revOld[0]};{revOld[1]}|Factor:{_resolutionFactor[0]};{_resolutionFactor[1]}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// a or X0002 Steps Per Revolution 
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        private void GetStepsPerRevolution(Axis axis)
        {
            string response, msg;
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                response = CmdToMount(axis, 'X', "0002");    //0x02(�02�): Resolution of the axis (Counts per revolution)
                var gearRatio = String32ToInt(response, true, _resolutionFactor[(int)axis]);
                msg = axis == Axis.Axis1 ? ":X10002" : ":X20002";
                switch (axis)
                {
                    case Axis.Axis1:
                        _stepsPerRev[0] = gearRatio;
                        if (_customMount360Steps[0] > 0) { gearRatio = _customMount360Steps[0]; } //Setup for custom :a
                        _axisGearRatios[0] = gearRatio;
                        break;
                    case Axis.Axis2:
                        _stepsPerRev[1] = gearRatio;
                        if (_customMount360Steps[1] > 0) { gearRatio = _customMount360Steps[1]; } //Setup for custom :a
                        _axisGearRatios[1] = gearRatio;
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
                }

                _factorRadToStep[(int)axis] = gearRatio / (2 * Math.PI);
                _factorStepToRad[(int)axis] = 2 * Math.PI / gearRatio;
            }
            else
            {
                msg = axis == Axis.Axis1 ? ":a1" : ":a2";
                response = CmdToMount(axis, 'a', null);
                var gearRatio = StringToLong(response);
                // There is a issue in the earlier version firmware(Before 2.00) of motor controller MC001.
                // Overwrite the GearRatio reported by the MC for 80GT mount and 114GT mount.
                if (axis == Axis.Axis1)
                {
                    if ((_axisVersion[0] & 0x0000FF) == 0x80)
                    {
                        gearRatio = 0x162B97; // for 80GT mount
                    }
                    if ((_axisGearRatios[0] & 0x0000FF) == 0x82)
                    {
                        gearRatio = 0x205318; // for 114GT mount
                    }
                    _stepsPerRev[0] = (int)gearRatio;
                    if (_customMount360Steps[0] > 0) { gearRatio = _customMount360Steps[0]; } //Setup for custom :a
                    _axisGearRatios[0] = gearRatio;
                }
                else
                {
                    if ((_axisVersion[1] & 0x0000FF) == 0x80)
                    {
                        gearRatio = 0x162B97; // for 80GT mount
                    }
                    if ((_axisVersion[1] & 0x0000FF) == 0x82)
                    {
                        gearRatio = 0x205318; // for 114GT mount
                    }
                    _stepsPerRev[1] = (int)gearRatio;
                    if (_customMount360Steps[1] > 0) { gearRatio = _customMount360Steps[1]; } //Setup for custom :a
                    _axisGearRatios[1] = gearRatio;
                }
                _factorRadToStep[(int)axis] = gearRatio / (2 * Math.PI);
                _factorStepToRad[(int)axis] = 2 * Math.PI / gearRatio;
            }
            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{msg}|{response}|{_stepsPerRev[(int)axis]}|Custom:{_customMount360Steps[(int)axis]}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// b Inquire Timer Interrupt Freq ":b1".
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        private void GetTimerInterruptFreq(Axis axis)
        {
            var response = CmdToMount(axis, 'b', null);

            var timeFreq = StringToLong(response);
            _stepTimerFreq[(int)axis] = timeFreq;

            _factorRadRateToInt[(int)axis] = _stepTimerFreq[(int)axis] / _factorRadToStep[(int)axis];

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{(axis == Axis.Axis1 ? ":b1" : ":b2")}|{response}|{timeFreq}|{_factorRadRateToInt[(int)axis]}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// c micro steps from target where the ramp down process begins
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal double GetRampDownRange(Axis axis)
        {
            var response = CmdToMount(axis, 'c', null);
            var responseString = StringToLong(response);
            return responseString;
        }

        /// <summary>
        /// d Get Current Encoder count
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal double GetEncoderCount(Axis axis)
        {
            var response = CmdToMount(axis, 'd', null);
            var responseString = StringToLong(response);
            return responseString;
        }

        /// <summary>
        /// d Get Current Encoder count and log it to monitor
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        private void LogEncoderCount(Axis axis)
        {
            var response = CmdToMount(axis, 'd', null);
            var responseString = StringToLong(response);
            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{(axis == Axis.Axis1 ? ":d1" : ":d2")}|{response}|{responseString}" };
            LogMonitor(monitorItem);
        }

        private static readonly Version AzgTiAdvancedSetSupportedVersion = new(3, 40);

        /// <summary>
        /// e or X0005 Gets version of the axis
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal void GetAxisVersion(Axis axis)
        {
            string response, mountVersion, msg;
            int intVersion, first, second, mountModel;

            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                response = CmdToMount(axis, 'X', "0005");    //0x05(�05�): MountID and motor controller firmware Version
                var d = response.Substring(3, 6);
                var b = String32ToInt(d, false, 1);
                intVersion = b;
                //example =23032700
                // 2 digit - mount id
                // 2 digits major version
                // 2 digits minor version
                // + 00
                first = int.Parse(response.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                second = int.Parse(response.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                mountModel = int.Parse(response.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                mountVersion = $"{first}.{second:D2}";
                msg = axis == Axis.Axis1 ? ":X10005" : ":X20005";
            }
            else
            {
                response = CmdToMount(axis, 'e', null);
                var tmpInt = Convert.ToInt32(StringToLong(response));
                intVersion = ((tmpInt & 0xFF) << 16) | ((tmpInt & 0xFF00)) | ((tmpInt & 0xFF0000) >> 16);
                //example =032723
                first = int.Parse(response.Substring(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                second = int.Parse(response.Substring(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                mountModel = int.Parse(response.Substring(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                mountVersion = $"{first}.{second:D2}";
                msg = axis == Axis.Axis1 ? ":e1" : ":e2";
            }

            if (axis == Axis.Axis1)
            {
                _axisStringVersion[0] = mountVersion;
                _axisVersion[0] = intVersion;
                _axisModel[0] = mountModel;

                var version = new Version(first, second);
                // Exclude AZ GTI in EQ mode prior version 3.40
                if (mountModel == 165 && version < AzgTiAdvancedSetSupportedVersion)
                {
                    SupportAdvancedCommandSet = false;
                }
                // SW recommends no support for single axis trackers 0x07, 0x08, 0x0A, and 0x0F
                // "Star Adventurer Mount" advanced firmware 3.130.07 exclude
                else if (intVersion == 0x038207)
                {
                    SupportAdvancedCommandSet = false;
                }
                else if (intVersion > 0x032200)  //205312
                {
                    SupportAdvancedCommandSet = true;
                }
                else
                {
                    SupportAdvancedCommandSet = false;
                }
            }
            else
            {
                // The secondary axis version is not used for the advanced command set check; newer mounts use it for the WiFi version
                _axisStringVersion[1] = mountVersion;
                _axisVersion[1] = intVersion;
                _axisModel[1] = mountModel;
            }

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{msg}|{response}|{_axisStringVersion[(int)axis]}|Advanced:{SupportAdvancedCommandSet}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// f / X 0001 Get the target axis's status as a struct including low voltage event state.
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns></returns>
        internal AxisStatus GetAxisStatus(Axis axis)
        {
            string response;
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                response = CmdToMount(axis, 'X', "0001");
                if (string.IsNullOrEmpty(response)) { throw NoResponse(axis); }
                var val = String32ToInt(response, true, 1);
                if (IsBitSet(val, 0))
                {
                    _axesStatus[(int)axis].FullStop = false;
                    _axesStatus[(int)axis].Slewing = true;
                    _axesStatus[(int)axis].SlewingTo = true;
                    _axesStatus[(int)axis].SlewingForward = true;
                }
                else
                {
                    _axesStatus[(int)axis].FullStop = true;
                    _axesStatus[(int)axis].Slewing = false;
                    _axesStatus[(int)axis].SlewingTo = false;
                    _axesStatus[(int)axis].StepSpeed = "*";
                }

                _axesStatus[(int)axis].Response = response;
                _axesStatus[(int)axis].TrajectoryMode = IsBitSet(val, 2);
                _axesStatus[(int)axis].HighSpeed = false;
                _axesStatus[(int)axis].Initialized = IsBitSet(val, 6);
                _axesStatus[(int)axis].LowVoltageEventState = IsBitSet(val, 10); // x4xx is low voltage event state
                return _axesStatus[(int)axis];
            }

            response = CmdToMount(axis, 'f', null);
            if (response == null || response.Length < 4) { throw NoResponse(axis); }

            //check if at full stop = 1
            if ((response[2] & 0x01) == 0)
            {
                _axesStatus[(int)axis].FullStop = true;
                _axesStatus[(int)axis].Slewing = false;
                _axesStatus[(int)axis].SlewingTo = false;
                _axesStatus[(int)axis].StepSpeed = "*";
            }
            else
            {
                // Axis is running
                _axesStatus[(int)axis].FullStop = false;
                _axesStatus[(int)axis].Slewing = (response[1] & 0x01) != 0;
                _axesStatus[(int)axis].SlewingTo = (response[1] & 0x01) == 0;
            }

            _axesStatus[(int)axis].Response = response;
            _axesStatus[(int)axis].SlewingForward = (response[1] & 0x02) == 0;
            _axesStatus[(int)axis].HighSpeed = (response[1] & 0x04) != 0;
            _axesStatus[(int)axis].Initialized = (response[3] & 1) == 1;
            _axesStatus[(int)axis].TrajectoryMode = false;
            _axesStatus[(int)axis].LowVoltageEventState = (response[3] & 0x04) == 4; // Set low voltage event status
            return _axesStatus[(int)axis];
        }

        /// <summary>
        /// Retrieves the current voltage level of the controller using :qx030000.
        /// </summary>
        /// <remarks>This method is intended to obtain the voltage level of the controller for diagnostic
        /// or monitoring purposes. The voltage value may vary depending on the controller's operational
        /// state.</remarks>
        internal double GetControllerVoltage(Axis axis)
        {
            const string szCmd = "030000";
            var response = CmdToMount(axis, 'q', szCmd);
            if (string.IsNullOrEmpty(response)) return double.NaN;
            var voltage = StringToLong(response) / 100.0; // Convert to volts
            return voltage;
        }

        /// <summary>
        /// g Inquire High Speed Ratio, EQ6Pro, AZeQ5, EQ8 = 16   AZeQ6 = 32
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        private void GetHighSpeedRatio(Axis axis)
        {
            var response = CmdToMount(axis, 'g', null);
            var highSpeedRatio = StringToLong(response);
            _highSpeedRatio[(int)axis] = highSpeedRatio;

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{(axis == Axis.Axis1 ? ":g1" : ":g2")}|{response}|{highSpeedRatio}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// h Get Current "goto" target
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal double GetLastGoToTarget(Axis axis)
        {
            var response = CmdToMount(axis, 'h', null);
            var responseString = StringToLong(response);
            return responseString;
        }

        /// <summary>
        /// i or X0007 Get last "slew" speed
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="oldI">force old i: command</param>
        internal long GetLastSlewSpeed(Axis axis, bool oldI = true)
        {
            string response;
            long iSpeed;
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet && !oldI)
            {
                response = CmdToMount(axis, 'X', "0007");    // 0x07(�07�): Current slewing speed in ticks /1024 seconds
                iSpeed = String32ToInt(response, true, _resolutionFactor[(int)axis]);
            }
            else
            {
                response = CmdToMount(axis, 'i', null);
                iSpeed = StringToLong(response);
            }
            return iSpeed;
        }

        /// <summary>
        /// Gets :j data or returns double.NaN for the given axis
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="raw"></param>
        /// <returns></returns>
        internal double Get_j(Axis axis, bool raw = false)
        {
            var response = CmdToMount(axis, 'j', null, true);
            if (string.IsNullOrEmpty(response)) return double.NaN;
            var iPosition = StringToLong(response);
            if (!raw) { iPosition -= 0x00800000; }
            return iPosition;
        }

        /// <summary>
        /// j or X0003 Gets radians position of an axis
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns>Radians of the axis</returns> 
        internal double GetAxisPosition(Axis axis)
        {
            if (EffectivePositionSource == PositionSource.Atomic)
            {
                _positions[(int)axis] = StepToAngle(axis, AtomicAxisSteps(axis));
                return _positions[(int)axis];
            }

            if (EffectivePositionSource == PositionSource.SingleAxis)
            {
                var response = CmdToMount(axis, 'X', "0003");    // 0x03(�03�): Position reading of the axis
                var iPosition = String32ToInt(response, true, _resolutionFactor[(int)axis]);
                _positions[(int)axis] = StepToAngle(axis, iPosition);
                return _positions[(int)axis];
            }
            else
            {
                var response = CmdToMount(axis, 'j', null);
                var iPosition = StringToLong(response);
                iPosition -= 0x00800000;
                _positions[(int)axis] = StepToAngle(axis, iPosition);
                return _positions[(int)axis];
            }
        }

        /// <summary>
        /// j or X0003 Gets startup position of an axis
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns>Radians of the axis</returns>
        private void GetStartupPosition(Axis axis)
        {
            try
            {
                long iPosition;
                string response, msg;
                if (EffectivePositionSource == PositionSource.Atomic)
                {
                    iPosition = AtomicAxisSteps(axis);
                    response = "X10F";
                    msg = ":X10F";
                }
                else if (EffectivePositionSource == PositionSource.SingleAxis)
                {
                    response = CmdToMount(axis, 'X', "0003", true);
                    iPosition = String32ToInt(response, true, _resolutionFactor[(int)axis]);
                    // _positions[(int)axis] = StepToAngle(axis, iPosition);
                    msg = axis == Axis.Axis1 ? ":X10003" : ":X20003";
                }
                else
                {
                    response = CmdToMount(axis, 'j', null, true);
                    if (string.IsNullOrEmpty(response))
                    {
                        throw new Exception("Empty response");
                    }
                    iPosition = StringToLong(response);
                    iPosition -= 0x00800000;
                    msg = axis == Axis.Axis1 ? ":j1" : ":j2";
                }

                var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{msg}|{response}|{iPosition}" };
                LogMonitor(monitorItem);
            }
            catch (Exception ex)
            {
                var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ex.Message}|{ex.StackTrace}" };
                LogMonitor(monitorItem);
            }
        }

        /// <summary>
        /// j or X0003 Gets radians position of an axis or returns NaN
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns>Radians of the axis or NaN if no response is received</returns>
        internal double GetAxisPositionNaN(Axis axis)
        {
            if (EffectivePositionSource == PositionSource.Atomic)
            {
                if (ReadAtomicRaw(MaxCommandAttempts, out var raw1, out var raw2) != TransactionStatus.Ok) { return double.NaN; }
                _positions[(int)axis] = StepToAngle(axis, (axis == Axis.Axis1 ? raw1 : raw2) / _resolutionFactor[(int)axis]);
                return _positions[(int)axis];
            }

            if (EffectivePositionSource == PositionSource.SingleAxis)
            {
                var response = CmdToMount(axis, 'X', "0003", true);    // 0x03(�03�): Position reading of the axis
                if (string.IsNullOrEmpty(response)) return double.NaN;
                try
                {
                    var iPosition = String32ToInt(response, true, _resolutionFactor[(int)axis]);
                    _positions[(int)axis] = StepToAngle(axis, iPosition);
                    return _positions[(int)axis];
                }
                catch (Exception ex)
                {
                    var monitorItem = new MonitorEntry
                    { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ex.Message}|{ex.StackTrace}" };
                    LogMonitor(monitorItem);
                    return double.NaN;
                }
            }
            else
            {
                var response = CmdToMount(axis, 'j', null, true);
                if (string.IsNullOrEmpty(response)) return double.NaN;
                try
                {
                    var iPosition = StringToLong(response);
                    iPosition -= 0x00800000;
                    _positions[(int)axis] = StepToAngle(axis, iPosition);
                    return _positions[(int)axis];
                }
                catch (Exception ex)
                {
                    var monitorItem = new MonitorEntry
                    { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ex.Message}|{ex.StackTrace}" };
                    LogMonitor(monitorItem);
                    return double.NaN;
                }
            }
        }

        /// <summary>
        /// j or X0003 Gets axis position steps or returns NaN
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <returns>Cardinal encoder count</returns>
        internal double GetAxisStepsNaN(Axis axis)
        {
            TryGetAxisSteps(axis, out var steps);
            return steps;
        }

        /// <summary>
        /// One-attempt position poll that reports why it failed, so the caller can count failures.
        /// Serial exceptions are not swallowed here; they propagate to the caller.
        /// </summary>
        /// <returns>Ok, or the transaction failure; steps is NaN unless Ok</returns>
        internal TransactionStatus TryGetAxisSteps(Axis axis, out double steps)
        {
            if (EffectivePositionSource == PositionSource.Atomic)
            {
                var status = ReadAtomicRaw(1, out var raw1, out var raw2);
                steps = status == TransactionStatus.Ok ? (axis == Axis.Axis1 ? raw1 : raw2) / _resolutionFactor[(int)axis] : double.NaN;
                return status;
            }

            var result = TryReadAxisSteps(axis, out steps);
            NotePositionOutcome(result);
            return result;
        }

        /// <summary>
        /// One position sample for both axes. On the atomic source this is one :X10F transaction; otherwise one read per axis.
        /// Serial exceptions propagate to the caller.
        /// </summary>
        /// <returns>Ok, or the first failure; a failed axis is NaN</returns>
        internal TransactionStatus TryGetSteps(out double steps1, out double steps2) =>
            TryGetSteps(out steps1, out steps2, out _);

        /// <summary>As above, with the mount timer (microseconds) of the :X10F reply. TimerUs is -1 on the per-axis sources.</summary>
        internal TransactionStatus TryGetSteps(out double steps1, out double steps2, out long timerUs) =>
            TryGetSteps(out steps1, out steps2, out timerUs, out _);

        /// <summary>As above, with the UTC time the axes were at those positions: the middle of the axis 1 (or :X10F) exchange.</summary>
        internal TransactionStatus TryGetSteps(out double steps1, out double steps2, out long timerUs, out DateTime sampleTimeUtc)
        {
            timerUs = -1;
            sampleTimeUtc = HiResDateTime.UtcNow;
            if (EffectivePositionSource == PositionSource.Atomic)
            {
                var status = ReadAtomicRaw(1, out var raw1, out var raw2, out timerUs, out sampleTimeUtc);
                steps1 = status == TransactionStatus.Ok ? raw1 / _resolutionFactor[0] : double.NaN;
                steps2 = status == TransactionStatus.Ok ? raw2 / _resolutionFactor[1] : double.NaN;
                return status;
            }

            return TryReadPair(1, out steps1, out steps2, out sampleTimeUtc);
        }

        /// <summary>UTC time at the middle of an exchange given its Stopwatch timestamps.</summary>
        private static DateTime SampleTimeUtc(long sentAt, long repliedAt)
        {
            var now = HiResDateTime.UtcNow;
            if (sentAt == 0 || repliedAt < sentAt) { return now; }
            return now - Stopwatch.GetElapsedTime(sentAt + (repliedAt - sentAt) / 2);
        }

        /// <summary>
        /// Bracketed pair for the per-axis sources (:j or :X10003): axis 1 then axis 2 under one hold of the serial lock.
        /// A failure of either read, a resync or retry between the reads, a change of position source, or a span
        /// longer than the limit restarts the pair from axis 1. No quality flag is published; a pair that never
        /// meets the rules is returned as a typed failure with both axes NaN.
        /// </summary>
        private TransactionStatus TryReadPair(int maxPairAttempts, out double steps1, out double steps2) =>
            TryReadPair(maxPairAttempts, out steps1, out steps2, out _);

        private TransactionStatus TryReadPair(int maxPairAttempts, out double steps1, out double steps2, out DateTime sampleTimeUtc)
        {
            steps1 = double.NaN;
            steps2 = double.NaN;
            sampleTimeUtc = HiResDateTime.UtcNow;
            var acquired = false;
            try
            {
                Monitor.TryEnter(_syncObject, ThreadLockTimeout, ref acquired);
                if (!acquired) { return TransactionStatus.LockTimeout; }

                _pairReadActive = true;
                var status = TransactionStatus.Timeout;
                for (var attempt = 0; attempt < Math.Max(1, maxPairAttempts); attempt++)
                {
                    var source = EffectivePositionSource;
                    var start = Stopwatch.GetTimestamp();
                    status = TryGetAxisSteps(Axis.Axis1, out var first);
                    var axis1End = Stopwatch.GetTimestamp();
                    if (status != TransactionStatus.Ok) { continue; }
                    var events = _lineEvents;   // any resync or retry after this point separates the two replies
                    status = TryGetAxisSteps(Axis.Axis2, out var second);
                    if (status != TransactionStatus.Ok) { continue; }
                    var end = Stopwatch.GetTimestamp();

                    var span = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
                    if (source != EffectivePositionSource || events != _lineEvents || span > PairSpanLimitMs)
                    {
                        LogTransactionWarning($"Position pair discarded|span {span:F0}ms|limit {PairSpanLimitMs}ms");
                        status = TransactionStatus.PairGap;
                        continue;
                    }

                    steps1 = first;
                    steps2 = second;
                    sampleTimeUtc = SampleTimeUtc(start, axis1End);
                    return TransactionStatus.Ok;
                }
                return status;
            }
            finally
            {
                if (acquired) { _pairReadActive = false; Monitor.Exit(_syncObject); }
            }
        }

        /// <summary>
        /// Both axes in radians for one sample (one transaction on the atomic source). NaN for an axis that failed.
        /// </summary>
        internal double[] GetAxisPositionsNaN()
        {
            if (EffectivePositionSource == PositionSource.Atomic)
            {
                if (ReadAtomicRaw(MaxCommandAttempts, out var raw1, out var raw2) != TransactionStatus.Ok)
                {
                    return [double.NaN, double.NaN];
                }
                _positions[0] = StepToAngle(Axis.Axis1, raw1 / _resolutionFactor[0]);
                _positions[1] = StepToAngle(Axis.Axis2, raw2 / _resolutionFactor[1]);
                return [_positions[0], _positions[1]];
            }

            if (TryReadPair(MaxCommandAttempts, out var steps1, out var steps2) != TransactionStatus.Ok)
            {
                return [double.NaN, double.NaN];
            }
            _positions[0] = StepToAngle(Axis.Axis1, (long)steps1);
            _positions[1] = StepToAngle(Axis.Axis2, (long)steps2);
            return [_positions[0], _positions[1]];
        }

        private TransactionStatus TryReadAxisSteps(Axis axis, out double steps)
        {
            steps = double.NaN;
            var advanced = EffectivePositionSource == PositionSource.SingleAxis;
            // one attempt: the next poll is the retry
            var result = advanced
                ? TryCmdToMount(axis, 'X', "0003", true, 1)    // 0x03(�03�): Position reading of the axis
                : TryCmdToMount(axis, 'j', null, true, 1);
            if (result.Status != TransactionStatus.Ok) { return result.Status; }
            MountConnected = true;
            if (string.IsNullOrEmpty(result.Reply)) { return TransactionStatus.BadReply; }

            try
            {
                if (advanced)
                {
                    steps = String32ToInt(result.Reply, true, _resolutionFactor[(int)axis]);
                }
                else
                {
                    steps = StringToLong(result.Reply) - 0x00800000;
                }
                return TransactionStatus.Ok;
            }
            catch (Exception ex) when (ex is FormatException or ArgumentException or OverflowException or IndexOutOfRangeException)
            {
                steps = double.NaN;
                var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ex.Message}|{result.Reply}" };
                LogMonitor(monitorItem);
                return TransactionStatus.BadReply;
            }
        }

        /// <summary>
        /// j or X0003 Gets axis position steps
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// /// <param name="raw">false to subtract 0x00800000</param>
        /// <returns>Cardinal encoder count</returns>
        internal long GetAxisPositionCounter(Axis axis, bool raw = false)
        {
            if (EffectivePositionSource == PositionSource.Atomic)
            {
                var rawSteps = AtomicAxisRaw(axis);
                return raw ? rawSteps : rawSteps / _resolutionFactor[(int)axis];
            }

            if (EffectivePositionSource == PositionSource.SingleAxis)
            {
                var response = CmdToMount(axis, 'X', "0003");    // 0x03(�03�): Position reading of the axis
                var res = raw ? 1 : _resolutionFactor[(int)axis];
                var iPosition = String32ToInt(response, true, res);
                return iPosition;
            }
            else
            {
                string response = null;
                for (var i = 3; i > 0; i--)
                {
                    response = CmdToMount(axis, 'j', null, true);
                    if (response != null)
                    {
                        break;
                    }
                }
                if (string.IsNullOrEmpty(response)) { throw NoResponse(axis); }
                var iPosition = StringToLong(response);
                if (!raw) { iPosition -= 0x00800000; }
                return iPosition;
            }
        }

        private static MountControlException NoResponse(Axis axis)
        {
            return new MountControlException(axis == Axis.Axis1 ? ErrorCode.ErrNoResponseAxis1 : ErrorCode.ErrNoResponseAxis2, "Timeout");
        }

        /// <summary>
        /// The exception for a failed transaction. Silence is ErrNoResponseAxisN; a mount that answered with !n is
        /// ErrCommandRejected; any other bad reply is ErrBadReply. A position poll passes pollRead so a rejection stays a
        /// bad reply, which the tick treats as transient while the position source steps down.
        /// </summary>
        internal static MountControlException StatusException(TransactionStatus status, Axis axis, string? detail = null, Exception? inner = null, bool pollRead = false)
        {
            var suffix = string.IsNullOrEmpty(detail) ? "" : " " + detail;
            switch (status)
            {
                case TransactionStatus.Timeout:
                case TransactionStatus.LockTimeout:
                    return new MountControlException(axis == Axis.Axis1 ? ErrorCode.ErrNoResponseAxis1 : ErrorCode.ErrNoResponseAxis2, "Timeout" + suffix, inner);
                case TransactionStatus.Rejected when !pollRead:
                    return new MountControlException(ErrorCode.ErrCommandRejected, "Rejected" + suffix, inner);
                default:
                    return new MountControlException(ErrorCode.ErrBadReply, status + suffix, inner);
            }
        }

        /// <summary>The source the position reads use now. Mounts without the advanced set always read :j.</summary>
        internal PositionSource EffectivePositionSource =>
            SupportAdvancedCommandSet && AllowAdvancedCommandSet ? PositionReadSource : PositionSource.Basic;

        internal PositionSource PositionReadSource { get; private set; } = PositionSource.Atomic;

        /// <summary>
        /// Connect-time check that the mount answers :X10F with a valid reply. A rejected or malformed reply moves the position
        /// reads to :X10003 per axis, the pre-existing behaviour. Only the position source changes, not the command set.
        /// </summary>
        internal void ProbePositionSource()
        {
            PositionReadSource = PositionSource.Atomic;
            ResetTimerBaseline();
            _positionRejects = 0;
            if (!(SupportAdvancedCommandSet && AllowAdvancedCommandSet)) { return; }

            var status = ReadAtomicRaw(3, out _, out _);
            LogTransactionWarning($"Position source probe :X10F|{status}");
            // a silent mount is a link problem, not a missing command, so only a rejection or bad reply steps down
            if (status is TransactionStatus.Rejected or TransactionStatus.BadShape or TransactionStatus.BadReply)
            {
                StepDownPositionSource();
            }
            _positionRejects = 0;
        }

        private void StepDownPositionSource()
        {
            var from = PositionReadSource;
            PositionReadSource = from == PositionSource.Atomic ? PositionSource.SingleAxis : PositionSource.Basic;
            _positionRejects = 0;
            LogTransactionWarning($"Position source stepped down {from} to {PositionReadSource}");
        }

        /// <summary>Counts consecutive rejected or malformed position replies. Timeouts do not count.</summary>
        private void NotePositionOutcome(TransactionStatus status)
        {
            if (EffectivePositionSource == PositionSource.Basic) { return; }
            if (status == TransactionStatus.Ok) { _positionRejects = 0; return; }
            if (status is TransactionStatus.Rejected or TransactionStatus.BadShape or TransactionStatus.BadReply)
            {
                if (++_positionRejects >= PositionRejectLimit) { StepDownPositionSource(); }
            }
        }

        /// <summary>
        /// One :X10F transaction for both axes. Raw values are signed 32-bit and not yet divided by the resolution factor.
        /// </summary>
        private TransactionStatus ReadAtomicRaw(int maxAttempts, out int raw1, out int raw2) =>
            ReadAtomicRaw(maxAttempts, out raw1, out raw2, out _);

        /// <summary>
        /// As above, with the mount timer in microseconds. A reply whose timer fails the T1, T2 or T5 checks is TimerReject.
        /// When more than one attempt is allowed, a timer reject is read once more straight away.
        /// </summary>
        private TransactionStatus ReadAtomicRaw(int maxAttempts, out int raw1, out int raw2, out long timerUs) =>
            ReadAtomicRaw(maxAttempts, out raw1, out raw2, out timerUs, out _);

        /// <summary>As above, with the UTC time at the middle of the :X10F exchange.</summary>
        private TransactionStatus ReadAtomicRaw(int maxAttempts, out int raw1, out int raw2, out long timerUs, out DateTime sampleTimeUtc)
        {
            raw1 = 0;
            raw2 = 0;
            timerUs = -1;
            sampleTimeUtc = HiResDateTime.UtcNow;
            var status = TransactionStatus.TimerReject;
            var r1 = 0;
            var r2 = 0;
            var t = -1L;
            var sentAt = 0L;
            var repliedAt = 0L;

            // runs inside the serial lock; the shape (= plus 32 hex) was checked by the transaction, so the hex fields are valid hex
            TransactionStatus Accept(TransactionResult result)
            {
                if (!int.TryParse(result.Reply.AsSpan(1, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r1) ||
                    !int.TryParse(result.Reply.AsSpan(9, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r2) ||
                    !long.TryParse(result.Reply.AsSpan(17, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out t) ||
                    t < 0)
                {
                    return TransactionStatus.BadReply;
                }
                sentAt = result.SentAt;
                repliedAt = result.RepliedAt;
                return AcceptTimer(t, result.SentAt, result.RepliedAt) ? TransactionStatus.Ok : TransactionStatus.TimerReject;
            }

            for (var read = 0; read < (maxAttempts > 1 ? 2 : 1) && status == TransactionStatus.TimerReject; read++)
            {
                status = TryCmdToMount(Axis.Axis1, 'X', "0F00000000", true, maxAttempts, Accept).Status;
                if (status == TransactionStatus.Ok)
                {
                    raw1 = r1;
                    raw2 = r2;
                    timerUs = t;
                    sampleTimeUtc = MountClockTime(t, SampleTimeUtc(sentAt, repliedAt), Stopwatch.GetElapsedTime(sentAt, repliedAt));
                    MountConnected = true;
                    _positionRejects = 0;
                    return TransactionStatus.Ok;
                }
            }

            NotePositionOutcome(status);
            return status;
        }

        /// <summary>
        /// Checks a timer reading against the last accepted one. T2: strictly newer. T5: a step back of more than a minute is
        /// a clock reset and the baseline is replaced. T1: the mount interval must fit inside the host interval between the
        /// two transactions (from the end of the first send to the end of the second reply, and the reverse), so a reply
        /// that belongs to another request is rejected. After TimerRejectLimit consecutive rejects the baseline is replaced.
        /// </summary>
        private bool AcceptTimer(long timerUs, long sentAt, long repliedAt)
        {
            lock (_timerLock)
            {
                if (_lastTimerUs >= 0)
                {
                    var delta = timerUs - _lastTimerUs;
                    if (delta < -TimerResetUs)
                    {
                        LogTransactionWarning($"Mount timer reset|{_lastTimerUs} to {timerUs} us|baseline replaced");
                    }
                    else
                    {
                        var minUs = Stopwatch.GetElapsedTime(_lastTimerReplied, sentAt).TotalMilliseconds * 1000;
                        var maxUs = Stopwatch.GetElapsedTime(_lastTimerSent, repliedAt).TotalMilliseconds * 1000;
                        var toleranceUs = TimerToleranceMs * 1000 + maxUs * TimerToleranceFraction;
                        if (delta <= 0 || delta < minUs - toleranceUs || delta > maxUs + toleranceUs)
                        {
                            if (++_timerRejects < TimerRejectLimit)
                            {
                                LogTransactionWarning($"Mount timer rejected|delta {delta} us|host window {minUs:F0} to {maxUs:F0} us");
                                return false;
                            }
                            LogTransactionWarning($"Mount timer rejected {_timerRejects} times|baseline replaced|delta {delta} us");
                        }
                    }
                }

                _timerRejects = 0;
                _lastTimerUs = timerUs;
                _lastTimerSent = sentAt;
                _lastTimerReplied = repliedAt;
                return true;
            }
        }

        private void ResetTimerBaseline()
        {
            lock (_timerLock)
            {
                _lastTimerUs = -1;
                _timerRejects = 0;
            }
        }

        private static long ToUnixMicroseconds(DateTime utc) => (utc - UnixEpoch).Ticks / 10;

        /// <summary>True once the mount clock has been set to UTC, so the time in a :X10F reply can be used</summary>
        internal bool MountClockSet => _clockSet;

        /// <summary>
        /// X0B Sets the mount clock to the current UTC as Unix microseconds. Atomic position source only.
        /// The round trip of the command is timed first, then the clock is set to the time the mount will
        /// receive it. If the mount does not answer properly the clock is not used and positions
        /// are timed from the poll as before.
        /// </summary>
        /// <param name="resync">True when repeating the set because the clock drifted</param>
        /// <returns>True if the clock was set</returns>
        internal bool SetMountClock(bool resync = false)
        {
            if (!resync)
            {
                _clockWarned = false;
                _clockLimitLogged = false;
            }
            _clockSet = false;
            _clockResyncPending = false;
            if (EffectivePositionSource != PositionSource.Atomic) { return false; }

            _lastClockSetUtc = HiResDateTime.UtcNow;
            try
            {
                var roundTrip = TimeSpan.MaxValue;
                for (var i = 0; i < ClockProbeCount; i++)
                {
                    var sent = HiResDateTime.UtcNow;
                    var reply = CmdToMount(Axis.Axis1, 'X', "0B" + LongToHex64(ToUnixMicroseconds(sent)), true, 1);
                    var elapsed = HiResDateTime.UtcNow - sent;
                    if (string.IsNullOrEmpty(reply)) { continue; }
                    if (elapsed < roundTrip) { roundTrip = elapsed; }
                }

                if (roundTrip == TimeSpan.MaxValue)
                {
                    LogClock(MonitorType.Warning, "No valid reply to :X10B, mount time not used");
                    return false;
                }

                var half = TimeSpan.FromTicks(roundTrip.Ticks / 2);
                long micros;
                for (var tries = 0; ; tries++)
                {
                    micros = ToUnixMicroseconds(HiResDateTime.UtcNow + half);
                    if ((micros & 0xFFFF) <= ClockLow16Max || tries >= 20) { break; }
                    Thread.Sleep(1);
                }

                var response = CmdToMount(Axis.Axis1, 'X', "0B" + LongToHex64(micros), true, 1);
                // the mount timer jumps, so the next timer checks start from a new baseline
                ResetTimerBaseline();
                if (string.IsNullOrEmpty(response) || response.Length != 17)
                {
                    LogClock(MonitorType.Warning, $"Invalid reply to :X10B: {response ?? "null"}, mount time not used");
                    return false;
                }

                var reported = HexToInt64(response.Substring(1, 16));
                _clockSet = true;
                _clockLimitLogged = false;
                LogClock(MonitorType.Information, $"Mount clock set|{(resync ? "Resync" : "Init")}|RoundTripMs:{roundTrip.TotalMilliseconds:F1}|SetMicros:{micros}|ReplyMicros:{reported}");
                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                LogClock(MonitorType.Warning, $"Setting mount clock failed, mount time not used|{ex.Message}");
                return false;
            }
        }

        /// <summary>Sets the clock again if the last poll saw it drift. Called once the poll has been published</summary>
        internal void ResyncClockIfPending()
        {
            if (!_clockResyncPending) { return; }
            SetMountClock(true);
        }

        /// <summary>
        /// The time of a position poll from the time the mount reports. Positions are timed from the poll if
        /// the clock is not set, or the mount time is not close to the PC time.
        /// </summary>
        /// <param name="micros">Mount time, Unix microseconds</param>
        /// <param name="pollMidUtc">The middle of the poll exchange</param>
        /// <param name="roundTrip">The time the exchange took</param>
        private DateTime MountClockTime(long micros, DateTime pollMidUtc, TimeSpan roundTrip)
        {
            if (!_clockSet) { return pollMidUtc; }

            var driftMicros = micros < 0 ? long.MaxValue : Math.Abs(micros - ToUnixMicroseconds(pollMidUtc));
            var plausible = driftMicros <= ClockPlausibleTolerance.Ticks / 10;

            // Half the round trip is how far the mount time can be from the middle of the exchange
            var excessMicros = driftMicros == long.MaxValue ? long.MaxValue : driftMicros - roundTrip.Ticks / 20;
            if (excessMicros > ClockResyncThreshold.Ticks / 10 && !_clockResyncPending)
            {
                if (HiResDateTime.UtcNow - _lastClockSetUtc >= ClockResyncInterval)
                {
                    _clockResyncPending = true;
                    LogClock(MonitorType.Warning, plausible
                        ? $"Mount clock drift {driftMicros / 1000.0:F1} ms, resync"
                        : "Mount clock differs from the PC by over a second, resync");
                }
                else if (!_clockLimitLogged)
                {
                    _clockLimitLogged = true;
                    LogClock(MonitorType.Warning, $"Mount clock drift {driftMicros / 1000.0:F1} ms, resync not done within {ClockResyncInterval.TotalSeconds:F0} s of the last set");
                }
            }

            if (plausible) { return UnixEpoch.AddTicks(micros * 10); }

            if (!_clockWarned)
            {
                _clockWarned = true;
                LogClock(MonitorType.Warning, "Mount time is not close to the PC time, positions are timed from the poll");
            }
            return pollMidUtc;
        }

        private void LogClock(MonitorType type, string message)
        {
            LogMonitor(new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = type, Method = "MountClock", Thread = Environment.CurrentManagedThreadId, Message = message });
        }

        /// <summary>64 bit value as 16 hex characters, most significant first as the advanced command set wants</summary>
        internal static string LongToHex64(long number) => number.ToString("X16", CultureInfo.InvariantCulture);

        internal static long HexToInt64(string hex) => long.Parse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

        /// <summary>Raw position of one axis from an atomic read; throws ErrNoResponseAxisN on failure.</summary>
        private int AtomicAxisRaw(Axis axis)
        {
            var status = ReadAtomicRaw(MaxCommandAttempts, out var raw1, out var raw2);
            if (status != TransactionStatus.Ok)
            {
                if (status is TransactionStatus.Timeout or TransactionStatus.LockTimeout) { MountConnected = false; }
                throw StatusException(status, axis, ":X10F");
            }
            return axis == Axis.Axis1 ? raw1 : raw2;
        }

        private int AtomicAxisSteps(Axis axis)
        {
            return AtomicAxisRaw(axis) / _resolutionFactor[(int)axis];
        }

        /// <summary>
        /// qx00 or X000B Home position
        /// Send :qx000000[0D]
        ///     =000000[0D] or =80000000   if axis is CW  from home (ie -ve) just after home sensor trip has been reset
        ///     =FFFFFF[0D] or =7FFFFFFF   CCW from home(ie +ve) just after home sensor trip has been reset
        ///     =llhhLL[0D] or =1234ABCD   if sensor has tripped since reset(use :W to clear data first )
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>  
        internal long GetHomePosition(Axis axis)
        {
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                var response = CmdToMount(axis, 'X', "000B");    // Read 32-bit axis home index position
                var position = String32ToInt(response, true, 1);
                return position switch
                {
                    MinSteps => 100000000000,
                    MaxSteps => 200000000000,
                    _ => Convert.ToInt32(position / _resolutionFactor[(int)axis]),
                };
            }
            else
            {
                var szCmd = LongToHex(0);
                var response = CmdToMount(axis, 'q', szCmd);
                var iPosition = StringToLong(response);
                switch (iPosition)
                {
                    case 0:
                        return 300000000000;
                    case 16777215:
                        return 400000000000;
                    default:
                        iPosition -= 0x00800000;
                        return iPosition;
                }
            }
        }

        /// <summary>
        /// qx01 Capabilities
        ///    :qx010000[0D]=ABCDEF[0D]  ie the bit mapped nybbles for current status
        /// A    8  not defined
        ///      4  not defined
        ///      2  pPEC ON
        ///      1  pPEC training in progress,
        /// B    8  supports AZ/EQ
        ///      4  has Home Sensors
        ///      2  supports pPEC
        ///      1  supports dual encoders
        /// C    8  has WIFI
        ///      4  supports half current tracking          // ref :Wx06....
        ///      2  axes slews must start independently     // ie cant use :J3
        ///      1  has polar LED
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>  
        internal string GetCapabilities(Axis axis)
        {
            var szCmd = LongToHex(1);
            var response = CmdToMount(axis, 'q', szCmd);

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{(axis == Axis.Axis1 ? ":q1" : ":q2")}|{response}|{szCmd}" };
            LogMonitor(monitorItem);

            return response;
        }

        /// <summary>
        /// s or X000E Inquire PEC Period ":s(*1)", where *1: '1'= CH1, '2'= CH2, '3'= Both.
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal double GetPecPeriod(Axis axis)
        {
            var response = CmdToMount(axis, 's', null);
            var pecPeriod = (double)StringToLong(response);
            var ax = (int)axis;
            if (_customRaWormSteps[ax] > 0) { pecPeriod = _customRaWormSteps[ax]; } // Setup custom mount worm steps
            //_peSteps[ax] = pecPeriod;
            var ret = pecPeriod;

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{(axis == Axis.Axis1 ? ":s1" : ":s2")}|{response}|{pecPeriod}|Custom:{_customRaWormSteps[ax]}" };
            LogMonitor(monitorItem);

            if (!SupportAdvancedCommandSet || !AllowAdvancedCommandSet) return ret;
            response = CmdToMount(axis, 'X', "000E");    // Read 32-bit Resolution of the worm(Counts per revolution)
            pecPeriod = String32ToInt(response, true, _resolutionFactor[(int)axis]);
            ax = (int)axis;
            if (_customRaWormSteps[ax] > 0) { pecPeriod = _customRaWormSteps[ax]; } // Setup custom mount worm steps
            //_peSteps[ax] = pecPeriod;
            ret = pecPeriod;

            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{(axis == Axis.Axis1 ? ":X1000E" : ":X2000E")}|{response}|{pecPeriod}|Custom:{_customRaWormSteps[ax]}" };
            LogMonitor(monitorItem);

            return ret;
        }

        /// <summary>
        /// Capture axes positions and timestamp. 8 hex for ra, 8 hex for dec, 16 hex in microseconds
        /// </summary>
        /// <param name="raw">process hex or not</param>
        /// <param name="pp"></param>
        /// <returns></returns>
        internal string GetPositionsAndTime(bool raw, string pp)
        {
            var response = string.Empty;
            if (string.IsNullOrEmpty(pp)) { pp = "00000000"; }

            if (!SupportAdvancedCommandSet || !AllowAdvancedCommandSet) return response;

            var szCmd = "0F" + pp[..8];
            response = CmdToMount(Axis.Axis1, 'X', szCmd);

            if (raw) { return response; }
            if (response.Length != 33) { return response; }
            try
            {
                var a = String32ToInt(response.Substring(1, 8), false, 1);
                var b = String32ToInt(response.Substring(9, 8), false, 1);
                var c = response.Substring(17, 16);
                response = a + ";" + b + ";" + c;
            }
            catch (Exception e)
            {
                throw new Exception(e.Message);
            }
            return response;
        }

        /// <summary>
        /// D Sidereal rate in step counts
        /// </summary>
        /// <returns></returns>
        internal long GetSiderealRate(Axis axis)
        {
            var response = CmdToMount(axis, 'D', null);
            return StringToLong(response);
        }

        /// <summary>
        /// E or X01 Set the target axis position to the specify value
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="radians">radian value</param>
        internal void SetAxisPosition(Axis axis, double radians)
        {
            var newStepIndex = AngleToStep(axis, radians);

            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                newStepIndex *= _resolutionFactor[(int)axis];
                var szCmd = "01" + newStepIndex.ToString("X8", CultureInfo.InvariantCulture);
                CmdToMount(axis, 'X', szCmd);
            }
            else
            {
                newStepIndex += 0x800000;

                var szCmd = LongToHex(newStepIndex);
                CmdToMount(axis, 'E', szCmd);
            }

            _positions[(int)axis] = radians;
        }

        /// <summary>
        /// E or X01 Set the target axis position to the specify value
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="steps">radian value</param>
        internal void SetAxisPositionCounter(Axis axis, int steps)
        {
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                var szCmd = "01" + steps.ToString("X8", CultureInfo.InvariantCulture);
                CmdToMount(axis, 'X', szCmd);
            }
            else
            {
                //steps += 0x800000;
                var szCmd = LongToHex(steps);
                CmdToMount(axis, 'E', szCmd);
            }
        }

        /// <summary>
        /// F or X0505 Initial the target axis
        /// </summary>
        internal void InitializeAxes()
        {
            GetAxisStatus(Axis.Axis1);
            GetAxisStatus(Axis.Axis2);

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $":f|Axis1|{_axesStatus[0].Response}|Initialized|{_axesStatus[0].Initialized}" };
            LogMonitor(monitorItem);

            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $":f|Axis2|{_axesStatus[1].Response}|Initialized|{_axesStatus[1].Initialized}" };
            LogMonitor(monitorItem);

            string msg;

            if (_axesStatus[0].Initialized == false)
            {
                if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
                {
                    CmdToMount(Axis.Axis1, 'X', "0505");
                    msg = "X10505|Axis1";
                }
                else
                {
                    CmdToMount(Axis.Axis1, 'F', null);
                    msg = ":F|Axis1";
                }
                monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = "Initialized|" + msg };
                LogMonitor(monitorItem);
            }

            if (_axesStatus[1].Initialized == false)
            {
                if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
                {
                    CmdToMount(Axis.Axis2, 'X', "0505");
                    msg = "X20505|Axis2";
                }
                else
                {
                    CmdToMount(Axis.Axis2, 'F', null);
                    msg = ":F|Axis2";
                }
                monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"Initialized|" + msg };
                LogMonitor(monitorItem);
            }

        }

        /// <summary>
        /// G Set the different motion mode
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="func">'0' high speed GOTO slewing,'1' low speed slewing mode,'2' low speed GOTO mode,'3' High slewing mode</param>
        /// <param name="direction">0=forward/right, 1=backward/left</param>
        /// <param name="southernHemisphere">is mount in the south</param>
        internal void SetMotionMode(Axis axis, int func, int direction, bool southernHemisphere)
        {
            switch (direction)
            {
                case 0:
                case 2:
                    direction = southernHemisphere ? 2 : 0;
                    break;
                case 1:
                case 3:
                    direction = southernHemisphere ? 3 : 1;
                    break;
                default:
                    return;
            }
            var szCmd = $"{func}{direction}";
            CmdToMount(axis, 'G', szCmd);
        }

        /// <summary>
        /// H Set the goto target increment
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="stepsCount"></param>
        internal void SetGotoTargetIncrement(Axis axis, long stepsCount)
        {
            var cmd = LongToHex(stepsCount);
            CmdToMount(axis, 'H', cmd);
        }

        /// <summary>
        /// I Set slewing rate, seems to relate to amount of skipped step counts.  
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="stepSpeed">StepSpeed = 1 motor step movement, higher counts means slower movements</param>
        internal void SetStepSpeed(Axis axis, long stepSpeed)
        {
            var szCmd = LongToHex(stepSpeed);
            CmdToMount(axis, 'I', szCmd);
        }

        /// <summary>
        /// J Start motion based on previous settings
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal void StartMotion(Axis axis)
        {
            CmdToMount(axis, 'J', null);
        }

        /// <summary>
        /// K or X0504 Stop the target axis normally
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal void AxisStop(Axis axis)
        {
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                CmdToMount(axis, 'X', "0504");
            }
            else
            {
                CmdToMount(axis, 'K', null);
            }

            var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $":X|{axis}|0504" };
            LogMonitor(monitorItem);

            _axesStatus[(int)axis].SetFullStop();
        }

        /// <summary>
        /// L Stop the target axis instantly
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal void AxisStopInstant(Axis axis)
        {
            CmdToMount(axis, 'L', null);

            var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $":L|{axis}" };
            LogMonitor(monitorItem);

            _axesStatus[(int)axis].SetFullStop();
        }

        /// <summary>
        /// M Set the break point increment
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="stepsCount"></param>
        internal void SetBreakPointIncrement(Axis axis, long stepsCount)
        {
            var szCmd = LongToHex(stepsCount);
            CmdToMount(axis, 'M', szCmd);
        }

        /// <summary>
        /// O or X05 on/off trigger
        /// </summary>
        /// <param name="axis"></param>
        /// <param name="on"></param>
        internal string SetSnapPort(Axis axis, bool on)
        {
            string response;
            if (SupportAdvancedCommandSet && AllowAdvancedCommandSet)
            {
                response = CmdToMount(axis, 'X', on ? "0500" : "0501");
            }
            else
            {
                response = CmdToMount(axis, 'O', on ? "1" : "0");
            }
            return response;
        }

        /// <summary>
        /// set ST4 guide rate
        /// </summary>
        /// <param name="rate"> 0..4 (1.0, 0.75, 0.50, 0.25, 0.125)</param>
        internal void SetSt4GuideRate(int rate)
        {
            CmdToMount(Axis.Axis1, 'P', $"{rate}");

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $":P|Axis1|{rate}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// S Set absolute goto target 
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="position"></param>
        internal void SetTargetPosition(Axis axis, double position)
        {
            var szCmd = LongToHex(Convert.ToInt64(position));
            CmdToMount(axis, 'S', szCmd);
        }

        /// <summary>
        /// U Set the Break Steps
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="newBrakeSteps"></param>
        internal void SetBreakSteps(Axis axis, long newBrakeSteps)
        {
            var szCmd = LongToHex(newBrakeSteps);
            CmdToMount(axis, 'U', szCmd);
        }

        /// <summary>
        /// V Set Polar LED brightness
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="level">x00 to xFF</param>
        internal void SetPolarLedLevel(Axis axis, int level)
        {
            if (level < 0 || level > 255) { return; }
            var szCmd = level.ToString("X2", CultureInfo.InvariantCulture);
            CmdToMount(axis, 'V', szCmd);
        }

        /// <summary>
        /// Wx01 on/off pPEC train
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on"></param>
        internal void SetPPecTrain(Axis axis, bool on)
        {
            var szCmd = LongToHex(1);
            if (on)
            {
                szCmd = LongToHex(0);
            }
            CmdToMount(axis, 'W', szCmd);
        }

        /// <summary>
        /// Wx03 on/off pPEC
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on"></param>
        internal string SetPPec(Axis axis, bool on)
        {
            var szCmd = LongToHex(3);
            if (on)
            {
                szCmd = LongToHex(2);
            }
            var response = CmdToMount(axis, 'W', szCmd, true);
            return response;
        }

        /// <summary>
        /// Wx04 Wx05 on/off encoders
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on"></param>
        internal void SetEncoders(Axis axis, bool on)
        {
            var szCmd = LongToHex(5);
            if (on)
            {
                szCmd = LongToHex(4);
            }
            CmdToMount(axis, 'W', szCmd);

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Information, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $":W|{axis}|{on}|{szCmd}" };
            LogMonitor(monitorItem);
        }

        /// <summary>
        /// Wx06 Wx0601 on/off Full Current Low speed
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="on"></param>
        internal void SetLowSpeedCurrent(Axis axis, bool on)
        {
            var szCmd = LongToHex(6);
            if (on)
            {
                szCmd = "060100";
            }
            CmdToMount(axis, 'W', szCmd);
        }

        /// <summary>
        /// Wx07 Set Stride for Slewing
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal void SetSlewingStride(Axis axis)
        {
            var szCmd = LongToHex(7);
            CmdToMount(axis, 'W', szCmd);
        }

        /// <summary>
        /// Wx08 reset the home position index
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        internal void SetHomePositionIndex(Axis axis)
        {
            var szCmd = LongToHex(8);
            CmdToMount(axis, 'W', szCmd);
        }

        /// <summary>
        /// ":Xn02vvvvvvvvvvvvvvvv" Slew an axis at a given speed
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="rateInRadian">rate in radian / second</param>
        internal void AxisSlew_Advanced(Axis axis, double rateInRadian)
        {
            var ratePad = '0';

            var irateInSteps = AngleToStep(axis, rateInRadian * 1024);
            irateInSteps *= _resolutionFactor[(int)axis];
            // var irateInSteps = AngleToStep(axis, rateInRadian * 1024 * _resolutionFactor[(int)axis]);

            if (rateInRadian < 0) { ratePad = 'F'; } // F for negative numbers
            var szCmd = "02" + irateInSteps.ToString("X", CultureInfo.InvariantCulture).PadLeft(16, ratePad);

            var monitorItem = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Telescope,
                Category = MonitorCategory.Server,
                Type = MonitorType.Data,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"axis|{axis}|X szCmd|{szCmd}|Rate|{rateInRadian}|Steps|{irateInSteps}"
            };
            LogMonitor(monitorItem);

            CmdToMount(axis, 'X', szCmd);
        }

        /// <summary>
        /// ":Xn04ppppppppvvvvvvvvvvvvvvvv" Slew to a position and then slew in 0 velocity
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="targetInRadian">target position in radian</param>
        /// <param name="rateInRadian"></param>
        internal void AxisSlewTo_Advanced(Axis axis, double targetInRadian, double rateInRadian = 0)
        {
            var targetPad = '0';
            var itargetInSteps = AngleToStep(axis, targetInRadian);
            itargetInSteps *= _resolutionFactor[(int)axis];
            // var itargetInSteps = AngleToStep(axis, targetInRadian * _resolutionFactor[(int)axis]);
            if (itargetInSteps < 0) { targetPad = 'F'; } // F for negative numbers

            var ratePad = '0';
            var irateInSteps = AngleToStep(axis, rateInRadian * 1024);
            irateInSteps *= _resolutionFactor[(int)axis];
            // var irateInSteps = AngleToStep(axis, rateInRadian * 1024 * _resolutionFactor[(int)axis]);
            if (irateInSteps < 0) { ratePad = 'F'; } // F for negative numbers

            var szCmd = "04" + itargetInSteps.ToString("X", CultureInfo.InvariantCulture).PadLeft(8, targetPad) + irateInSteps.ToString("X", CultureInfo.InvariantCulture).PadLeft(16, ratePad);
            CmdToMount(axis, 'X', szCmd);

            var monitorItem = new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Telescope,
                Category = MonitorCategory.Server,
                Type = MonitorType.Data,
                Method = MethodBase.GetCurrentMethod()?.Name,
                Thread = Environment.CurrentManagedThreadId,
                Message = $"axis|{axis}|X szCmd|{szCmd}|Target|{targetInRadian}|TSteps|{itargetInSteps}|RSteps|{irateInSteps}"
            };
            LogMonitor(monitorItem);
        }

        #endregion

        #region SerialIO

        /// <summary>
        /// Bypass for mount commands
        /// </summary>
        /// <param name="axis">1 or 2</param>
        /// <param name="cmd">The command char set</param>
        /// <param name="cmdData">The data need to send</param>
        /// <param name="ignoreWarnings">to ignore serial response issues</param>
        /// <returns>mount data, null for IsNullOrEmpty</returns>
        /// <example>CmdToMount(1,"X","0003","true")</example>
        internal string CmdToMount(int axis, string cmd, string cmdData, string ignoreWarnings)
        {
            var a = axis switch
            {
                1 => Axis.Axis1,
                2 => Axis.Axis2,
                _ => throw new Exception("Invalid axis parameter"),
            };
            var b = bool.Parse(ignoreWarnings.Trim());
            var c = char.Parse(cmd.Trim());
            var d = cmdData == null ? string.Empty : cmdData.Trim();
            var response = CmdToMount(a, c, d, b);
            return response;
        }

        /// <summary>
        /// One communication between mount and client
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="command">The command char set</param>
        /// <param name="cmdDataStr">The data need to send</param>
        /// <param name="ignoreWarnings">to ignore serial response issues</param>
        /// <returns>The response string from mount</returns>
        private string CmdToMount(Axis axis, char command, string? cmdDataStr, bool ignoreWarnings = false, int maxAttempts = MaxCommandAttempts)
        {
            var result = TryCmdToMount(axis, command, cmdDataStr, ignoreWarnings, maxAttempts);
            switch (result.Status)
            {
                case TransactionStatus.Ok:
                    MountConnected = true;
                    return result.Reply;
                case TransactionStatus.LockTimeout:
                    return null;
                default:
                    // sometimes :j will not return a response so this is used to ignore it
                    if (ignoreWarnings) { return null; }

                    // no stop is sent here: the transaction layer reports the failure and the Device and Mount layers decide
                    // a mount that answered (rejected, bad reply) is still connected
                    if (result.Status == TransactionStatus.Timeout) { MountConnected = false; }
                    var failure = new TimeoutException($"{(result.Status == TransactionStatus.Timeout ? "Null Response" : result.Status.ToString())} for :{command}{(int)axis + 1} {cmdDataStr}".Trim());
                    Debug.WriteLine("OOPS: " + failure.Message);
                    throw StatusException(result.Status, axis, $":{command}{(int)axis + 1} {cmdDataStr}".Trim(), failure);
            }
        }

        /// <summary>
        /// One command transaction under the serial lock. Returns a typed result; serial exceptions still throw as before.
        /// </summary>
        internal TransactionResult TryCmdToMount(Axis axis, char command, string? cmdDataStr, bool ignoreWarnings = false, int maxAttempts = MaxCommandAttempts,
            Func<TransactionResult, TransactionStatus>? accept = null)
        {
            MonitorEntry monitorItem;
            for (var i = 0; i <= 5; i++)
            {
                var acquiredLock = false;
                try
                {
                    Monitor.TryEnter(_syncObject, ThreadLockTimeout, ref acquiredLock);
                    if (acquiredLock)
                    {
                        // Code that accesses resources that are protected by the lock.
                        try
                        {
                            return Transact(axis, command, cmdDataStr, ignoreWarnings, maxAttempts, accept);
                        }
                        catch (TimeoutException ex)
                        {
                            if (!ignoreWarnings) { MountConnected = false; }
                            Debug.WriteLine("OOPS: " + ex.Message);
                            return new TransactionResult(TransactionStatus.Timeout, null);
                        }
                        catch (IOException ex)
                        {
                            MountConnected = false;
                            monitorItem = new MonitorEntry
                            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Error, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ex.Message}|{ex.StackTrace}" };
                            LogMonitor(monitorItem);

                            throw new MountControlException(ErrorCode.ErrNotConnected, "IO Error", ex);
                        }
                        catch (Exception ex)
                        {
                            MountConnected = false;
                            monitorItem = new MonitorEntry
                            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Error, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{ex.Message}|{ex.StackTrace}" };
                            LogMonitor(monitorItem);
                            throw;
                        }
                    }
                    else
                    {
                        // deal with the fact that the lock was not acquired.
                        monitorItem = new MonitorEntry
                        { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"Lock not acquired #{i} Command:{command} String:{cmdDataStr}" };
                        LogMonitor(monitorItem);
                    }
                }
                finally
                {
                    if (acquiredLock) Monitor.Exit(_syncObject);
                }
                Thread.Sleep(3);
            }
            // deal with the fact that the lock was not acquired.
            monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = "Thread Lock Timeout" };
            LogMonitor(monitorItem);
            return new TransactionResult(TransactionStatus.LockTimeout, null);
        }

        /// <summary>
        /// Commands that only read from the mount, so a resend cannot repeat a change. Unknown commands are not inquiries.
        /// </summary>
        internal static bool IsInquiry(char command, string? cmdDataStr)
        {
            switch (command)
            {
                case 'a': case 'b': case 'c': case 'd': case 'e': case 'f': case 'g': case 'h': case 'i': case 'j':
                case 'q': case 's': case 'D':
                    return true;
                case 'X':
                    // X00xx reads and X0F (both axes plus timer)
                    return cmdDataStr is { Length: >= 2 } && (cmdDataStr.StartsWith("00", StringComparison.Ordinal) || cmdDataStr.StartsWith("0F", StringComparison.Ordinal));
                default:
                    return false;
            }
        }

        /// <summary>Stop commands can always be resent.</summary>
        private static bool IsStop(char command, string? cmdDataStr)
        {
            return command is 'K' or 'L' || (command == 'X' && cmdDataStr == "0504");
        }

        /// <summary>
        /// Reply shape from the Skywatcher command documents: hex digits after '=' (0 means '=' only). Strict shapes are inquiries,
        /// where a wrong-shaped reply is never used. Set and action commands are not strict because they are sent once.
        /// False for a command with no entry.
        /// </summary>
        private static bool TryGetReplyShape(char command, string? cmdDataStr, out int digits, out bool strict)
        {
            digits = -1;
            strict = false;
            switch (command)
            {
                // digit counts confirmed on a real mount (COM3 probes, 2026-12-06)
                case 'a': case 'b': case 'c': case 'd': case 'e': case 'h': case 'i': case 'j': case 'm': case 'q': case 's': case 'D':
                    digits = 6;
                    strict = true;
                    return true;
                case 'f':
                    digits = 3;
                    strict = true;
                    return true;
                case 'g':
                    digits = 2;
                    strict = true;
                    return true;
                case 'E': case 'F': case 'G': case 'H': case 'I': case 'J': case 'K': case 'L': case 'M': case 'O': case 'P':
                case 'S': case 'T': case 'U': case 'V': case 'W':
                    digits = 0;
                    return true;
                case 'X' when cmdDataStr is { Length: >= 2 }:
                    if (cmdDataStr.StartsWith("0F", StringComparison.Ordinal))
                    {
                        digits = 32;
                        strict = true;
                        return true;
                    }
                    if (cmdDataStr.StartsWith("0B", StringComparison.Ordinal) && cmdDataStr.Length == 18)
                    {
                        digits = 16;
                        strict = true;
                        return true;
                    }
                    if (cmdDataStr.StartsWith("00", StringComparison.Ordinal))
                    {
                        // 32-bit reads: status, resolution, position, version, speed, home index, worm resolution
                        if (cmdDataStr is "0001" or "0002" or "0003" or "0005" or "0006" or "0007" or "000B" or "000E")
                        {
                            digits = 8;
                            strict = true;
                            return true;
                        }
                        return false;
                    }
                    if (cmdDataStr.StartsWith("01", StringComparison.Ordinal) || cmdDataStr.StartsWith("02", StringComparison.Ordinal) ||
                        cmdDataStr.StartsWith("04", StringComparison.Ordinal) || cmdDataStr.StartsWith("05", StringComparison.Ordinal))
                    {
                        digits = 0;
                        return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        private bool HasValidShape(char command, string? cmdDataStr, string reply)
        {
            // workaround replies such as "!0" are accepted as built by the parser
            if (reply[0] != '=') return true;

            var key = command == 'X' && cmdDataStr is { Length: >= 2 } ? "X" + cmdDataStr[..2] : command.ToString();
            if (!TryGetReplyShape(command, cmdDataStr, out var digits, out var strict))
            {
                if (_unshapedCommandsLogged.Add(key))
                {
                    LogTransactionWarning($"No reply shape defined for :{key}, reply accepted");
                }
                return true;
            }

            var matches = reply.Length == digits + 1;
            for (var i = 1; matches && i < reply.Length; i++)
            {
                matches = Uri.IsHexDigit(reply[i]);
            }
            if (matches || strict) return matches;

            // a set command is sent once and the mount probably acted on it, so a wrong-shaped reply is logged and accepted;
            // "=000000" for W is the reply built from the EQ6-R "!0" workaround
            if (!(command == 'W' && reply == "=000000") && _unshapedCommandsLogged.Add("!" + key))
            {
                LogTransactionWarning($"Set command reply shape differs|:{key}|{reply}|accepted");
            }
            return true;
        }

        private void LogTransactionWarning(string message)
        {
            LogMonitor(new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = message });
        }

        /// <summary>
        /// Bring the line to a known quiet state before a send. Uses ReadExisting only, so it does not depend on the transport.
        /// </summary>
        private void Resync()
        {
            var stray = _serial.ReadExisting();
            if (_replyOutstanding || !string.IsNullOrEmpty(stray))
            {
                if (!_replyOutstanding) LogTransactionWarning($"Unexpected data before send: {stray.Trim()}");
                DrainUntilQuiet();
            }

            _serial.DiscardInBuffer();
            _serial.DiscardOutBuffer();
        }

        /// <summary>A resync, failed attempt or stall: a pair spanning it is discarded, and for a while every reply is checked for stale data.</summary>
        private void MarkLineEvent()
        {
            _lineEvents++;
            _suspectUntilTicks = Environment.TickCount64 + SuspectLineTime;
        }

        private void DrainUntilQuiet()
        {
            var total = Stopwatch.StartNew();
            var quiet = Stopwatch.StartNew();
            while (total.ElapsedMilliseconds < ResyncMaxTime)
            {
                if (!string.IsNullOrEmpty(_serial.ReadExisting()))
                {
                    quiet.Restart();
                }
                else if (quiet.ElapsedMilliseconds >= ResyncQuietTime)
                {
                    break;
                }
                Thread.Sleep(1);
            }
            _replyOutstanding = false;
            _trailingData = false;
            MarkLineEvent();
        }

        /// <summary>True if anything arrives straight after a complete reply, which means it may belong to an earlier command.</summary>
        private bool HasExtraData()
        {
            if (_trailingData) { _trailingData = false; return true; }

            // a clean line gets one non-blocking look; the wait is only for pair reads (the basic set cannot tell axis 1 from axis 2) and for a line that has just had a fault
            var window = _pairReadActive || Environment.TickCount64 < _suspectUntilTicks ? ExtraDataWindow : 0;
            var sw = Stopwatch.StartNew();
            do
            {
                if (!string.IsNullOrEmpty(_serial.ReadExisting())) return true;
                if (window > 0) Thread.Yield();
            } while (sw.ElapsedMilliseconds < window);
            return false;
        }

        /// <summary>
        /// Send one command and match one reply. Inquiries and stops are resent on failure; other commands are sent once.
        /// </summary>
        private TransactionResult Transact(Axis axis, char command, string? cmdDataStr, bool ignoreWarnings, int maxAttempts,
            Func<TransactionResult, TransactionStatus>? accept = null)
        {
            var inquiry = IsInquiry(command, cmdDataStr);
            var attemptsAllowed = inquiry || IsStop(command, cmdDataStr) ? Math.Max(1, maxAttempts) : 1;
            var failedAttempts = 0;
            var stallRetries = 0;
            var lastFailureWasShape = false;

            while (failedAttempts < attemptsAllowed)
            {
                Resync();
                var started = Stopwatch.GetTimestamp();
                var cmdData = SendRequest(axis, command, cmdDataStr);
                var sentAt = Stopwatch.GetTimestamp();
                var reply = ReceiveResponse(axis, command, cmdData, ReplyWait(command, cmdDataStr, cmdData, inquiry), out var rejected);
                var repliedAt = Stopwatch.GetTimestamp();

                if (rejected)
                {
                    // the mount answered, so the link is working
                    _conErrCnt = 0;
                    return new TransactionResult(TransactionStatus.Rejected, null);
                }

                var noReply = string.IsNullOrEmpty(reply);
                lastFailureWasShape = false;
                if (!noReply && !HasValidShape(command, cmdDataStr, reply))
                {
                    LogTransactionWarning($"Reply shape mismatch|{cmdData}|{reply}");
                    lastFailureWasShape = true;
                    reply = null;
                    _replyOutstanding = true;
                }
                else if (!noReply && HasExtraData())
                {
                    if (inquiry)
                    {
                        LogTransactionWarning($"Extra data after reply|{cmdData}|{reply}");
                        reply = null;
                        _replyOutstanding = true;
                    }
                    else
                    {
                        // a resend could repeat a change, so the reply is kept and the status check (Phase 2) confirms the effect
                        LogTransactionWarning($"Extra data after reply, accepted for non-inquiry|{cmdData}|{reply}");
                    }
                }

                if (!string.IsNullOrEmpty(reply))
                {
                    _conErrCnt = 0;
                    var good = new TransactionResult(TransactionStatus.Ok, reply, sentAt, repliedAt);
                    // the caller's check runs here, under the serial lock, so samples are accepted in the order they were read
                    var verdict = accept?.Invoke(good) ?? TransactionStatus.Ok;
                    return verdict == TransactionStatus.Ok ? good : new TransactionResult(verdict, null, sentAt, repliedAt);
                }

                // a host stall is not a link fault, so it does not use an attempt
                if (noReply && stallRetries < MaxStallRetries &&
                    Stopwatch.GetElapsedTime(started).TotalMilliseconds > _serial.ReadTimeout * 1.5)
                {
                    stallRetries++;
                    MarkLineEvent();
                    LogTransactionWarning($"Host stall|{cmdData}|{Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0}ms");
                    continue;
                }

                failedAttempts++;
                MarkLineEvent();
                LogTransactionWarning($"Serial Retry:{_conErrCnt + failedAttempts}|{cmdData}|{ignoreWarnings}");
                if (failedAttempts < attemptsAllowed) Thread.Sleep(10);
            }

            _conErrCnt++;
            if (_conErrCnt > ConErrMax)
            {
                var msg = "Count:" + _conErrCnt;
                _conErrCnt = 0;
                throw new MountControlException(ErrorCode.ErrTooManyRetries, msg);
            }
            return new TransactionResult(lastFailureWasShape ? TransactionStatus.BadShape : TransactionStatus.Timeout, null);
        }

        /// <summary>
        /// Reply wait in ms: line time of request and reply plus BaseTime, clamped to WaitFloor..ReadTimeout. 
        /// Only inquiries and stops (which are resent) get the short wait; anything else, or an unknown line speed or 
        /// reply shape, keeps ReadTimeout. This does not cover the partial-reply gap timeout (ReplyGapTime), which 
        /// applies to every command, including set commands.
        /// </summary>
        private int ReplyWait(char command, string? cmdDataStr, string cmdData, bool inquiry)
        {
            var readTimeout = _serial.ReadTimeout;
            if (LineBitRate <= 0 || !(inquiry || IsStop(command, cmdDataStr)) ||
                !TryGetReplyShape(command, cmdDataStr, out var digits, out _)) return readTimeout;

            var wireChars = cmdData.Length + 1 + digits + 2;
            var wait = BaseTime + 2.0 * wireChars * 10 * 1000 / LineBitRate;
            return (int)Math.Clamp(wait, Math.Min(WaitFloor, readTimeout), readTimeout);
        }

        /// <summary>
        /// Builds the command string
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="command"></param>
        /// <param name="cmdDataStr"></param>
        private string SendRequest(Axis axis, char command, string cmdDataStr)
        {
            const char startCharOut = ':';
            cmdDataStr ??= "";
            const int bufferSize = 20;
            var commandStr = new StringBuilder(bufferSize);
            commandStr.Append(startCharOut);                    // 0: Leading char
            commandStr.Append(command);                         // 1: Length of command( Source, destination, command char, data )
            // Target Device
            commandStr.Append(axis == Axis.Axis1 ? '1' : '2');// 2: Target Axis
            // Copy command data to buffer
            commandStr.Append(cmdDataStr);
            commandStr.Append(EndChar);                         // CR Character            

            var dt = HiResDateTime.UtcNow;
            var monitorItem = new MonitorEntry
            { Datetime = dt, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{commandStr.ToString().Trim()}" };
            LogMonitor(monitorItem);

            switch (command)
            {
                // store time for any measurements
                case 'j' when axis == Axis.Axis1:
                    LastJ1RunTime = dt;
                    break;
                case 'j' when axis == Axis.Axis2:
                    LastJ2ARunTime = dt;
                    break;
                case 'J' when axis == Axis.Axis2:
                    LastJ2RunTime = dt;
                    break;
                case 'I' when axis == Axis.Axis1:
                    LastI1RunTime = dt;
                    break;
                case 'X':
                    if (cmdDataStr.StartsWith("0F", StringComparison.Ordinal))
                    {
                        // one reply carries both axes, so both read times are this send time
                        LastJ1RunTime = dt;
                        LastJ2ARunTime = dt;
                    }
                    if (cmdDataStr == "0003")
                    {
                        switch (axis)
                        {
                            case Axis.Axis1:
                                LastJ1RunTime = dt;
                                break;
                            case Axis.Axis2:
                                LastJ2ARunTime = dt;
                                break;
                            default:
                                throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
                        }
                    }
                    if (cmdDataStr[..2] == "02")
                    {
                        switch (axis)
                        {
                            case Axis.Axis1:
                                LastI1RunTime = dt;
                                break;
                            case Axis.Axis2:
                                LastJ2RunTime = dt;
                                break;
                            default:
                                throw new ArgumentOutOfRangeException(nameof(axis), axis, null);
                        }
                    }
                    break;
            }

            //Serial.Transmit(commandStr.ToString());
            _serial.Write(commandStr.ToString());
            _replyOutstanding = true;

            return commandStr.ToString().Trim();
        }

        private string ReceiveResponse(int readTimeout)
        {
            // format "::e1\r=020883\r"
            var mBuffer = new StringBuilder(15);
            var startReading = false;

            var sw = Stopwatch.StartNew();
            var gap = new Stopwatch();
            var finalRead = false;
            _trailingData = false;
            while (true)
            {
                var data = _serial.ReadExisting();
                if (data.Length > 0) gap.Restart();
                for (var n = 0; n < data.Length; n++)
                {
                    var byt = data[n];
                    // this code order is important
                    if (byt == '=' || byt == '!' || byt == EndChar) startReading = true;
                    if ((byt == EndChar) && (mBuffer.Length == 0)) continue;
                    if (startReading) mBuffer.Append(byt);
                    if (byt != EndChar) continue;
                    if (!startReading) continue;
                    _replyOutstanding = false;
                    _trailingData = n + 1 < data.Length;
                    return mBuffer.ToString();
                }

                if (finalRead) break;
                // some bytes arrived and then the line went quiet: abandon the attempt early
                if (gap.IsRunning && gap.ElapsedMilliseconds >= ReplyGapTime) break;
                if (sw.ElapsedMilliseconds >= readTimeout)
                {
                    // one last read so a reply that arrived as the timeout expired is not lost
                    finalRead = true;
                    continue;
                }
                if (sw.ElapsedMilliseconds < ReplySpinTime) Thread.Yield(); else Thread.Sleep(1);
            }
            return null;
        }

        /// <summary>
        /// Constructs a string from the response
        /// </summary>
        /// <returns></returns>
        private string ReceiveResponse(Axis axis, char command, string cmdDataStr, int readTimeout, out bool rejected)
        {
            rejected = false;
            var receivedData = ReceiveResponse(readTimeout);

            var monitorItem = new MonitorEntry
            { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Data, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{cmdDataStr}|{receivedData}", DeviceNumber = DeviceNumber };
            LogMonitor(monitorItem);

            // process incoming data string
            receivedData = receivedData?.Trim();
            receivedData = receivedData?.Replace("\0", string.Empty);
            if (string.IsNullOrEmpty(receivedData)) { return null; }

            switch (receivedData[0].ToString())
            {
                //receive '=DDDDDD [0D]'    or '!D [0D]'
                case "=":  // Normal response
                    break;
                case "!":  // Abnormal response.
                    string errorMsg;
                    var subData = string.Empty;
                    switch (receivedData)
                    {
                        case "!":
                            errorMsg = "Invalid Reason Code";
                            if (command == 'q') subData = "=000000";
                            break;
                        case "!0":
                            errorMsg = "Unknown Command: Command doesn't apply to the model";
                            switch (command)
                            {
                                case 'q':
                                case 'W':
                                    subData = "=000000"; // EQ6R W1060100,!0 workaround
                                    break;
                                case 'O':
                                    subData = "!0"; // for not supported
                                    break;
                            }
                            break;
                        case "!1":
                            errorMsg = "Invalid Param count: Valid command was passed with invalid param count";
                            break;
                        case "!2":
                            errorMsg = "Motor not Stopped: Valid command failed to run ( ie sending :G whilst motor is running )";
                            break;
                        case "!3":
                            errorMsg = "NonHex Param: Parameter contains a non uppercase Hex Char ";
                            break;
                        case "!4":
                            errorMsg = "Not energized: Motor is not energized";
                            break;
                        case "!5":
                            errorMsg = "Driver Asleep: card is in sleep mode";
                            break;
                        case "!6":
                            errorMsg = "Mount is not tracking";
                            break;
                        case "!7":
                            errorMsg = "Unknown";
                            break;
                        case "!8":
                            errorMsg = "Invalid pPEC model";
                            subData = "!8";
                            break;
                        case "!9":
                            errorMsg = "Invalid Command";
                            break;
                        case "!A":
                            errorMsg = "Extra following data overtime";
                            break;
                        default:
                            errorMsg = "Code Not Found";
                            break;
                    }

                    monitorItem = new MonitorEntry
                    { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = receivedData == "!0" && command is 'W' or 'q' ? MonitorType.Debug : MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"Abnormal Response|Axis|{axis}|Command|{command}|Received|{receivedData}|CommandStr|{cmdDataStr}|Message|{errorMsg}" };
                    LogMonitor(monitorItem);
                    if (!string.IsNullOrEmpty(subData)) { return subData; }
                    // !0 to !9 are answers from the mount; a bare ! or !A is treated as line noise
                    rejected = receivedData.Length == 2 && receivedData[1] is >= '0' and <= '9';
                    receivedData = null;
                    break;
                default:
                    receivedData = null;
                    break;
            }
            return receivedData;
        }



        /// <summary>
        /// Converts the string to a long
        /// </summary>
        /// <param name="str"></param>
        /// <returns></returns>
        private static long StringToLong(string str)
        {
            try
            {
                long value = 0;
                for (var i = 1; i + 1 < str.Length; i += 2)
                {
                    value += (long)(int.Parse(str.Substring(i, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture) * Math.Pow(16, i - 1));
                }

                return value;
            }
            catch (FormatException e)
            {
                throw new MountControlException(ErrorCode.ErrInvalidData, "Response Parse Error: " + str, e);
            }
        }

        /// <summary>
        /// Converts a long to Hex command
        /// </summary>
        /// <param name="number"></param>
        /// <returns>31 -> 1F0000</returns>
        private static string LongToHex(long number)
        {
            var chars = new char[6];

            for (var i = 0; i < chars.Length; i += 2)
            {
                var part = ((int)number & 0xFF).ToString("X2", CultureInfo.InvariantCulture);
                chars[i] = part[0];
                chars[i + 1] = part[1];
                number >>= 8;
            }

            return new string(chars);
        }

        /// <summary>
        /// Converts steps to angle
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="steps"></param>
        /// <returns></returns>
        internal double StepToAngle(Axis axis, long steps)
        {
            var a = steps * _factorStepToRad[(int)axis];
            return a;
        }

        /// <summary>
        /// Converts Angle to steps
        /// </summary>
        /// <param name="axis">Axis.Axis1 or Axis.Axis2</param>
        /// <param name="angleInRad"></param>
        /// <returns></returns>
        public int AngleToStep(Axis axis, double angleInRad)
        {
            //var a = (long)(angleInRad * _factorRadToStep[(int)axis]);
            //var a = (int)Math.Floor(angleInRad * _factorRadToStep[(int)axis]);
            var a = (int)Math.Round(angleInRad * _factorRadToStep[(int)axis]);
            return a;
        }

        /// <summary>
        /// Converts hex response to integer for new advanced command set
        /// </summary>
        /// <notes>
        /// The stepper motor driver IC runs in 256 micro-step, while the previous motor board runs in 64 micro-step.
        /// Since the CPR value is larger than a 24-bit integer, we have to cheat the host in the old command set.
        /// </notes>
        private static int String32ToInt(string response, bool parseFirst, int divFactor)
        {
            try
            {
                if (parseFirst && response.Length > 0)
                { response = response[1..]; }
                var parsed = int.Parse(response, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                var a = parsed / divFactor;

                return a;
            }
            catch (Exception ex)
            {
                var monitorItem = new MonitorEntry
                { Datetime = HiResDateTime.UtcNow, Device = MonitorDevice.Telescope, Category = MonitorCategory.Mount, Type = MonitorType.Warning, Method = MethodBase.GetCurrentMethod()?.Name, Thread = Environment.CurrentManagedThreadId, Message = $"{response}|{ex.Message}|{ex.StackTrace}" };
                // DeviceNumber intentionally 0 — static utility method has no instance device context
                MonitorLog.LogToMonitor(monitorItem);
                throw;
            }
        }

        private static bool IsBitSet(int b, int pos)
        {
            return (b & (1 << pos)) != 0;
        }

        #endregion
    }
}

