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
using GreenSwamp.Alpaca.MountControl.Pec;
using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>Software PEC: plays a Fourier error curve back as an RA tracking-rate offset.</summary>
    public partial class Mount
    {
        #region PEC State

        private readonly Lock _pecGate = new();
        private PecPlaybackController? _pecPlayback;
        private PecModelStore? _pecModels;
        private double _pecRateOffset;

        /// <summary>RA rate offset being added to tracking, arcseconds a second.</summary>
        internal double PecRateOffsetArcsecPerSec
        {
            get => Volatile.Read(ref _pecRateOffset);
        }

        /// <summary>The PEC models saved for this mount.</summary>
        public PecModelStore PecModels
        {
            get
            {
                lock (_pecGate) return _pecModels ??= new PecModelStore(Settings.PecFolder);
            }
        }

        /// <summary>Where playback stands.</summary>
        public PecPlaybackState PecPlaybackState
        {
            get
            {
                lock (_pecGate) return _pecPlayback?.State ?? default;
            }
        }

        public bool IsPecPlaying => PecPlaybackState.Running;

        #endregion

        #region PEC Methods

        /// <summary>
        /// Plays the named model (default: the one selected in settings) with the settings' gain and phase shift.
        /// </summary>
        /// <exception cref="InvalidOperationException">The mount is not running, or there is no such model.</exception>
        public void StartPecPlayback(string? modelName = null)
        {
            if (!IsMountRunning) throw new InvalidOperationException("The mount is not running");
            if (IsPPecActive) throw new InvalidOperationException("Turn PPEC off before playing software PEC");
            if (_pPecTraining) throw new InvalidOperationException("PPEC training is in progress");
            var name = string.IsNullOrWhiteSpace(modelName) ? Settings.PecModelName : modelName;
            var model = (string.IsNullOrWhiteSpace(name) ? null : PecModels.Get(name))
                ?? throw new InvalidOperationException($"No PEC model '{name}' to play");

            lock (_pecGate)
            {
                if (_pecPlayback is not null) _pecPlayback.Model = model;
                else _pecPlayback = new PecPlaybackController(new PecMountAdapter(this), model);
                _pecPlayback.Gain = Settings.PecGain;
                _pecPlayback.PhaseShiftDegrees = Settings.PecPhaseShiftDegrees;
                _pecPlayback.Start();
            }
            Settings.PecModelName = name!;
            LogPec($"PEC playback started: {name}");
        }

        /// <summary>Applies the settings' gain and phase shift to playback in progress.</summary>
        public void UpdatePecPlayback()
        {
            lock (_pecGate)
            {
                if (_pecPlayback is null) return;
                _pecPlayback.Gain = Settings.PecGain;
                _pecPlayback.PhaseShiftDegrees = Settings.PecPhaseShiftDegrees;
            }
        }

        /// <summary>Stops playback and takes the correction away.</summary>
        public void StopPecPlayback()
        {
            PecPlaybackController? playback;
            lock (_pecGate) (playback, _pecPlayback) = (_pecPlayback, null);
            if (playback is null) return;
            try
            {
                playback.StopAsync().GetAwaiter().GetResult();
            }
            finally
            {
                SetPecRateOffset(0);
            }
            LogPec("PEC playback stopped");
        }

        private void StartPecPlaybackOnConnect()
        {
            if (!Settings.PecPlayOnConnect || string.IsNullOrWhiteSpace(Settings.PecModelName)) return;
            try
            {
                StartPecPlayback();
            }
            catch (Exception ex)
            {
                LogPec($"PEC playback not started on connect: {ex.Message}", MonitorType.Warning);
            }
        }

        private void SetPecRateOffset(double arcsecPerSec)
        {
            Volatile.Write(ref _pecRateOffset, arcsecPerSec);
            // Re-send the RA rate so the offset takes effect. Not during a slew: the tracking rate is re-applied
            // when the slew ends, and a re-send could race the hand-controller rate assignment.
            if (Tracking && IsMountRunning && !IsSlewing) SetTracking(TelescopeAxis.Primary);
        }

        private const double MaxPecStepsAgeSeconds = 2.0;
        private const double SiderealArcsecPerSec = 15.0410671786691;

        private sealed record StepsSample(double RaSteps, DateTime SampleUtc);

        private volatile StepsSample? _stepsSample;

        /// <summary>
        /// RA motor steps now: the last sample (timed by the UTC-synchronised mount clock) carried forward at the
        /// tracking rate by its age, capped at 2 s. No carry-forward while slewing or not tracking.
        /// </summary>
        private double EstimateRaStepsNow()
        {
            var sample = _stepsSample;
            if (sample == null) return _steps[0];
            if (!Tracking || IsSlewing || _stepsPerRevolution[0] <= 0) return sample.RaSteps;

            var age = (HiResDateTime.UtcNow - sample.SampleUtc).TotalSeconds;
            if (!double.IsFinite(age) || age <= 0) return sample.RaSteps;
            age = Math.Min(age, MaxPecStepsAgeSeconds);

            var driftSign = Settings.Latitude >= 0 ? +1.0 : -1.0;
            var stepsPerSec = _stepsPerRevolution[0] / 1296000.0 * SiderealArcsecPerSec;
            return sample.RaSteps + driftSign * stepsPerSec * age;
        }

        private void LogPec(string message, MonitorType type = MonitorType.Information)
            => LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                DeviceNumber = DeviceNumber,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Mount,
                Type = type,
                Method = nameof(StartPecPlayback),
                Thread = Environment.CurrentManagedThreadId,
                Message = message
            });

        /// <summary>What the playback loop needs of this mount.</summary>
        private sealed class PecMountAdapter(Mount mount) : IPecMount
        {
            public long GetRaMotorSteps() => (long)Math.Round(mount.EstimateRaStepsNow());
            public void SetRaRateOffsetArcsecPerSec(double arcsecPerSec) => mount.SetPecRateOffset(arcsecPerSec);
            public bool IsTracking => mount.Tracking && !mount.AtPark;
            public bool IsSlewing => mount.IsSlewing;
        }

        #endregion
    }
}
