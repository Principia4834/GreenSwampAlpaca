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

using System.Collections.Concurrent;
using GreenSwamp.Alpaca.Settings.Services;

namespace GreenSwamp.Alpaca.Server.ViewModels
{
    /// <summary>
    /// Singleton registry returning the one shared view-model instance per device for each panel.
    /// </summary>
    public sealed class DevicePanelViewModels
    {
        private readonly IVersionedSettingsService _settingsService;
        private readonly ConcurrentDictionary<int, HandControllerViewModel> _handControllers = new();
        private readonly ConcurrentDictionary<int, GoToSettingsViewModel> _goToSettings = new();

        public DevicePanelViewModels(IVersionedSettingsService settingsService)
        {
            _settingsService = settingsService;
        }

        public HandControllerViewModel HandController(int deviceNumber) =>
            _handControllers.GetOrAdd(deviceNumber, n => new HandControllerViewModel(n, _settingsService));

        public GoToSettingsViewModel GoToSettings(int deviceNumber) =>
            _goToSettings.GetOrAdd(deviceNumber, n => new GoToSettingsViewModel(n));

        /// <summary>Stops any press-and-hold motion on every device (used at shutdown).</summary>
        public void ReleaseAllHeldMotion()
        {
            foreach (var vm in _handControllers.Values)
                vm.ReleaseAllHeld();
        }
    }
}
