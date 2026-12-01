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
