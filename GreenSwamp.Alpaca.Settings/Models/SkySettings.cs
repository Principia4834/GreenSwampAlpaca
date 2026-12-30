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

using System.ComponentModel.DataAnnotations;
using GreenSwamp.Alpaca.Settings.Attributes;

namespace GreenSwamp.Alpaca.Settings.Models
{
    /// <summary>
    /// Mount settings - all defaults come from appsettings.json
    /// </summary>
    public class SkySettings
    {
        // Device identification
        public int DeviceNumber { get; set; } = 0;
        public string DeviceName { get; set; } = "Telescope";
        public bool Enabled { get; set; } = true;

        // Connection Settings
        [Required]
        [CommonSetting]
        public string Mount { get; set; } = null!;

        [Required]
        [CommonSetting]
        public string Port { get; set; } = null!;

        [CommonSetting]
        public int BaudRate { get; set; }
        [CommonSetting]
        public int DataBits { get; set; }
        [CommonSetting]
        public string Handshake { get; set; } = null!;
        [CommonSetting]
        public int ReadTimeout { get; set; }
        [CommonSetting]
        public bool DTREnable { get; set; }
        [CommonSetting]
        public bool RTSEnable { get; set; }
        
        // Location Settings
        [Range(-90, 90)]
        [CommonSetting]
        public double Latitude { get; set; }

        [Range(-180, 180)]
        [CommonSetting]
        public double Longitude { get; set; }

        [Range(-500, 9000)]
        [CommonSetting]
        public double Elevation { get; set; }

        [CommonSetting]
        public TimeSpan UTCOffset { get; set; }
        
        // Mount Configuration
        [CommonSetting]
        public bool AutoTrack { get; set; }
        [UniqueSetting]
        public string AlignmentMode { get; set; } = null!;
        [CommonSetting]
        public string EquatorialCoordinateType { get; set; } = null!;
        [UniqueSetting]
        public bool AtPark { get; set; }
        
        // Optical Settings
        [CommonSetting]
        public double ApertureDiameter { get; set; }
        [CommonSetting]
        public double ApertureArea { get; set; }
        [CommonSetting]
        public double FocalLength { get; set; }
        
        // Environmental Settings
        [CommonSetting]
        public bool Refraction { get; set; }
        [CommonSetting]
        public double Temperature { get; set; }
        
        // Custom Gearing
        [CommonSetting]
        public bool CustomGearing { get; set; }
        [CommonSetting]
        public int CustomRa360Steps { get; set; }
        [CommonSetting]
        public int CustomRaWormTeeth { get; set; }
        [CommonSetting]
        public int CustomDec360Steps { get; set; }
        [CommonSetting]
        public int CustomDecWormTeeth { get; set; }
        [CommonSetting]
        public int CustomRaTrackingOffset { get; set; }
        [CommonSetting]
        public int CustomDecTrackingOffset { get; set; }

        // Backlash
        [CommonSetting]
        public int RaBacklash { get; set; }
        [CommonSetting]
        public int DecBacklash { get; set; }

        // Pulse Guide Settings
        [CommonSetting]
        public List<HcPulseGuide> HcPulseGuides { get; set; } = [];
        [CommonSetting]
        public int MinPulseRa { get; set; }
        [CommonSetting]
        public int MinPulseDec { get; set; }
        [CommonSetting]
        public bool DecPulseToGoTo { get; set; }
        [CommonSetting]
        public int St4Guiderate { get; set; }
        [CommonSetting]
        public double GuideRateOffsetX { get; set; }
        [CommonSetting]
        public double GuideRateOffsetY { get; set; }

        // Tracking Settings
        [CommonSetting]
        public string TrackingRate { get; set; } = null!;
        [CommonSetting]
        public double SiderealRate { get; set; }
        [CommonSetting]
        public double LunarRate { get; set; }
        [CommonSetting]
        public double SolarRate { get; set; }
        [CommonSetting]
        public double KingRate { get; set; }
        [CommonSetting]
        public int RATrackingOffset { get; set; }
        
        // Home Settings
        [UniqueSetting]
        public double HomeAxisX { get; set; }
        [UniqueSetting]
        public double HomeAxisY { get; set; }
        [UniqueSetting]
        public double AutoHomeAxisX { get; set; }
        [UniqueSetting]
        public double AutoHomeAxisY { get; set; }
        
        // Park Settings
        [UniqueSetting]
        public string ParkName { get; set; } = null!;
        [UniqueSetting]
        public bool TrackAfterUnpark { get; set; } = false;
        [UniqueSetting]
        public string ParkLimitName { get; set; } = null!;
        [UniqueSetting]
        public List<ParkPosition> ParkPositions { get; set; } = [];
        [UniqueSetting]
        public double[] ParkAxes { get; set; } = Array.Empty<double>();

        // Limit Settings
        [UniqueSetting]
        public bool LimitsOn { get; set; }
        [UniqueSetting]
        public double HourAngleLimit { get; set; }
        [UniqueSetting]
        public double HorizonLimit { get; set; }
        [UniqueSetting]
        public bool NoSyncPastMeridian { get; set; }
        [CommonSetting]
        public int SyncLimit { get; set; }
        [CommonSetting]
        public bool SyncLimitOn { get; set; }
        [UniqueSetting]
        public double AxisTrackingLimit { get; set; }
        // Advanced: minimum clearance between the tracking limit and the hardware limit.
        [UniqueSetting]
        public double AxisTrackingLimitMargin { get; set; }
        [UniqueSetting]
        public String HorizonTrackingAction { get; set; } = null!;
        [UniqueSetting]
        public String MeridianTrackingAction { get; set; } = null!;
        [UniqueSetting]
        public string ParkHzLimitName { get; set; } = null!;
        [UniqueSetting]
        public double AxisHzTrackingLimit { get; set; }
        [UniqueSetting]
        public double AxisUpperLimitY { get; set; }
        [UniqueSetting]
        public double AxisLowerLimitY { get; set; }
        [UniqueSetting]
        public double AxisLimitX { get; set; }

        // Hardware limits (absolute protection). AxisLimitX/AxisUpperLimitY/AxisLowerLimitY above are the hardware limit values.
        // Advanced: false disables hardware limit protection entirely.
        [UniqueSetting]
        public bool HardwareLimitsEnabled { get; set; } = true;
        // Axis 1 index position in raw mount degrees; AxisLimitX is a symmetric range around it. 0 is the home reference.
        [UniqueSetting]
        public double AxisIndexX { get; set; }

        // Motion limits. LimitsOn above enables the motion limits; HourAngleLimit is the flip half-range.
        // Action when a goto target is below HorizonLimit (None, Stop, TrackingOff or Park; Park uses ParkHzLimitName).
        [UniqueSetting]
        public string HorizonLimitAction { get; set; } = "None";

        // PPEC Settings
        [CommonSetting]
        public bool PpecOn { get; set; }
        [CommonSetting]
        public bool AlternatingPPEC { get; set; }

        // PEC Settings (per mount; PEC models are JSON files in the device PEC folder; playback is never persisted on)
        [CommonSetting]
        public string PecModel { get; set; } = string.Empty;
        [CommonSetting]
        public double PecGain { get; set; } = 1.0;
        [CommonSetting]
        public double PecPhaseShiftDegrees { get; set; }
        [CommonSetting]
        public double PecWormPeriodSeconds { get; set; }
        [CommonSetting]
        public int PecHarmonics { get; set; } = 5;
        [CommonSetting]
        public int PecCaptureCycles { get; set; } = 3;
        [CommonSetting]
        public bool PecPlayOnConnect { get; set; }
        [CommonSetting]
        public bool PecReversePhd { get; set; }
        [CommonSetting]
        public string PecLineage { get; set; } = string.Empty;

        // Encoders
        [CommonSetting]
        public bool EncodersOn { get; set; }

        // Hand Controller Settings
        [CommonSetting]
        public string HcSpeed { get; set; } = null!;
        [CommonSetting]
        public string HcMode { get; set; } = null!;
        [CommonSetting]
        public bool HcAntiRa { get; set; }
        [CommonSetting]
        public bool HcAntiDec { get; set; }
        [CommonSetting]
        public bool HcFlipEW { get; set; }
        [CommonSetting]
        public bool HcFlipNS { get; set; }
        [CommonSetting]
        public bool DisableKeysOnGoTo { get; set; }
        [CommonSetting]
        public bool HcOneClickStart { get; set; }

        // Camera/Eyepiece Settings
        [CommonSetting]
        public double EyepieceFS { get; set; }
        
        // Capabilities
        [CommonSetting]
        public bool CanAlignMode { get; set; }
        [CommonSetting]
        public bool CanAltAz { get; set; }
        [CommonSetting]
        public bool CanDoesRefraction { get; set; }
        [CommonSetting]
        public bool CanEquatorial { get; set; }
        [CommonSetting]
        public bool CanFindHome { get; set; }
        [CommonSetting]
        public bool CanLatLongElev { get; set; }
        [CommonSetting]
        public bool CanOptics { get; set; }
        [CommonSetting]
        public bool CanPark { get; set; }
        [CommonSetting]
        public bool CanPierSide { get; set; }
        [CommonSetting]
        public bool CanPulseGuide { get; set; }
        [CommonSetting]
        public bool CanSetEquRates { get; set; }
        [CommonSetting]
        public bool CanSetGuideRates { get; set; }
        [CommonSetting]
        public bool CanSetPark { get; set; }
        [UniqueSetting]
        public bool CanSetPierSide { get; set; }
        [CommonSetting]
        public bool CanSetTracking { get; set; }
        [CommonSetting]
        public bool CanSiderealTime { get; set; }
        [CommonSetting]
        public bool CanSlew { get; set; }
        [CommonSetting]
        public bool CanSlewAltAz { get; set; }
        [CommonSetting]
        public bool CanSlewAltAzAsync { get; set; }
        [CommonSetting]
        public bool CanSlewAsync { get; set; }
        [CommonSetting]
        public bool CanSync { get; set; }
        [CommonSetting]
        public bool CanSyncAltAz { get; set; }
        [CommonSetting]
        public bool CanUnpark { get; set; }
        [CommonSetting]
        public bool CanTrackingRates { get; set; }
        [CommonSetting]
        public bool CanSetDeclinationRate { get; set; }
        [CommonSetting]
        public bool CanSetRightAscensionRate { get; set; }
        
        // Advanced Settings
        [CommonSetting]
        public bool AllowAdvancedCommandSet { get; set; }
        [CommonSetting]
        public double MaximumSlewRate { get; set; }
        [CommonSetting]
        public double GotoPrecision { get; set; }
        [CommonSetting]
        public bool FullCurrent { get; set; }
        [CommonSetting]
        public int NumMoveAxis { get; set; }
        // Display Settings
        [CommonSetting]
        public int CheckInterval { get; set; }
        [CommonSetting]
        public bool TraceLogger { get; set; }
        [CommonSetting]
        public int PolarLedLevel { get; set; }

        // GPS Settings
        [CommonSetting]
        public string GpsPort { get; set; } = string.Empty;
        [CommonSetting]
        public int GpsBaudRate { get; set; }
        [CommonSetting]
        public string GpsParity { get; set; } = "None";
        [CommonSetting]
        public string GpsStopBits { get; set; } = "One";
        [CommonSetting]
        public int GpsDataBits { get; set; } = 8;
        [CommonSetting]
        public int GpsTimeout { get; set; } = 5;
        [CommonSetting]
        public string GpsHandshake { get; set; } = "None";
        [CommonSetting]
        public string CdcAddress { get; set; } = "127.0.0.1";
        [CommonSetting]
        public int CdcPort { get; set; } = 3292;


        // Instrument Info
        [CommonSetting]
        public string DeviceDescription { get; set; } = null!;

        // Alt-Az Tracking
        [CommonSetting]
        public int AltAzTrackingUpdateInterval { get; set; }

        // Polar Alignment
        [UniqueSetting]
        public string PolarMode { get; set; } = null!;

        // Voice Settings
        [CommonSetting]
        public string VoiceName { get; set; } = string.Empty;
        [CommonSetting]
        public int VoiceVolume { get; set; } = 100;
        [CommonSetting]
        public bool VoiceActive { get; set; } = false;

        public class ParkPosition
        {
            public string Name { get; set; } = string.Empty;
            public double X { get; set; }
            public double Y { get; set; }
        }

        public class HcPulseGuide
        {
            public int Speed { get; set; }
            public int Duration { get; set; }
            public int Interval { get; set; }
            public double Rate { get; set; }
        }

        public class AxisModelOffset
        {
            public double X { get; set; }
            public double Y { get; set; }
            public double Z { get; set; }
        }

    }
}
