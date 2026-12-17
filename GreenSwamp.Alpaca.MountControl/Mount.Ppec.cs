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

using GreenSwamp.Alpaca.Mount.SkyWatcher;
using GreenSwamp.Alpaca.Settings.Models;

namespace GreenSwamp.Alpaca.MountControl
{
    public partial class Mount
    {
        #region PPEC State

        internal bool _pPecTraining;
        internal bool _pPecTrainInProgress;
        private volatile bool _pPecApplying;

        /// <summary>True while the mount is recording a periodic-error curve.</summary>
        public bool PecTrainInProgress => _pPecTrainInProgress;

        /// <summary>True when the mount's own PPEC is correcting, so software PEC must not.</summary>
        internal bool IsPPecActive => CanPPec && Settings.PPecOn;

        /// <summary>
        /// Turns the mount's PPEC on or off. Turning it on stops software PEC, as both would correct the same error.
        /// </summary>
        /// <exception cref="InvalidOperationException">PPEC cannot be turned on: the mount is not running or does not support it.</exception>
        public bool PPecOn
        {
            get => Settings.PPecOn;
            set
            {
                if (value && !(IsMountRunning && CanPPec && Settings.Mount == MountType.SkyWatcher))
                    throw new InvalidOperationException("PPEC needs a running mount that supports it");
                if (value) StopPecPlayback();
                Settings.PPecOn = value; // OnPropertyChangedSkySettings sends it to the mount
            }
        }

        /// <summary>Starts or stops PPEC training on the mount. Starting it stops software PEC.</summary>
        /// <exception cref="InvalidOperationException">Training cannot start: the mount is not running or does not support PPEC.</exception>
        public bool PecTraining
        {
            get => _pPecTraining;
            set
            {
                if (_pPecTraining == value) return;
                if (value && !(IsMountRunning && CanPPec && Settings.Mount == MountType.SkyWatcher))
                    throw new InvalidOperationException("PPEC training needs a running mount that supports it");
                if (value) StopPecPlayback();
                _pPecTraining = value;
                LogPec(value ? "PPEC training on" : "PPEC training off");
                SkyTasks(MountTaskName.PecTraining);
            }
        }

        /// <summary>Sends the PPEC setting to the mount when settings change it.</summary>
        internal void ApplyPPecSetting()
        {
            if (_pPecApplying || !IsMountRunning || Settings.Mount != MountType.SkyWatcher || !CanPPec) return;
            if (Settings.PPecOn) StopPecPlayback();
            _pPecApplying = true;
            try { SkyTasks(MountTaskName.Pec); }
            finally { _pPecApplying = false; }
        }

        /// <summary>
        /// Brings PEC and PPEC into line after saved settings were applied to the running mount. ApplySettings sets
        /// the fields without raising change notifications, so playback and the mount's PPEC would otherwise keep
        /// the old values.
        /// </summary>
        /// <param name="pPecWasOn">The PPEC setting before the settings were applied.</param>
        public void OnSettingsApplied(bool pPecWasOn)
        {
            if (Settings.PPecOn != pPecWasOn) ApplyPPecSetting();
            UpdatePecPlayback();
        }

        #endregion

        #region PPEC Methods

        /// <summary>pPEC Monitors the mount doing pPEC training</summary>
        internal void CheckPecTraining()
        {
            switch (Settings.Mount)
            {
                case MountType.Simulator:
                    break;
                case MountType.SkyWatcher:
                    if (!_pPecTraining)
                    {
                        _pPecTrainInProgress = false;
                        return;
                    }
                    var ppectrain = new SkyIsPPecInTrainingOn(SkyQueue.NewId, SkyQueue);
                    if (bool.TryParse(Convert.ToString(SkyQueue.GetCommandResult(ppectrain).Result), out bool bTrain))
                    {
                        _pPecTraining = bTrain;
                        SkyTasks(MountTaskName.PecTraining);
                        _pPecTrainInProgress = bTrain;
                        if (!bTrain && Settings.PPecOn) //restart pec
                        {
                            _pPecApplying = true;
                            try
                            {
                                Settings.PPecOn = false;
                                SkyTasks(MountTaskName.Pec);
                                Settings.PPecOn = true;
                                SkyTasks(MountTaskName.Pec);
                            }
                            finally { _pPecApplying = false; }
                        }
                    }
                    break;
                default:
                    throw new InvalidOperationException();
            }
        }

        #endregion
    }
}
