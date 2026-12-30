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
using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.MountControl.Pulses;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Settings.Services;
using GreenSwamp.Alpaca.Shared;
using GreenSwamp.Alpaca.Shared.Transport;
using System.ComponentModel;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Handshake = System.IO.Ports.Handshake;
using Parity = System.IO.Ports.Parity;
using StopBits = System.IO.Ports.StopBits;
using Range = GreenSwamp.Alpaca.Principles.Range;
using GreenSwamp.Alpaca.Settings.Models;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>
    /// Instance-based settings - owns all data.
    /// Multi-telescope: each Mount has its own SkySettings.
    /// Direct JSON persistence via IVersionedSettingsService.
    /// </summary>
    public class SkySettings : INotifyPropertyChanged
    {
        #region Private Fields (134 backing fields)

        // Services
        private readonly IVersionedSettingsService _settingsService;
        private CancellationTokenSource? _saveCts;
        private int _deviceNumber = 0;

        /// <summary>The device's PEC model folder, beside its settings file.</summary>
        internal string PecFolder => _settingsService.GetDevicePecFolder(_deviceNumber);

        // Connection & Mount Settings (20 fields)
        private MountType _mount = MountType.Simulator;
        private string _port = "COM1";
        private SerialSpeed _baudRate = SerialSpeed.ps9600;
        private Handshake _handShake = Handshake.None;
        private int _dataBits = 8;
        private int _readTimeout = 5000;
        private bool _dtrEnable = false;
        private bool _rtsEnable = false;
        private AlignmentMode _alignmentMode = AlignmentMode.GermanPolar;
        private EquatorialCoordinateType _equatorialCoordinateType = EquatorialCoordinateType.Other;
        private bool _atPark = false;
        private DriveRate _trackingRate = DriveRate.Sidereal;
        private string _gpsComPort = string.Empty;
        private SerialSpeed _gpsBaudRate = SerialSpeed.ps9600;
        private Parity _gpsParity = Parity.None;
        private StopBits _gpsStopBits = StopBits.One;
        private int _gpsDataBits = 8;
        private int _gpsTimeout = 5;
        private Handshake _gpsHandshake = Handshake.None;
        private string _cdcAddress = "127.0.0.1";
        private int _cdcPort = 3292;
        private bool _trackAfterUnpark = false;
        private SlewSpeed _hcSpeed = SlewSpeed.Eight;
        private HcMode _hcMode = HcMode.Guiding;
        private PolarMode _polarMode = PolarMode.Left;

        // Location & Custom Gearing (11 fields)
        private double _latitude = 51.476852;
        private double _longitude = 0.0;
        private double _elevation = 0.0;
        private bool _customGearing = false;
        private int _customRa360Steps = 9024000;
        private int _customRaWormTeeth = 130;
        private int _customDec360Steps = 9024000;
        private int _customDecWormTeeth = 130;
        private int _customRaTrackingOffset = 0;
        private int _customDecTrackingOffset = 0;
        private bool _allowAdvancedCommandSet = true;

        // Tracking Rates (8 fields)
        private double _siderealRate = 15.0410671786691;
        private double _lunarRate = 14.511415534643;
        private double _solarRate = 15.0;
        private double _kingRate = 15.0369;
        private double _axisTrackingLimit = 5.0;
        private double _axisTrackingLimitMargin;
        private double _axisHzTrackingLimit = 0.0;
        private int _checkInterval = 2000;
        private int _altAzTrackingUpdateInterval = 2500;

        // Guiding (8 fields)
        private int _minPulseRa = 20;
        private int _minPulseDec = 20;
        private bool _decPulseToGoTo = false;
        private int _st4GuideRate = 2;
        private double _guideRateOffsetX = 0.5;
        private double _guideRateOffsetY = 0.5;
        private int _raBacklash = 0;
        private int _decBacklash = 0;

        // Optics & Camera (4 fields)
        private double _focalLength = 1000.0;
        private double _eyepieceFs = 50.0;
        private double _apertureArea = 0.0;
        private double _apertureDiameter = 0.0;

        // Advanced Settings (7 fields)
        private double _maxSlewRate = 3.5;
        private bool _fullCurrent = false;
        private bool _encoders = false;
        private bool _alternatingPPec = false;
        private bool _refraction = false;
        private double _gotoPrecision = 0.001;

        // Home & Park (9 fields)
        private double _homeAxisX = 0.0;
        private double _homeAxisY = 0.0;
        private double _autoHomeAxisX = 0.0;
        private double _autoHomeAxisY = 0.0;
        private string _parkName = "Default";
        private double[] _parkAxes = [0.0, 0.0];
        private List<ParkPosition> _parkPositions = [];
        private string _parkLimitName = string.Empty;

        // Limits
        private double _hourAngleLimit = 15.0;
        private double _axisLimitX = 180.0;
        private double _axisUpperLimitY = 90.0;
        private double _axisLowerLimitY = -90.0;
        private double _horizonLimit = 0.0;
        private bool _limitsOn = false;
        private bool _syncLimitOn = false;
        private LimitAction _horizonTrackingAction = LimitAction.None;
        private LimitAction _meridianTrackingAction = LimitAction.None;
        private LimitAction _horizonLimitAction = LimitAction.None;
        private bool _hardwareLimitsEnabled = true;
        private double _axisIndexX = 0.0;
        private string _parkHzLimitName = string.Empty;
        private int _syncLimit = 45;

        // PPEC
        private bool _pPecOn = false;
        private int _polarLedLevel = -1;

        // PEC
        private string _pecModelName = string.Empty;
        private double _pecGain = 1.0;
        private double _pecPhaseShiftDegrees = 0.0;
        private double _pecWormPeriodSeconds = 0.0;
        private int _pecHarmonics = 5;
        private int _pecCaptureCycles = 3;
        private bool _pecPlayOnConnect = false;
        private bool _pecReversePhd = false;
        private string _pecLineage = string.Empty;

        // Hand Controller (7 fields)
        private bool _hcAntiRa = false;
        private bool _hcAntiDec = false;
        private bool _hcFlipEw = false;
        private bool _hcFlipNs = false;
        private List<HcPulseGuide> _hcPulseGuides = [];
        private bool _disableKeysOnGoTo = false;
        private bool _hcOneClickStart = false;

        // Miscellaneous (5 fields)
        private double _temperature = 15.0;
        private string _deviceDescription = "GreenSwamp Alpaca Server";
        private bool _autoTrack = false;
        private int _raTrackingOffset = 0;

        // Voice Settings (3 fields)
        private string _voiceName = string.Empty;
        private int _voiceVolume = 100;
        private bool _voiceActive = false;

        // Capabilities (28 fields - read-only)
        private bool _canAlignMode = true;
        private bool _canAltAz = true;
        private bool _canEquatorial = true;
        private bool _canFindHome = true;
        private bool _canLatLongElev = true;
        private bool _canOptics = true;
        private bool _canPark = true;
        private bool _canPulseGuide = true;
        private bool _canSetEquRates = true;
        private bool _canSetDeclinationRate = true;
        private bool _canSetGuideRates = true;
        private bool _canSetPark = true;
        private bool _canSetPierSide = true;
        private bool _canSetRightAscensionRate = true;
        private bool _canSetTracking = true;
        private bool _canSiderealTime = true;
        private bool _canSlew = false;
        private bool _canSlewAltAz = false;
        private bool _canSlewAltAzAsync = true;
        private bool _canSlewAsync = true;
        private bool _canSync = true;
        private bool _canSyncAltAz = true;
        private bool _canTrackingRates = true;
        private bool _canUnPark = true;
        private bool _noSyncPastMeridian = false;
        private int _numMoveAxis = 2;

        // Set by Mount constructor so setters can dispatch instance-aware tasks
        internal Mount? _owner;

        #endregion

        #region Constructor

        /// <summary>
        /// Creates instance with explicit device configuration
        /// </summary>
        /// <param name="deviceSettings">Complete device configuration</param>
        /// <param name="settingsService">Settings service for persistence (DI)</param>
        public SkySettings(
            Settings.Models.SkySettings deviceSettings,
            IVersionedSettingsService settingsService)
        {
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));

            // Apply device-specific settings directly
            ApplySettings(deviceSettings ?? throw new ArgumentNullException(nameof(deviceSettings)));

            LogSettings("Initialized", $"Device {deviceSettings.DeviceNumber}: {deviceSettings.DeviceName}|Mount:{_mount}|Port:{_port}");
        }

        /// <summary>
        /// Creates instance with auto-load from settings service (backward compatibility)
        /// </summary>
        /// <param name="settingsService">Required: Settings service for JSON persistence</param>
        public SkySettings(
            IVersionedSettingsService settingsService)
        {
            _settingsService = settingsService ?? throw new ArgumentNullException(nameof(settingsService));

            // Load settings from JSON (uses device 0 for backward compatibility)
            var settings = _settingsService.GetDeviceSettings(0) ?? new Settings.Models.SkySettings();

            // Apply settings to instance fields
            ApplySettings(settings);

            LogSettings("Initialized", $"Mount:{_mount}|Port:{_port}");
        }

        #endregion

        #region Events

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

            // Auto-save after property changes (debounced)
            QueueSave();
        }

        #endregion

        #region Batch 1: Connection & Mount Settings (20 properties)

        public MountType Mount
        {
            get => _mount;
            set
            {
                if (_mount != value)
                {
                    _mount = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Stop mount when type changes
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner.Stop();
                    }
                }
            }
        }

        public string Port
        {
            get => _port;
            set
            {
                if (_port != value)
                {
                    _port = value ?? "COM1";
                    OnPropertyChanged();
                }
            }
        }

        public SerialSpeed BaudRate
        {
            get => _baudRate;
            set
            {
                if (_baudRate != value)
                {
                    _baudRate = value;
                    OnPropertyChanged();
                }
            }
        }

        public Handshake HandShake => _handShake;
        public int DataBits => _dataBits;
        public int ReadTimeout => _readTimeout;
        public bool DtrEnable => _dtrEnable;
        public bool RtsEnable => _rtsEnable;

        public AlignmentMode AlignmentMode
        {
            get => _alignmentMode;
            set
            {
                if (_alignmentMode != value)
                {
                    _alignmentMode = value;

                    // Invalidate cached park coordinates when alignment mode changes
                    _parkAxes = [double.NaN, double.NaN];
                    _parkPositions = null;

                    OnPropertyChanged();
                }
            }
        }

        public EquatorialCoordinateType EquatorialCoordinateType
        {
            get => _equatorialCoordinateType;
            set
            {
                if (_equatorialCoordinateType != value)
                {
                    _equatorialCoordinateType = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool AtPark
        {
            get => _atPark;
            set
            {
                if (_atPark != value)
                {
                    _atPark = value;
                    OnPropertyChanged();
                }
            }
        }

        public DriveRate TrackingRate
        {
            get => _trackingRate;
            set
            {
                if (_trackingRate != value)
                {
                    _trackingRate = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Reset rate values if not Sidereal
                    if (value != DriveRate.Sidereal)
                    {
                        // Rates are reset by the mount driver
                    }
                }
            }
        }

        public string GpsComPort
        {
            get => _gpsComPort;
            set
            {
                if (_gpsComPort != value)
                {
                    _gpsComPort = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        public SerialSpeed GpsBaudRate
        {
            get => _gpsBaudRate;
            set
            {
                if (_gpsBaudRate != value)
                {
                    _gpsBaudRate = value;
                    OnPropertyChanged();
                }
            }
        }

        public Parity GpsParity
        {
            get => _gpsParity;
            set
            {
                if (_gpsParity != value)
                {
                    _gpsParity = value;
                    OnPropertyChanged();
                }
            }
        }

        public StopBits GpsStopBits
        {
            get => _gpsStopBits;
            set
            {
                if (_gpsStopBits != value)
                {
                    _gpsStopBits = value;
                    OnPropertyChanged();
                }
            }
        }

        public int GpsDataBits
        {
            get => _gpsDataBits;
            set
            {
                if (_gpsDataBits != value)
                {
                    _gpsDataBits = value;
                    OnPropertyChanged();
                }
            }
        }

        public int GpsTimeout
        {
            get => _gpsTimeout;
            set
            {
                if (_gpsTimeout != value)
                {
                    _gpsTimeout = value;
                    OnPropertyChanged();
                }
            }
        }

        public Handshake GpsHandshake
        {
            get => _gpsHandshake;
            set
            {
                if (_gpsHandshake != value)
                {
                    _gpsHandshake = value;
                    OnPropertyChanged();
                }
            }
        }

        public string CdcAddress
        {
            get => _cdcAddress;
            set
            {
                if (_cdcAddress != value)
                {
                    _cdcAddress = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        public int CdcPort
        {
            get => _cdcPort;
            set
            {
                if (_cdcPort != value)
                {
                    _cdcPort = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool TrackAfterUnpark
        {
            get => _trackAfterUnpark;
            set
            {
                if (_trackAfterUnpark != value)
                {
                    _trackAfterUnpark = value;
                    OnPropertyChanged();
                }
            }
        }

        public SlewSpeed HcSpeed
        {
            get => _hcSpeed;
            set
            {
                if (_hcSpeed != value)
                {
                    _hcSpeed = value;
                    OnPropertyChanged();
                }
            }
        }

        public HcMode HcMode
        {
            get => _hcMode;
            set
            {
                if (_hcMode != value)
                {
                    _hcMode = value;
                    OnPropertyChanged();
                }
            }
        }

        public PolarMode PolarMode
        {
            get => _polarMode;
            set
            {
                if (_polarMode != value)
                {
                    _polarMode = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 2: Location & Custom Gearing (11 properties)

        public double Latitude
        {
            get => _latitude;
            set
            {
                if (Math.Abs(_latitude - value) > 0.0001)
                {
                    _latitude = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Update southern hemisphere flag
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.SetSouthernHemisphere);
                    }
                }
            }
        }

        public double Longitude
        {
            get => _longitude;
            set
            {
                if (Math.Abs(_longitude - value) > 0.0001)
                {
                    _longitude = value;
                    OnPropertyChanged();
                }
            }
        }

        public double Elevation
        {
            get => _elevation;
            set
            {
                if (Math.Abs(_elevation - value) > 0.01)
                {
                    _elevation = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool CustomGearing
        {
            get => _customGearing;
            set
            {
                if (_customGearing != value)
                {
                    _customGearing = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CustomRa360Steps
        {
            get => _customRa360Steps;
            set
            {
                if (_customRa360Steps != value)
                {
                    _customRa360Steps = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CustomRaWormTeeth
        {
            get => _customRaWormTeeth;
            set
            {
                if (_customRaWormTeeth != value)
                {
                    _customRaWormTeeth = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CustomDec360Steps
        {
            get => _customDec360Steps;
            set
            {
                if (_customDec360Steps != value)
                {
                    _customDec360Steps = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CustomDecWormTeeth
        {
            get => _customDecWormTeeth;
            set
            {
                if (_customDecWormTeeth != value)
                {
                    _customDecWormTeeth = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CustomRaTrackingOffset
        {
            get => _customRaTrackingOffset;
            set
            {
                if (_customRaTrackingOffset != value)
                {
                    _customRaTrackingOffset = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CustomDecTrackingOffset
        {
            get => _customDecTrackingOffset;
            set
            {
                if (_customDecTrackingOffset != value)
                {
                    _customDecTrackingOffset = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool AllowAdvancedCommandSet
        {
            get => _allowAdvancedCommandSet;
            set
            {
                if (_allowAdvancedCommandSet != value)
                {
                    _allowAdvancedCommandSet = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 3: Tracking Rates (8 properties)

        public double SiderealRate
        {
            get => _siderealRate;
            set
            {
                if (Math.Abs(_siderealRate - value) > 0.0001)
                {
                    _siderealRate = value;
                    OnPropertyChanged();
                }
            }
        }

        public double LunarRate
        {
            get => _lunarRate;
            set
            {
                if (Math.Abs(_lunarRate - value) > 0.0001)
                {
                    _lunarRate = value;
                    OnPropertyChanged();
                }
            }
        }

        public double SolarRate
        {
            get => _solarRate;
            set
            {
                if (Math.Abs(_solarRate - value) > 0.0001)
                {
                    _solarRate = value;
                    OnPropertyChanged();
                }
            }
        }

        public double KingRate
        {
            get => _kingRate;
            set
            {
                if (Math.Abs(_kingRate - value) > 0.0001)
                {
                    _kingRate = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AxisTrackingLimit
        {
            get => _axisTrackingLimit;
            set
            {
                if (Math.Abs(_axisTrackingLimit - value) > 0.01)
                {
                    _axisTrackingLimit = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AxisTrackingLimitMargin
        {
            get => _axisTrackingLimitMargin;
            set
            {
                if (Math.Abs(_axisTrackingLimitMargin - value) > 0.01)
                {
                    _axisTrackingLimitMargin = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AxisHzTrackingLimit
        {
            get => _axisHzTrackingLimit;
            set
            {
                if (Math.Abs(_axisHzTrackingLimit - value) > 0.01)
                {
                    _axisHzTrackingLimit = value;
                    OnPropertyChanged();
                }
            }
        }

        public int CheckInterval
        {
            get => _checkInterval;
            set
            {
                if (_checkInterval != value)
                {
                    _checkInterval = value;
                    OnPropertyChanged();
                }
            }
        }

        public int AltAzTrackingUpdateInterval
        {
            get => _altAzTrackingUpdateInterval;
            set
            {
                if (_altAzTrackingUpdateInterval != value)
                {
                    _altAzTrackingUpdateInterval = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 4: Guiding (8 properties with SIDE EFFECTS)

        public int MinPulseRa
        {
            get => _minPulseRa;
            set
            {
                if (_minPulseRa != value)
                {
                    _minPulseRa = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.MinPulseRa);
                    }
                }
            }
        }

        public int MinPulseDec
        {
            get => _minPulseDec;
            set
            {
                if (_minPulseDec != value)
                {
                    _minPulseDec = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.MinPulseDec);
                    }
                }
            }
        }

        public bool DecPulseToGoTo
        {
            get => _decPulseToGoTo;
            set
            {
                if (_decPulseToGoTo != value)
                {
                    _decPulseToGoTo = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.DecPulseToGoTo);
                    }
                }
            }
        }

        public int St4GuideRate
        {
            get => _st4GuideRate;
            set
            {
                if (_st4GuideRate != value)
                {
                    _st4GuideRate = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.SetSt4Guiderate);
                    }
                }
            }
        }

        public double GuideRateOffsetX
        {
            get => _guideRateOffsetX;
            set
            {
                if (Math.Abs(_guideRateOffsetX - value) > 0.0001)
                {
                    _guideRateOffsetX = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Update guide rates
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner.SetGuideRates();
                    }
                }
            }
        }

        public double GuideRateOffsetY
        {
            get => _guideRateOffsetY;
            set
            {
                if (Math.Abs(_guideRateOffsetY - value) > 0.0001)
                {
                    _guideRateOffsetY = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Update guide rates
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner.SetGuideRates();
                    }
                }
            }
        }

        public int RaBacklash
        {
            get => _raBacklash;
            set
            {
                if (_raBacklash != value)
                {
                    _raBacklash = value;
                    OnPropertyChanged();
                }
            }
        }

        public int DecBacklash
        {
            get => _decBacklash;
            set
            {
                if (_decBacklash != value)
                {
                    _decBacklash = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 5: Optics & Camera (6 properties)

        public double FocalLength
        {
            get => _focalLength;
            set
            {
                if (Math.Abs(_focalLength - value) > 0.01)
                {
                    _focalLength = value;
                    OnPropertyChanged();
                }
            }
        }

        public double EyepieceFs
        {
            get => _eyepieceFs;
            set
            {
                if (Math.Abs(_eyepieceFs - value) > 0.01)
                {
                    _eyepieceFs = value;
                    OnPropertyChanged();
                }
            }
        }

        public double ApertureArea => _apertureArea;
        public double ApertureDiameter => _apertureDiameter;

        #endregion

        #region Batch 6: Advanced Settings (7 properties with SIDE EFFECTS)

        public double MaxSlewRate
        {
            get => _maxSlewRate;
            set
            {
                if (Math.Abs(_maxSlewRate - value) > 0.001)
                {
                    _maxSlewRate = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Update slew rates
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner.SetSlewRates(value);
                    }
                }
            }
        }

        public bool FullCurrent
        {
            get => _fullCurrent;
            set
            {
                if (_fullCurrent != value)
                {
                    _fullCurrent = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.FullCurrent);
                    }
                }
            }
        }

        public bool Encoders
        {
            get => _encoders;
            set
            {
                if (_encoders != value)
                {
                    _encoders = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.Encoders);
                    }
                }
            }
        }

        public bool AlternatingPPec
        {
            get => _alternatingPPec;
            set
            {
                if (_alternatingPPec != value)
                {
                    _alternatingPPec = value;
                    OnPropertyChanged();

                    // SIDE EFFECT: Send to mount
                    if (_owner?.IsMountRunning == true)
                    {
                        _owner?.SkyTasks(MountTaskName.AlternatingPpec);
                    }
                }
            }
        }

        public bool Refraction
        {
            get => _refraction;
            set
            {
                if (_refraction != value)
                {
                    _refraction = value;
                    OnPropertyChanged();
                }
            }
        }

        public double GotoPrecision => _gotoPrecision;

        #endregion

        #region Batch 7: Home & Park (9 properties)

        public double HomeAxisX
        {
            get => _homeAxisX;
            set
            {
                if (Math.Abs(_homeAxisX - value) > 0.001)
                {
                    _homeAxisX = value;
                    OnPropertyChanged();
                }
            }
        }

        public double HomeAxisY
        {
            get => _homeAxisY;
            set
            {
                if (Math.Abs(_homeAxisY - value) > 0.001)
                {
                    _homeAxisY = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AutoHomeAxisX
        {
            get => _autoHomeAxisX;
            set
            {
                if (Math.Abs(_autoHomeAxisX - value) > 0.001)
                {
                    _autoHomeAxisX = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AutoHomeAxisY
        {
            get => _autoHomeAxisY;
            set
            {
                if (Math.Abs(_autoHomeAxisY - value) > 0.001)
                {
                    _autoHomeAxisY = value;
                    OnPropertyChanged();
                }
            }
        }

        public string ParkName
        {
            get => _parkName;
            set
            {
                if (_parkName != value)
                {
                    _parkName = value ?? "Default";
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>
        /// Park axes position in mount axes values
        /// Polar mode: Stored as Az/Alt (NH convention) in JSON, converted to/from axis coordinates
        /// AltAz and German Polar modes: Stored directly as axis coordinates
        /// </summary>
        public double[] ParkAxes
        {
            get
            {
                // AltAz and German Polar: Return cached axis coordinates directly
                if (_alignmentMode != AlignmentMode.Polar)
                {
                    return _parkAxes;
                }

                // Polar mode: Return cached axis coordinates if available
                if (!double.IsNaN(_parkAxes[0]) && !double.IsNaN(_parkAxes[1]))
                {
                    return _parkAxes;
                }

                // Load from JSON settings service
                var settings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                var storedAzAlt = settings.ParkAxes;

                if (storedAzAlt == null || storedAzAlt.Length != 2)
                {
                    var monitorItem = new MonitorEntry
                    {
                        Datetime = HiResDateTime.UtcNow,
                        DeviceNumber = _deviceNumber,
                        Device = MonitorDevice.Server,
                        Category = MonitorCategory.Mount,
                        Type = MonitorType.Warning,
                        Method = MethodBase.GetCurrentMethod()?.Name,
                        Thread = Environment.CurrentManagedThreadId,
                        Message = "ParkAxes.Get|Polar mode: storedAzAlt is null or invalid length - returning NaN"
                    };
                    MonitorLog.LogToMonitor(monitorItem);
                    return [double.NaN, double.NaN];
                }

                double az = storedAzAlt[0];   // Azimuth from storage (NH convention)
                double alt = storedAzAlt[1];  // Altitude from storage

                double[] axes = Axes.AzAltToPolarPark(az, alt, this);
                if (Math.Abs(az) < 0.00001 && Math.Abs(alt - Math.Abs(Latitude)) < 0.00001)
                {
                    axes[0] = 90.0;
                    axes[1] = 90.0;
                }

                // Cache axis coordinates for performance
                _parkAxes = axes;

                return _parkAxes;
            }

            set
            {
                // AltAz and German Polar: Store axis coordinates directly
                if (_alignmentMode != AlignmentMode.Polar)
                {
                    // Check if _parkAxes is initialized before comparing
                    if (_parkAxes != null && _parkAxes.Length >= 2 &&
                        Math.Abs(_parkAxes[0] - value[0]) <= 0.0000000000001 &&
                        Math.Abs(_parkAxes[1] - value[1]) <= 0.0000000000001)
                        return;

                    _parkAxes = value;
                    value[0] = Math.Round(value[0], 6);
                    value[1] = Math.Round(value[1], 6);

                    // Directly update settings service (will be saved by QueueSave)
                    var currentSettings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                    currentSettings.ParkAxes = value;

                    OnPropertyChanged();
                    return;
                }

                // Polar mode: Check if value is different (with null/length check)
                if (_parkAxes != null && _parkAxes.Length >= 2 &&
                    Math.Abs(_parkAxes[0] - value[0]) <= 0.0000000000001 &&
                    Math.Abs(_parkAxes[1] - value[1]) <= 0.0000000000001)
                    return;

                // Convert axis coordinates to Az/Alt for storage
                double[] azAlt = Axes.PolarParkToAzAlt(value[0], value[1], this);
                if (Math.Abs(value[0] - 90.0) < 0.00001 && Math.Abs(value[1] - 90.0) < 0.00001)
                {
                    azAlt[0] = 0.0;
                    azAlt[1] = Math.Abs(Latitude);
                }

                // Round and update settings
                azAlt[0] = Math.Round(azAlt[0], 6);
                azAlt[1] = Math.Round(azAlt[1], 6);
                var azAltArray = new[] { azAlt[0], azAlt[1] };

                var settings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                settings.ParkAxes = azAltArray;

                // Cache axis coordinates in memory
                _parkAxes = value;

                OnPropertyChanged();
            }
        }


        /// <summary>
        /// Park positions in mount axes values
        /// Polar mode: Stored as Az/Alt (NH convention) in JSON, converted to/from axis coordinates
        /// AltAz and German Polar modes: Stored directly as axis coordinates
        /// </summary>
        public List<ParkPosition> ParkPositions
        {
            get
            {
                // AltAz and German Polar: Return cached axis coordinates directly
                if (_alignmentMode != AlignmentMode.Polar)
                {
                    return _parkPositions;
                }

                // Polar mode: Return cached axis coordinates if available
                if (_parkPositions != null && _parkPositions.Count > 0)
                {
                    return _parkPositions;
                }

                // Load from JSON settings service
                var settings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                var storedAzAlt = settings.ParkPositions;

                if (storedAzAlt == null || storedAzAlt.Count == 0)
                {
                    return [];
                }

                // Convert each position from Az/Alt to mount axis coordinates
                var axisPositions = new List<ParkPosition>();

                foreach (var azAltPos in storedAzAlt)
                {
                    double[] axes = Axes.AzAltToPolarPark(azAltPos.X, azAltPos.Y, this);
                    if (Math.Abs(azAltPos.X) < 0.00001 && Math.Abs(azAltPos.Y - Math.Abs(Latitude)) < 0.00001)
                    {
                        axes[0] = 90.0;
                        axes[1] = 90.0;
                    }

                    // Create ParkPosition with axis coordinates
                    axisPositions.Add(new ParkPosition(AlignmentMode)
                    {
                        Name = azAltPos.Name,
                        X = Math.Round(axes[0], 6),  // Axis X
                        Y = Math.Round(axes[1], 6)   // Axis Y
                    });
                }

                // Cache axis coordinates for performance
                _parkPositions = axisPositions;
                return _parkPositions;
            }

            set
            {
                // AltAz and German Polar: Store axis coordinates directly
                if (_alignmentMode != AlignmentMode.Polar)
                {
                    _parkPositions = [.. value.OrderBy(p => p.Name)];

                    // Update settings service
                    var currentSettings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                    currentSettings.ParkPositions = [.. _parkPositions.Select(p =>
                        new Settings.Models.SkySettings.ParkPosition { Name = p.Name, X = p.X, Y = p.Y })];

                    OnPropertyChanged();
                    return;
                }

                // Polar mode: Convert axis coordinates to Az/Alt for storage
                var azAltPositions = new List<ParkPosition>();

                foreach (var axisPos in value)
                {
                    // Convert Mount axis positions → Az/Alt
                    double[] azAlt = Axes.PolarParkToAzAlt(axisPos.X, axisPos.Y, this);
                    if (Math.Abs(axisPos.X - 90.0) < 0.00001 && Math.Abs(axisPos.Y - 90.0) < 0.00001)
                    {
                        azAlt[0] = 0.0;
                        azAlt[1] = Math.Abs(Latitude);
                    }

                    // Create ParkPosition with Az/Alt coordinates for storage (NH convention)
                    azAltPositions.Add(new ParkPosition
                    (
                        axisPos.Name,
                        Math.Round(azAlt[0], 6),   // Azimuth (NH convention)
                        Math.Round(azAlt[1], 6)   // Altitude (no adjustment)
                    ));
                }

                // Update settings service with Az/Alt (ordered by name)
                var orderedList = azAltPositions.OrderBy(p => p.Name).ToList();
                var settings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                settings.ParkPositions = [.. orderedList.Select(p =>
                    new Settings.Models.SkySettings.ParkPosition { Name = p.Name, X = p.X, Y = p.Y })];

                // Cache axis coordinates in memory for performance
                _parkPositions = [.. value.OrderBy(p => p.Name)];

                OnPropertyChanged();
            }
        }

        public string ParkLimitName
        {
            get => _parkLimitName;
            set
            {
                if (_parkLimitName != value)
                {
                    _parkLimitName = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 8: Limits (11 properties)

        public bool LimitsOn
        {
            get => _limitsOn;
            set
            {
                if (_limitsOn != value)
                {
                    _limitsOn = value;
                    OnPropertyChanged();
                }
            }
        }

        public double HourAngleLimit
        {
            get => _hourAngleLimit;
            set
            {
                if (Math.Abs(_hourAngleLimit - value) > 0.01)
                {
                    _hourAngleLimit = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AxisLimitX
        {
            get => _axisLimitX;
            set
            {
                if (Math.Abs(_axisLimitX - value) > 0.01)
                {
                    _axisLimitX = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AxisUpperLimitY
        {
            get => _axisUpperLimitY;
            set
            {
                if (Math.Abs(_axisUpperLimitY - value) > 0.01)
                {
                    _axisUpperLimitY = value;
                    OnPropertyChanged();
                }
            }
        }

        public double AxisLowerLimitY
        {
            get => _axisLowerLimitY;
            set
            {
                if (Math.Abs(_axisLowerLimitY - value) > 0.01)
                {
                    _axisLowerLimitY = value;
                    OnPropertyChanged();
                }
            }
        }

        public double HorizonLimit
        {
            get => _horizonLimit;
            set
            {
                if (Math.Abs(_horizonLimit - value) > 0.01)
                {
                    _horizonLimit = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool SyncLimitOn
        {
            get => _syncLimitOn;
            set
            {
                if (_syncLimitOn != value)
                {
                    _syncLimitOn = value;
                    OnPropertyChanged();
                }
            }
        }

        public LimitAction HorizonTrackingAction
        {
            get => _horizonTrackingAction;
            set
            {
                if (_horizonTrackingAction != value)
                {
                    _horizonTrackingAction = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Advanced: false disables hardware limit protection.</summary>
        public bool HardwareLimitsEnabled
        {
            get => _hardwareLimitsEnabled;
            set
            {
                if (_hardwareLimitsEnabled != value)
                {
                    _hardwareLimitsEnabled = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Axis 1 index position in raw mount degrees; AxisLimitX is a symmetric range around it.</summary>
        public double AxisIndexX
        {
            get => _axisIndexX;
            set
            {
                if (Math.Abs(_axisIndexX - value) > 0.001)
                {
                    _axisIndexX = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Action when a goto target is below HorizonLimit.</summary>
        public LimitAction HorizonLimitAction
        {
            get => _horizonLimitAction;
            set
            {
                if (_horizonLimitAction != value)
                {
                    _horizonLimitAction = value;
                    OnPropertyChanged();
                }
            }
        }

        public LimitAction MeridianTrackingAction
        {
            get => _meridianTrackingAction;
            set
            {
                if (_meridianTrackingAction != value)
                {
                    _meridianTrackingAction = value;
                    OnPropertyChanged();
                }
            }
        }

        public string ParkHzLimitName
        {
            get => _parkHzLimitName;
            set
            {
                if (_parkHzLimitName != value)
                {
                    _parkHzLimitName = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        public int SyncLimit => _syncLimit;

        #endregion

        #region Batch 9: PPEC

        public bool PPecOn
        {
            get => _pPecOn;
            set
            {
                if (_pPecOn != value)
                {
                    _pPecOn = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region PEC

        /// <summary>Name of the PEC model (a file in the device PEC folder) to play; empty for none. Playback itself is never persisted on.</summary>
        public string PecModelName
        {
            get => _pecModelName;
            set
            {
                var name = (value ?? string.Empty).Trim();
                if (_pecModelName != name)
                {
                    _pecModelName = name;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Playback gain, 0 to 1.2.</summary>
        public double PecGain
        {
            get => _pecGain;
            set
            {
                var v = double.IsFinite(value) ? Math.Clamp(value, 0, 1.2) : 1.0;
                if (_pecGain != v)
                {
                    _pecGain = v;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Playback phase shift in degrees, -180 to 180.</summary>
        public double PecPhaseShiftDegrees
        {
            get => _pecPhaseShiftDegrees;
            set
            {
                var v = double.IsFinite(value) ? Math.Clamp(value, -180, 180) : 0.0;
                if (_pecPhaseShiftDegrees != v)
                {
                    _pecPhaseShiftDegrees = v;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Worm period in seconds; 0 asks the mount.</summary>
        public double PecWormPeriodSeconds
        {
            get => _pecWormPeriodSeconds;
            set
            {
                var v = double.IsFinite(value) && value > 0 ? value : 0.0;
                if (_pecWormPeriodSeconds != v)
                {
                    _pecWormPeriodSeconds = v;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Harmonics fitted to a capture or imported file, 1 to 10.</summary>
        public int PecHarmonics
        {
            get => _pecHarmonics;
            set
            {
                var v = Math.Clamp(value, 1, 10);
                if (_pecHarmonics != v)
                {
                    _pecHarmonics = v;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Worm turns to capture, 1 to 5.</summary>
        public int PecCaptureCycles
        {
            get => _pecCaptureCycles;
            set
            {
                var v = Math.Clamp(value, 1, 5);
                if (_pecCaptureCycles != v)
                {
                    _pecCaptureCycles = v;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Reverse PHD2's right ascension when capturing; use if playback makes PHD2's RA worse.</summary>
        public bool PecReversePhd
        {
            get => _pecReversePhd;
            set
            {
                if (_pecReversePhd != value)
                {
                    _pecReversePhd = value;
                    OnPropertyChanged();
                }
            }
        }

        /// <summary>Identifies the step count and capture the playing model belongs to; empty when unknown.</summary>
        public string PecLineage
        {
            get => _pecLineage;
            set
            {
                var v = (value ?? string.Empty).Trim();
                if (_pecLineage != v)
                {
                    _pecLineage = v;
                    OnPropertyChanged();
                }
            }
        }
        /// <summary>Start playing the selected model when the mount connects.</summary>
        public bool PecPlayOnConnect
        {
            get => _pecPlayOnConnect;
            set
            {
                if (_pecPlayOnConnect != value)
                {
                    _pecPlayOnConnect = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 9: PPEC (continued)

        public int PolarLedLevel
        {
            get => _polarLedLevel;
            set
            {
                if (_polarLedLevel != value)
                {
                    _polarLedLevel = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 10: Hand Controller (6 properties)

        public bool HcAntiRa
        {
            get => _hcAntiRa;
            set
            {
                if (_hcAntiRa != value)
                {
                    _hcAntiRa = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool HcAntiDec
        {
            get => _hcAntiDec;
            set
            {
                if (_hcAntiDec != value)
                {
                    _hcAntiDec = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool HcFlipEw
        {
            get => _hcFlipEw;
            set
            {
                if (_hcFlipEw != value)
                {
                    _hcFlipEw = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool HcFlipNs
        {
            get => _hcFlipNs;
            set
            {
                if (_hcFlipNs != value)
                {
                    _hcFlipNs = value;
                    OnPropertyChanged();
                }
            }
        }

        public List<HcPulseGuide> HcPulseGuides
        {
            get => _hcPulseGuides;
            set
            {
                _hcPulseGuides = value ?? [];
                OnPropertyChanged();
            }
        }

        public bool DisableKeysOnGoTo
        {
            get => _disableKeysOnGoTo;
            set
            {
                if (_disableKeysOnGoTo != value)
                {
                    _disableKeysOnGoTo = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool HcOneClickStart
        {
            get => _hcOneClickStart;
            set
            {
                if (_hcOneClickStart != value)
                {
                    _hcOneClickStart = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region Batch 11:

        public double Temperature
        {
            get => _temperature;
            set
            {
                if (Math.Abs(_temperature - value) > 0.01)
                {
                    _temperature = value;
                    OnPropertyChanged();
                }
            }
        }

        public string DeviceDescription => _deviceDescription;
        public bool AutoTrack => _autoTrack;
        public int RaTrackingOffset => _raTrackingOffset;

        #endregion

        #region Batch 12: Capabilities (28 properties)

        public bool CanAlignMode => _canAlignMode;
        public bool CanAltAz => _canAltAz;
        public bool CanEquatorial => _canEquatorial;
        public bool CanFindHome => _canFindHome;
        public bool CanLatLongElev => _canLatLongElev;
        public bool CanOptics => _canOptics;
        public bool CanPark => _canPark;
        public bool CanPulseGuide => _canPulseGuide;
        public bool CanSetEquRates => _canSetEquRates;
        public bool CanSetDeclinationRate => _canSetDeclinationRate;
        public bool CanSetGuideRates => _canSetGuideRates;

        public bool CanSetPark
        {
            get => _canSetPark;
            set
            {
                if (_canSetPark != value)
                {
                    _canSetPark = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool CanSetPierSide
        {
            get => _canSetPierSide;
            set
            {
                if (_canSetPierSide != value)
                {
                    _canSetPierSide = value;
                    OnPropertyChanged();
                }
            }
        }

        public bool CanSetRightAscensionRate => _canSetRightAscensionRate;
        public bool CanSetTracking => _canSetTracking;
        public bool CanSiderealTime => _canSiderealTime;
        public bool CanSlew => _canSlew;
        public bool CanSlewAltAz => _canSlewAltAz;
        public bool CanSlewAltAzAsync => _canSlewAltAzAsync;
        public bool CanSlewAsync => _canSlewAsync;
        public bool CanSync => _canSync;
        public bool CanSyncAltAz => _canSyncAltAz;
        public bool CanTrackingRates => _canTrackingRates;
        public bool CanUnPark => _canUnPark;
        public bool NoSyncPastMeridian => _noSyncPastMeridian;
        public int NumMoveAxis => _numMoveAxis;

        #endregion

        #region Batch 13: Voice Settings (3 properties)

        public string VoiceName
        {
            get => _voiceName;
            set
            {
                if (_voiceName != value)
                {
                    _voiceName = value ?? string.Empty;
                    OnPropertyChanged();
                }
            }
        }

        public int VoiceVolume
        {
            get => _voiceVolume;
            set
            {
                var clamped = Math.Clamp(value, 0, 100);
                if (_voiceVolume != clamped)
                {
                    _voiceVolume = clamped;
                    OnPropertyChanged();
                }
            }
        }

        public bool VoiceActive
        {
            get => _voiceActive;
            set
            {
                if (_voiceActive != value)
                {
                    _voiceActive = value;
                    OnPropertyChanged();
                }
            }
        }

        #endregion

        #region JSON Persistence Methods

        /// <summary>
        /// Load settings from active profile or fall back to JSON
        /// </summary>
        /// <returns>Settings model from profile or JSON</returns>
        /// <summary>
        /// Apply settings from SkySettings model to instance fields
        /// This is the single source of truth for all settings mapping
        /// </summary>
        /// <param name="settings">Settings model (from profile or JSON)</param>
        public void ApplySettings(Settings.Models.SkySettings settings)
        {
            try
            {
                // Store device number for persistence
                _deviceNumber = settings.DeviceNumber;

                // Connection & Mount
                if (Enum.TryParse<MountType>(settings.Mount, true, out var mountType))
                    _mount = mountType;
                _port = settings.Port ?? "COM1";
                _baudRate = (SerialSpeed)settings.BaudRate;
                _dataBits = settings.DataBits > 0 ? settings.DataBits : 8;
                _readTimeout = settings.ReadTimeout > 0 ? settings.ReadTimeout : 5000;
                if (Enum.TryParse<Handshake>(settings.Handshake, true, out var hs))
                    _handShake = hs;
                _dtrEnable = settings.DTREnable;
                _rtsEnable = settings.RTSEnable;
                if (Enum.TryParse<AlignmentMode>(settings.AlignmentMode, true, out var alignMode))
                    _alignmentMode = alignMode;
                if (Enum.TryParse<EquatorialCoordinateType>(settings.EquatorialCoordinateType, true, out var eqType))
                    _equatorialCoordinateType = eqType;
                _atPark = settings.AtPark;
                if (Enum.TryParse<DriveRate>(settings.TrackingRate, true, out var trackRate))
                    _trackingRate = trackRate;
                _gpsComPort = settings.GpsPort ?? string.Empty;
                _gpsBaudRate = Enum.IsDefined(typeof(SerialSpeed), settings.GpsBaudRate)
                    ? (SerialSpeed)settings.GpsBaudRate
                    : SerialSpeed.ps9600;
                _gpsParity = Enum.TryParse<Parity>(settings.GpsParity, true, out var gpsPar) ? gpsPar : Parity.None;
                _gpsStopBits = Enum.TryParse<StopBits>(settings.GpsStopBits, true, out var gpsStop) ? gpsStop : StopBits.One;
                _gpsDataBits = settings.GpsDataBits > 0 ? settings.GpsDataBits : 8;
                _gpsTimeout = settings.GpsTimeout > 0 ? settings.GpsTimeout : 5;
                _gpsHandshake = Enum.TryParse<Handshake>(settings.GpsHandshake, true, out var gpsHs) ? gpsHs : Handshake.None;
                _cdcAddress = settings.CdcAddress;
                _cdcPort = settings.CdcPort;
                _trackAfterUnpark = settings.TrackAfterUnpark;

                if (Enum.TryParse<SlewSpeed>(settings.HcSpeed, true, out var hcSpd))
                    _hcSpeed = hcSpd;
                if (Enum.TryParse<HcMode>(settings.HcMode, true, out var hcMd))
                    _hcMode = hcMd;
                if (Enum.TryParse<PolarMode>(settings.PolarMode, true, out var polMd))
                    _polarMode = polMd;

                // Location & Custom Gearing
                _latitude = settings.Latitude;
                _longitude = settings.Longitude;
                _elevation = settings.Elevation;
                _customGearing = settings.CustomGearing;
                _customRa360Steps = settings.CustomRa360Steps;
                _customRaWormTeeth = settings.CustomRaWormTeeth;
                _customDec360Steps = settings.CustomDec360Steps;
                _customDecWormTeeth = settings.CustomDecWormTeeth;
                _customRaTrackingOffset = settings.CustomRaTrackingOffset;
                _customDecTrackingOffset = settings.CustomDecTrackingOffset;
                _allowAdvancedCommandSet = settings.AllowAdvancedCommandSet;

                // Tracking Rates
                _siderealRate = settings.SiderealRate;
                _lunarRate = settings.LunarRate;
                _solarRate = settings.SolarRate;
                _kingRate = settings.KingRate;
                _axisTrackingLimit = settings.AxisTrackingLimit;
                _axisTrackingLimitMargin = settings.AxisTrackingLimitMargin;
                _axisHzTrackingLimit = settings.AxisHzTrackingLimit;
                _checkInterval = settings.CheckInterval;
                _altAzTrackingUpdateInterval = settings.AltAzTrackingUpdateInterval;

                // Guiding
                _minPulseRa = settings.MinPulseRa;
                _minPulseDec = settings.MinPulseDec;
                _decPulseToGoTo = settings.DecPulseToGoTo;
                _st4GuideRate = settings.St4Guiderate;
                _guideRateOffsetX = settings.GuideRateOffsetX;
                _guideRateOffsetY = settings.GuideRateOffsetY;
                _raBacklash = settings.RaBacklash;
                _decBacklash = settings.DecBacklash;

                // Optics
                _focalLength = settings.FocalLength;
                _eyepieceFs = settings.EyepieceFS;
                _apertureArea = settings.ApertureArea;
                _apertureDiameter = settings.ApertureDiameter;

                // Advanced
                _maxSlewRate = settings.MaximumSlewRate;
                _fullCurrent = settings.FullCurrent;
                _encoders = settings.EncodersOn;
                _alternatingPPec = settings.AlternatingPPEC;
                _refraction = settings.Refraction;
                _gotoPrecision = settings.GotoPrecision;

                // Home & Park
                _homeAxisX = settings.HomeAxisX;
                _homeAxisY = settings.HomeAxisY;
                _autoHomeAxisX = settings.AutoHomeAxisX;
                _autoHomeAxisY = settings.AutoHomeAxisY;
                _parkName = settings.ParkName ?? "Default";

                // Load ParkAxes - raw assignment for AltAz/GermanPolar, NaN for Polar (forces transformation)
                if (_alignmentMode == AlignmentMode.Polar)
                {
                    _parkAxes = [double.NaN, double.NaN]; // Force lazy load + transformation
                }
                else
                {
                    _parkAxes = settings.ParkAxes ?? [double.NaN, double.NaN];
                }

                // Load ParkPositions - raw assignment (transformation handled by property getter if needed)
                if (_alignmentMode == AlignmentMode.Polar)
                {
                    _parkPositions = []; // Force lazy load + transformation
                }
                else
                {
                    _parkPositions = settings.ParkPositions?.Select(p =>
                        new ParkPosition ( p.Name, p.X, p.Y )).ToList() ?? [];
                }

                _parkLimitName = settings.ParkLimitName ?? string.Empty;

                // Limits
                _limitsOn = settings.LimitsOn;
                _hourAngleLimit = settings.HourAngleLimit;
                _horizonLimit = settings.HorizonLimit;
                _axisLimitX = settings.AxisLimitX;
                _axisUpperLimitY = settings.AxisUpperLimitY;
                _axisLowerLimitY = settings.AxisLowerLimitY;
                _syncLimitOn = settings.SyncLimitOn;
                _horizonTrackingAction = ParseLimitAction(settings.HorizonTrackingAction);
                _meridianTrackingAction = ParseLimitAction(settings.MeridianTrackingAction);
                _hardwareLimitsEnabled = settings.HardwareLimitsEnabled;
                _axisIndexX = settings.AxisIndexX;
                _horizonLimitAction = ParseLimitAction(settings.HorizonLimitAction);
                _parkHzLimitName = settings.ParkHzLimitName ?? string.Empty;
                _syncLimit = settings.SyncLimit;

                // PPEC
                _pPecOn = settings.PpecOn;
                _polarLedLevel = settings.PolarLedLevel;

                // PEC
                _pecModelName = (settings.PecModel ?? string.Empty).Trim();
                _pecGain = double.IsFinite(settings.PecGain) ? Math.Clamp(settings.PecGain, 0, 1.2) : 1.0;
                _pecPhaseShiftDegrees = double.IsFinite(settings.PecPhaseShiftDegrees) ? Math.Clamp(settings.PecPhaseShiftDegrees, -180, 180) : 0.0;
                _pecWormPeriodSeconds = double.IsFinite(settings.PecWormPeriodSeconds) && settings.PecWormPeriodSeconds > 0 ? settings.PecWormPeriodSeconds : 0.0;
                _pecHarmonics = Math.Clamp(settings.PecHarmonics, 1, 10);
                _pecCaptureCycles = Math.Clamp(settings.PecCaptureCycles, 1, 5);
                _pecPlayOnConnect = settings.PecPlayOnConnect;
                _pecReversePhd = settings.PecReversePhd;
                _pecLineage = (settings.PecLineage ?? string.Empty).Trim();

                // Hand Controller
                _hcAntiRa = settings.HcAntiRa;
                _hcAntiDec = settings.HcAntiDec;
                _hcFlipEw = settings.HcFlipEW;
                _hcFlipNs = settings.HcFlipNS;
                _disableKeysOnGoTo = settings.DisableKeysOnGoTo;
                _hcOneClickStart = settings.HcOneClickStart;
                _hcPulseGuides = [.. settings.HcPulseGuides.Select(g => new HcPulseGuide { Speed = g.Speed, Duration = g.Duration, Interval = g.Interval, Rate = g.Rate })];

                // Miscellaneous
                _temperature = settings.Temperature;
                _deviceDescription = settings.DeviceDescription ?? "GreenSwamp Alpaca Server";
                _autoTrack = settings.AutoTrack;
                _raTrackingOffset = settings.RATrackingOffset;

                // Voice Settings
                _voiceName = settings.VoiceName ?? string.Empty;
                _voiceVolume = Math.Clamp(settings.VoiceVolume, 0, 100);
                _voiceActive = settings.VoiceActive;

                // Capabilities (read-only)
                _canAlignMode = settings.CanAlignMode;
                _canAltAz = settings.CanAltAz;
                _canEquatorial = settings.CanEquatorial;
                _canFindHome = settings.CanFindHome;
                _canLatLongElev = settings.CanLatLongElev;
                _canOptics = settings.CanOptics;
                _canPark = settings.CanPark;
                _canPulseGuide = settings.CanPulseGuide;
                _canSetEquRates = settings.CanSetEquRates;
                _canSetDeclinationRate = settings.CanSetDeclinationRate;
                _canSetGuideRates = settings.CanSetGuideRates;
                _canSetPark = settings.CanSetPark;
                _canSetPierSide = settings.CanSetPierSide;
                _canSetRightAscensionRate = settings.CanSetRightAscensionRate;
                _canSetTracking = settings.CanSetTracking;
                _canSiderealTime = settings.CanSiderealTime;
                _canSlew = settings.CanSlew;
                _canSlewAltAz = settings.CanSlewAltAz;
                _canSlewAltAzAsync = settings.CanSlewAltAzAsync;
                _canSlewAsync = settings.CanSlewAsync;
                _canSync = settings.CanSync;
                _canSyncAltAz = settings.CanSyncAltAz;
                _canTrackingRates = settings.CanTrackingRates;
                _canUnPark = settings.CanUnpark;
                _noSyncPastMeridian = settings.NoSyncPastMeridian;
                _numMoveAxis = settings.NumMoveAxis;

                LogSettings("AppliedSettings", $"Port:{_port}");
            }
            catch (Exception ex)
            {
                LogSettings("ApplySettingsFailed", ex.Message);
            }
        }

        /// <summary>
        /// Queue auto-save (debounced 2 seconds)
        /// </summary>
        private void QueueSave()
        {
            _saveCts?.Cancel();
            _saveCts = new CancellationTokenSource();

            Task.Delay(2000, _saveCts.Token).ContinueWith(_ =>
            {
                if (!_.IsCanceled)
                    SaveAsync().GetAwaiter().GetResult();
            }, TaskScheduler.Default);
        }

        /// <summary>
        /// Save all settings to JSON
        /// </summary>
        public async Task SaveAsync()
        {
            try
            {
                var settings = _settingsService.GetDeviceSettings(_deviceNumber) ?? new Settings.Models.SkySettings();
                settings.DeviceNumber = _deviceNumber;

                // Map fields to JSON model
                settings.Mount = _mount.ToString();
                settings.Port = _port;
                settings.BaudRate = (int)_baudRate;
                settings.AlignmentMode = _alignmentMode.ToString();
                settings.EquatorialCoordinateType = _equatorialCoordinateType.ToString();
                settings.AtPark = _atPark;
                settings.TrackingRate = _trackingRate.ToString();
                settings.GpsPort = _gpsComPort;
                settings.GpsBaudRate = (int)_gpsBaudRate;
                settings.GpsParity = _gpsParity.ToString();
                settings.GpsStopBits = _gpsStopBits.ToString();
                settings.GpsDataBits = _gpsDataBits;
                settings.GpsTimeout = _gpsTimeout;
                settings.GpsHandshake = _gpsHandshake.ToString();
                settings.CdcAddress = _cdcAddress;
                settings.CdcPort = _cdcPort;
                settings.TrackAfterUnpark = _trackAfterUnpark;
                settings.HcSpeed = _hcSpeed.ToString();
                settings.HcMode = _hcMode.ToString();
                settings.PolarMode = _polarMode.ToString();

                settings.Latitude = _latitude;
                settings.Longitude = _longitude;
                settings.Elevation = _elevation;
                settings.CustomGearing = _customGearing;
                settings.CustomRa360Steps = _customRa360Steps;
                settings.CustomRaWormTeeth = _customRaWormTeeth;
                settings.CustomDec360Steps = _customDec360Steps;
                settings.CustomDecWormTeeth = _customDecWormTeeth;
                settings.CustomRaTrackingOffset = _customRaTrackingOffset;
                settings.CustomDecTrackingOffset = _customDecTrackingOffset;
                settings.AllowAdvancedCommandSet = _allowAdvancedCommandSet;

                settings.SiderealRate = _siderealRate;
                settings.LunarRate = _lunarRate;
                settings.SolarRate = _solarRate;
                settings.KingRate = _kingRate;
                settings.AxisTrackingLimit = _axisTrackingLimit;
                settings.AxisTrackingLimitMargin = _axisTrackingLimitMargin;
                settings.AxisHzTrackingLimit = _axisHzTrackingLimit;
                settings.CheckInterval = _checkInterval;
                settings.AltAzTrackingUpdateInterval = _altAzTrackingUpdateInterval;

                settings.MinPulseRa = _minPulseRa;
                settings.MinPulseDec = _minPulseDec;
                settings.DecPulseToGoTo = _decPulseToGoTo;
                settings.St4Guiderate = _st4GuideRate;
                settings.GuideRateOffsetX = _guideRateOffsetX;
                settings.GuideRateOffsetY = _guideRateOffsetY;
                settings.RaBacklash = _raBacklash;
                settings.DecBacklash = _decBacklash;

                settings.FocalLength = _focalLength;
                settings.EyepieceFS = _eyepieceFs;

                settings.MaximumSlewRate = _maxSlewRate;
                settings.FullCurrent = _fullCurrent;
                settings.EncodersOn = _encoders;
                settings.AlternatingPPEC = _alternatingPPec;
                settings.Refraction = _refraction;

                settings.HomeAxisX = _homeAxisX;
                settings.HomeAxisY = _homeAxisY;
                settings.AutoHomeAxisX = _autoHomeAxisX;
                settings.AutoHomeAxisY = _autoHomeAxisY;
                settings.ParkName = _parkName;
                // Save ParkAxes - preserve Az/Alt values that are already in settings service
                // Property setters have already updated settings service with correct Az/Alt values
                // For Polar mode: settings service contains Az/Alt, _parkAxes contains mount coordinates
                // For other modes: both contain the same axis coordinates
                if (_alignmentMode != AlignmentMode.Polar)
                {
                    // AltAz/GermanPolar: Store axis coordinates directly
                    settings.ParkAxes = _parkAxes;
                }
                // For Polar mode, settings.ParkAxes already has correct Az/Alt from property setter, don't overwrite

                // Save ParkPositions - preserve Az/Alt values that are already in settings service
                if (_alignmentMode != AlignmentMode.Polar)
                {
                    // AltAz/GermanPolar: Store axis coordinates directly
                    settings.ParkPositions = [.. _parkPositions.Select(p =>
                        new Settings.Models.SkySettings.ParkPosition { Name = p.Name, X = p.X, Y = p.Y })];
                }
                // For Polar mode, settings.ParkPositions already has correct Az/Alt from property setter, don't overwrite

                settings.ParkLimitName = _parkLimitName;

                settings.LimitsOn = _limitsOn;
                settings.HourAngleLimit = _hourAngleLimit;
                settings.HorizonLimit = _horizonLimit;
                settings.AxisLimitX = _axisLimitX;
                settings.AxisUpperLimitY = _axisUpperLimitY;
                settings.AxisLowerLimitY = _axisLowerLimitY;
                settings.SyncLimitOn = _syncLimitOn;
                settings.ParkHzLimitName = _parkHzLimitName;
                settings.HorizonTrackingAction = _horizonTrackingAction.ToString();
                settings.MeridianTrackingAction = _meridianTrackingAction.ToString();
                settings.HorizonLimitAction = _horizonLimitAction.ToString();
                settings.HardwareLimitsEnabled = _hardwareLimitsEnabled;
                settings.AxisIndexX = _axisIndexX;

                settings.PpecOn = _pPecOn;
                settings.PolarLedLevel = _polarLedLevel;

                settings.PecModel = _pecModelName;
                settings.PecGain = _pecGain;
                settings.PecPhaseShiftDegrees = _pecPhaseShiftDegrees;
                settings.PecWormPeriodSeconds = _pecWormPeriodSeconds;
                settings.PecHarmonics = _pecHarmonics;
                settings.PecCaptureCycles = _pecCaptureCycles;
                settings.PecPlayOnConnect = _pecPlayOnConnect;
                settings.PecReversePhd = _pecReversePhd;
                settings.PecLineage = _pecLineage;

                settings.HcAntiRa = _hcAntiRa;
                settings.HcAntiDec = _hcAntiDec;
                settings.HcFlipEW = _hcFlipEw;
                settings.HcFlipNS = _hcFlipNs;
                settings.DisableKeysOnGoTo = _disableKeysOnGoTo;
                settings.HcPulseGuides = [.. _hcPulseGuides.Select(g => new Settings.Models.SkySettings.HcPulseGuide { Speed = g.Speed, Duration = g.Duration, Interval = g.Interval, Rate = g.Rate })];

                settings.Temperature = _temperature;

                // Batch 13: Voice Settings
                settings.VoiceName = _voiceName;
                settings.VoiceVolume = _voiceVolume;
                settings.VoiceActive = _voiceActive;

                // Batch 12: Capabilities
                settings.CanAlignMode = _canAlignMode;
                settings.CanAltAz = _canAltAz;
                settings.CanEquatorial = _canEquatorial;
                settings.CanFindHome = _canFindHome;
                settings.CanLatLongElev = _canLatLongElev;
                settings.CanOptics = _canOptics;
                settings.CanPark = _canPark;
                settings.CanPulseGuide = _canPulseGuide;
                settings.CanSetEquRates = _canSetEquRates;
                settings.CanSetDeclinationRate = _canSetDeclinationRate;
                settings.CanSetGuideRates = _canSetGuideRates;
                settings.CanSetPark = _canSetPark;
                settings.CanSetPierSide = _canSetPierSide;
                settings.CanSetRightAscensionRate = _canSetRightAscensionRate;
                settings.CanSetTracking = _canSetTracking;
                settings.CanSiderealTime = _canSiderealTime;
                settings.CanSlew = _canSlew;
                settings.CanSlewAltAz = _canSlewAltAz;
                settings.CanSlewAltAzAsync = _canSlewAltAzAsync;
                settings.CanSlewAsync = _canSlewAsync;
                settings.CanSync = _canSync;
                settings.CanSyncAltAz = _canSyncAltAz;
                settings.CanTrackingRates = _canTrackingRates;
                settings.CanUnpark = _canUnPark;
                settings.NoSyncPastMeridian = _noSyncPastMeridian;
                settings.NumMoveAxis = _numMoveAxis;

                await _settingsService.SaveDeviceSettingsAsync(_deviceNumber, settings);
                LogSettings("SavedToJson", "Success");
            }
            catch (Exception ex)
            {
                LogSettings("SaveToJsonFailed", ex.Message);
            }
        }

        #endregion

        #region Helper Methods

        private static LimitAction ParseLimitAction(string? value)
        {
            return Enum.TryParse<LimitAction>(value, true, out var action)
                ? action
                : LimitAction.None;
        }

        private void LogSettings(string method, string message)
        {
            try
            {
                var monitorItem = new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    DeviceNumber = _deviceNumber,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Mount,
                    Type = MonitorType.Information,
                    Method = $"SkySettings.{method}",
                    Thread = Environment.CurrentManagedThreadId,
                    Message = message
                };
                MonitorLog.LogToMonitor(monitorItem);
            }
            catch
            {
                // Fail silently if logging fails
            }
        }

        #endregion
    }
}
