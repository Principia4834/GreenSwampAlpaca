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
using GreenSwamp.Alpaca.Settings.Attributes;
using GreenSwamp.Alpaca.Settings.Models;
using Microsoft.Extensions.Configuration;
using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GreenSwamp.Alpaca.Settings.Services
{
    /// <summary>
    /// Versioned settings service — per-device file storage redesign (S1–S8).
    /// Each device's settings are stored in device-nn.settings.json.
    /// Alpaca discovery metadata is stored in devices.alpaca.user.json.
    /// Server-wide monitor settings are stored in monitor.settings.user.json.
    /// </summary>
    public class VersionedSettingsService : IVersionedSettingsService
    {
        private readonly string _appDataRoot;
        private readonly string _currentVersionPath;
        private readonly IConfiguration _configuration;

        private readonly SemaphoreSlim _alpacaFileLock = new(1, 1);
        private readonly SemaphoreSlim _monitorFileLock = new(1, 1);
        private readonly SemaphoreSlim _observatoryFileLock = new(1, 1);
        private readonly SemaphoreSlim _serverConfigFileLock = new(1, 1);
        private readonly ConcurrentDictionary<int, SemaphoreSlim> _deviceFileLocks = new();

        private static readonly JsonSerializerOptions _jsonOptions = new() { WriteIndented = true };

        // Used when reading device files — case-insensitive so any future key-casing variation never silently produces nulls.
        private static readonly JsonSerializerOptions _jsonReadOptions = new() { PropertyNameCaseInsensitive = true };

        public string CurrentVersion { get; private set; }
        public string MonitorSettingsPath => Path.Combine(_currentVersionPath, "monitor.settings.user.json");
        public string AlpacaDevicesSettingsPath => Path.Combine(_currentVersionPath, "devices.alpaca.user.json");
        public string ServerConfigPath => Path.Combine(_currentVersionPath, "appsettings.server.user.json");
        public string ObservatorySettingsPath => Path.Combine(_currentVersionPath, "observatory.settings.json");

        public event EventHandler<SkySettings>? DeviceSettingsChanged;
        public event EventHandler<MonitorSettings>? MonitorSettingsChanged;
        public event EventHandler<ServerConfig>? ServerConfigChanged;
        public event EventHandler<ChartSettings>? ChartSettingsChanged;

        private readonly SemaphoreSlim _chartFileLock = new(1, 1);
        public string ChartSettingsPath => Path.Combine(_currentVersionPath, "chart.settings.user.json");

        private readonly SemaphoreSlim _modelSetsFileLock = new(1, 1);
        public string ModelSetsSettingsPath => Path.Combine(_currentVersionPath, "modelsets.settings.json");

        public event EventHandler<ModelSetCollection>? ModelSetsChanged;

        private readonly SemaphoreSlim _carouselFileLock = new(1, 1);
        public string CarouselSettingsPath => Path.Combine(_currentVersionPath, "carousel.settings.json");

        public event EventHandler<CarouselSettings>? CarouselSettingsChanged;

        public VersionedSettingsService(IConfiguration configuration, string? webRootPath = null)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));

            CurrentVersion = SettingsPathResolver.GetAssemblyVersion();

            _appDataRoot = SettingsPathResolver.GetSettingsRoot();
            _currentVersionPath = SettingsPathResolver.GetVersionedPath(CurrentVersion);

            Directory.CreateDirectory(_currentVersionPath);

            // On upgrade: copy JSON files from the nearest lower version before first-run init.
            // This is a no-op when the current version folder already has device files.
            TryMigrateFromPreviousVersion();

            // Ensure device files exist before anything else (e.g. discovery, DeviceManager).
            // After migration this creates only the files that were not copied.
            RunFirstRunDeviceInit();

            EnsureCarouselSettingsFile(webRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot"));
        }

        // -- Path helpers ------------------------------------------------------

        public string GetDeviceSettingsPath(int deviceNumber)
        {
            if (deviceNumber < 0 || deviceNumber > 99)
                throw new ArgumentOutOfRangeException(nameof(deviceNumber), "Device number must be 0–99.");
            return Path.Combine(_currentVersionPath, $"device-{deviceNumber:D2}.settings.json");
        }

        public string GetDevicePecFolder(int deviceNumber)
        {
            if (deviceNumber < 0 || deviceNumber > 99)
                throw new ArgumentOutOfRangeException(nameof(deviceNumber), "Device number must be 0–99.");
            return Path.Combine(_currentVersionPath, $"device-{deviceNumber:D2}.pec");
        }

        private SemaphoreSlim GetDeviceLock(int deviceNumber)
            => _deviceFileLocks.GetOrAdd(deviceNumber, _ => new SemaphoreSlim(1, 1));

        // -- Per-device settings -----------------------------------------------

        public SkySettings? GetDeviceSettings(int deviceNumber)
        {
            var path = GetDeviceSettingsPath(deviceNumber);
            if (!File.Exists(path)) return null;

            try
            {
                var json = File.ReadAllText(path);
                var settings = JsonSerializer.Deserialize<SkySettings>(json, _jsonReadOptions);
                if (settings == null) return null;

                if (settings.DeviceNumber != deviceNumber)
                {
                    LogSafe("WARNING", $"DeviceNumber mismatch in device-{deviceNumber:D2}.settings.json: " +
                        $"expected {deviceNumber}, found {settings.DeviceNumber}. Correcting.");
                    settings.DeviceNumber = deviceNumber;
                }

                return settings;
            }
            catch (Exception ex)
            {
                LogSafe("ERROR", $"Error reading device-{deviceNumber:D2}.settings.json: {ex.Message}");
                return null;
            }
        }

        public List<SkySettings> GetAllDeviceSettings()
        {
            // First-run initialisation is now handled eagerly in the constructor;
            // no lazy fallback needed here.
            var files = Directory.GetFiles(_currentVersionPath, "device-??.settings.json");

            var result = new List<SkySettings>();
            foreach (var file in files)
            {
                // Parse device number from "device-00.settings.json" → nn=0
                var stem = Path.GetFileNameWithoutExtension(file);         // "device-00.settings"
                var stem2 = Path.GetFileNameWithoutExtension(stem);        // "device-00"
                var nnStr = stem2.Length >= 9 ? stem2.Substring(7) : null; // "00"
                if (nnStr == null || !int.TryParse(nnStr, NumberStyles.None, CultureInfo.InvariantCulture, out var nn)) continue;

                var settings = GetDeviceSettings(nn);
                if (settings != null)
                    result.Add(settings);
            }

            return [.. result.OrderBy(d => d.DeviceNumber)];
        }

        public async Task SaveDeviceSettingsAsync(int deviceNumber, SkySettings settings)
        {
            if (deviceNumber < 0 || deviceNumber > 99)
                throw new ArgumentOutOfRangeException(nameof(deviceNumber), "Device number must be 0–99.");

            settings.DeviceNumber = deviceNumber;

            var deviceLock = GetDeviceLock(deviceNumber);
            if (!await deviceLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException($"Timeout acquiring lock for device {deviceNumber}.");

            try
            {
                var path = GetDeviceSettingsPath(deviceNumber);
                var json = JsonSerializer.Serialize(settings, _jsonOptions);
                var sortedNode = new JsonObject(
                    JsonNode.Parse(json)!.AsObject()
                        .OrderBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(kvp => KeyValuePair.Create(kvp.Key, kvp.Value?.DeepClone())));
                json = sortedNode.ToJsonString(_jsonOptions);

                // Atomic write: temp file → rename (prevents partial-write corruption)
                var tempPath = path + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, path, overwrite: true);

                LogSafe("INFO", $"Saved device-{deviceNumber:D2}.settings.json");
            }
            finally
            {
                deviceLock.Release();
            }

            DeviceSettingsChanged?.Invoke(this, settings);

            await SyncAlpacaDeviceNameAsync(deviceNumber, settings.DeviceName);
        }

        public async Task DeleteDeviceSettingsAsync(int deviceNumber)
        {
            var path = GetDeviceSettingsPath(deviceNumber);
            var deviceLock = GetDeviceLock(deviceNumber);

            if (!await deviceLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException($"Timeout acquiring lock for device {deviceNumber}.");

            try
            {
                if (File.Exists(path))
                {
                    // Hard-delete for initial implementation.
                    // Future: could rename to .bak for soft-delete support.
                    File.Delete(path);
                    LogSafe("INFO", $"Deleted device-{deviceNumber:D2}.settings.json");
                }

                // PEC files belong to the mount and go with it
                var pecFolder = GetDevicePecFolder(deviceNumber);
                if (Directory.Exists(pecFolder))
                {
                    Directory.Delete(pecFolder, true);
                    LogSafe("INFO", $"Deleted device-{deviceNumber:D2}.pec");
                }
            }
            finally
            {
                deviceLock.Release();
            }
        }

        /// <summary>
        /// Propagates a DeviceName change from device-nn.settings.json to the matching entry in
        /// devices.alpaca.user.json. No-op if the entry does not exist or the name is unchanged.
        /// </summary>
        private async Task SyncAlpacaDeviceNameAsync(int deviceNumber, string newName)
        {
            if (!await _alpacaFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException($"Timeout acquiring Alpaca file lock while syncing name for device {deviceNumber}.");

            try
            {
                var devices = ReadAlpacaDevicesUnlocked();
                var entry = devices.FirstOrDefault(d => d.DeviceNumber == deviceNumber);

                if (entry == null || entry.DeviceName == newName)
                    return;

                entry.DeviceName = newName;
                await WriteAlpacaDevicesUnlockedAsync(devices);
                LogSafe("INFO", $"Synced DeviceName for device-{deviceNumber:D2} to devices.alpaca.user.json: '{newName}'");
            }
            finally
            {
                _alpacaFileLock.Release();
            }
        }

        public bool DeviceSettingsExist(int deviceNumber)
            => File.Exists(GetDeviceSettingsPath(deviceNumber));

        // -- First-run initialisation ------------------------------------------

        /// <summary>
        /// Attempts to migrate device settings from the nearest previous version folder.
        /// Check for existing device files in the current version folder first; if any exist, migration is skipped.
        /// Check settings for newly introduced keys and patch them into migrated device files with default values.
        /// </summary>
        /// <returns><c>true</c> if any settings were migrated; otherwise, <c>false</c>.</returns>
        private bool TryMigrateFromPreviousVersion()
        {
            // Guard: current version already has device files — nothing to migrate.
            if (Directory.GetFiles(_currentVersionPath, "device-??.settings.json").Length > 0)
                return false;

            foreach (var previousPath in SettingsPathResolver.GetPreviousVersionPaths(CurrentVersion))
            {
                var jsonFiles = Directory.GetFiles(previousPath, "*.json", SearchOption.TopDirectoryOnly);
                if (jsonFiles.Length == 0)
                    continue;

                var sourceVersion = Path.GetFileName(previousPath);
                LogSafe("INFO", $"Migrating settings from version {sourceVersion} to {CurrentVersion}.");

                foreach (var src in jsonFiles)
                {
                    var dest = Path.Combine(_currentVersionPath, Path.GetFileName(src));
                    if (File.Exists(dest))
                        continue;

                    try
                    {
                        File.Copy(src, dest);
                        LogSafe("INFO", $"  Copied {Path.GetFileName(src)} from {sourceVersion}.");
                    }
                    catch (Exception ex)
                    {
                        LogSafe("WARNING", $"  Failed to copy {Path.GetFileName(src)}: {ex.Message}");
                    }
                }

                // Per-mount PEC models travel with the device settings
                foreach (var srcDir in Directory.GetDirectories(previousPath, "device-??.pec", SearchOption.TopDirectoryOnly))
                {
                    var destDir = Path.Combine(_currentVersionPath, Path.GetFileName(srcDir));
                    try
                    {
                        Directory.CreateDirectory(destDir);
                        foreach (var file in Directory.GetFiles(srcDir))
                        {
                            var dest = Path.Combine(destDir, Path.GetFileName(file));
                            if (!File.Exists(dest)) File.Copy(file, dest);
                        }
                        LogSafe("INFO", $"  Copied PEC folder {Path.GetFileName(srcDir)} from {sourceVersion}.");
                    }
                    catch (Exception ex)
                    {
                        LogSafe("WARNING", $"  Failed to copy PEC folder {Path.GetFileName(srcDir)}: {ex.Message}");
                    }
                }

                // NEW: add newly introduced settings keys to migrated device files
                PatchMigratedDeviceFilesWithNewSkySettingsKeys(previousPath);

                return true;
            }

            LogSafe("INFO", "No previous version settings found — first-run initialisation will apply.");
            return false;
        }

        /// <summary>
        /// After migrating device files from a previous version, check for any newly introduced keys in the SkySettings class
        /// and patch them into the migrated device files with default values.
        /// </summary>
        /// <param name="previousVersionPath">The path to the previous version's settings folder.</param>
        private void PatchMigratedDeviceFilesWithNewSkySettingsKeys(string previousVersionPath)
        {
            var legacyCommonValues = LoadLegacyCommonSkySettings(previousVersionPath);

            foreach (var devicePath in Directory.GetFiles(_currentVersionPath, "device-??.settings.json", SearchOption.TopDirectoryOnly))
            {
                JsonObject? deviceJson;
                try
                {
                    deviceJson = JsonNode.Parse(File.ReadAllText(devicePath)) as JsonObject;
                    if (deviceJson is null) continue;
                }
                catch (Exception ex)
                {
                    LogSafe("WARNING", $"Skipping key patch for {Path.GetFileName(devicePath)}: {ex.Message}");
                    continue;
                }

                var mode = deviceJson["AlignmentMode"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(mode))
                    mode = "GermanPolar";

                var templateDefaults = BuildSkySettingsTemplateJson(mode);
                var changed = false;

                foreach (var prop in typeof(SkySettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!prop.CanWrite) continue;
                    if (deviceJson.ContainsKey(prop.Name)) continue; // existing key wins

                    JsonNode? valueToAdd = null;

                    // Prefer old "common" value when present
                    if (prop.GetCustomAttribute<CommonSettingAttribute>() != null &&
                        legacyCommonValues.TryGetValue(prop.Name, out var commonNode))
                    {
                        valueToAdd = commonNode?.DeepClone();
                    }

                    // Otherwise use device-mode template default
                    valueToAdd ??= templateDefaults[prop.Name]?.DeepClone();

                    if (valueToAdd is null) continue;

                    deviceJson[prop.Name] = valueToAdd;
                    changed = true;
                }

                if (!changed) continue;

                var sorted = new JsonObject(
                    deviceJson
                        .OrderBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
                        .Select(kvp => KeyValuePair.Create(kvp.Key, kvp.Value?.DeepClone())));

                File.WriteAllText(devicePath, sorted.ToJsonString(_jsonOptions), Encoding.UTF8);
                LogSafe("INFO", $"Patched missing SkySettings keys in {Path.GetFileName(devicePath)}.");
            }
        }

        /// <summary>
        /// Builds a JsonObject containing the default SkySettings for a given alignment mode, based on the 
        /// DeviceTemplates section in appsettings.json.
        /// </summary>
        /// <param name="alignmentMode">The alignment mode for which to build the template.</param>
        /// <returns>A JsonObject containing the default SkySettings for the specified alignment mode.</returns>
        private JsonObject BuildSkySettingsTemplateJson(string alignmentMode)
        {
            var defaults = new SkySettings();
            _configuration.GetSection($"DeviceTemplates:{alignmentMode}").Bind(defaults);

            // fallback if unknown mode/template
            if (string.IsNullOrWhiteSpace(defaults.AlignmentMode))
            {
                defaults = new SkySettings();
                _configuration.GetSection("DeviceTemplates:GermanPolar").Bind(defaults);
            }

            return JsonNode.Parse(JsonSerializer.Serialize(defaults, _jsonOptions))?.AsObject() ?? [];
        }

        private Dictionary<string, JsonNode?> LoadLegacyCommonSkySettings(string previousVersionPath)
        {
            var result = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
            var legacyPath = Path.Combine(previousVersionPath, "appsettings.user.json");
            if (!File.Exists(legacyPath)) return result;

            try
            {
                var root = JsonNode.Parse(File.ReadAllText(legacyPath)) as JsonObject;
                if (root is null) return result;

                // preferred old section name
                if (root["SkySettings"] is JsonObject skySettingsSection)
                {
                    foreach (var kvp in skySettingsSection)
                        result[kvp.Key] = kvp.Value?.DeepClone();
                }

                // fallback: first Devices entry (if old schema used Devices array)
                if (root["Devices"] is JsonArray devices && devices.FirstOrDefault() is JsonObject firstDevice)
                {
                    foreach (var prop in typeof(SkySettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (prop.GetCustomAttribute<CommonSettingAttribute>() == null) continue;
                        if (result.ContainsKey(prop.Name)) continue;
                        if (firstDevice[prop.Name] is null) continue;

                        result[prop.Name] = firstDevice[prop.Name]!.DeepClone();
                    }
                }
            }
            catch (Exception ex)
            {
                LogSafe("WARNING", $"Failed loading legacy common settings from {legacyPath}: {ex.Message}");
            }

            return result;
        }

        private void RunFirstRunDeviceInit()
        {
            LogSafe("INFO", "Checking for missing device files — creating any absent entries from DeviceTemplates.");

            var devicesSection = _configuration.GetSection("Devices");
            if (!devicesSection.Exists())
            {
                LogSafe("WARNING", "Devices section not found in appsettings.json — cannot initialise device files.");
                return;
            }

            var stubs = devicesSection.Get<List<SkySettings>>();
            if (stubs == null || stubs.Count == 0)
            {
                LogSafe("WARNING", "Devices array in appsettings.json is empty — cannot initialise device files.");
                return;
            }

            var observatorySettings = GetObservatorySettings();
            var observatory = observatorySettings.Observatories.FirstOrDefault() ?? new ObservatoryInfo();
            foreach (var stub in stubs)
            {
                if (string.IsNullOrEmpty(stub.AlignmentMode) || !Enum.TryParse<AlignmentMode>(stub.AlignmentMode, out _))
                {
                    LogSafe("WARNING", $"Device {stub.DeviceNumber} has unknown AlignmentMode '{stub.AlignmentMode}' — skipping.");
                    continue;
                }

                // Skip devices whose settings file already exists (e.g. migrated from a previous version).
                if (DeviceSettingsExist(stub.DeviceNumber))
                {
                    LogSafe("INFO", $"Device {stub.DeviceNumber:D2} settings already present — skipping template init.");
                    continue;
                }

                try
                {
                    var device = new SkySettings();
                    _configuration.GetSection($"DeviceTemplates:{stub.AlignmentMode}").Bind(device);

                    // Guard: if IConfiguration.Bind silently failed to populate critical fields,
                    // fall back to values from the stub or known defaults so the file is never written with nulls.
                    if (string.IsNullOrEmpty(device.AlignmentMode))
                    {
                        LogSafe("WARNING", $"Device {stub.DeviceNumber}: AlignmentMode was null after template bind — using stub value '{stub.AlignmentMode}'.");
                        device.AlignmentMode = stub.AlignmentMode;
                    }
                    if (string.IsNullOrEmpty(device.Mount))
                    {
                        LogSafe("WARNING", $"Device {stub.DeviceNumber}: Mount was null after template bind — defaulting to 'Simulator'.");
                        device.Mount = string.IsNullOrEmpty(stub.Mount) ? "Simulator" : stub.Mount;
                    }

                    device.Latitude = observatory.Latitude;
                    device.Longitude = observatory.Longitude;
                    device.Elevation = observatory.Elevation;
                    device.UTCOffset = observatory.UTCOffset;

                    device.DeviceNumber = stub.DeviceNumber;
                    device.DeviceName = stub.DeviceName;
                    device.Enabled = stub.Enabled;

                    var path = GetDeviceSettingsPath(device.DeviceNumber);
                    var json = JsonSerializer.Serialize(device, _jsonOptions);
                    var sortedNode = new JsonObject(
                        JsonNode.Parse(json)!.AsObject()
                            .OrderBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
                            .Select(kvp => KeyValuePair.Create(kvp.Key, kvp.Value?.DeepClone())));
                    json = sortedNode.ToJsonString(_jsonOptions);
                    File.WriteAllText(path, json, Encoding.UTF8);
                    LogSafe("INFO", $"Created device-{device.DeviceNumber:D2}.settings.json from DeviceTemplates:{stub.AlignmentMode}.");
                }
                catch (Exception ex)
                {
                    LogSafe("ERROR", $"Failed to create device-{stub.DeviceNumber:D2}.settings.json: {ex.Message}");
                }
            }

            if (!File.Exists(AlpacaDevicesSettingsPath))
                InitialiseAlpacaSettingsFile();
        }

        private void InitialiseAlpacaSettingsFile()
        {
            var alpacaSection = _configuration.GetSection("AlpacaDevices");
            List<AlpacaDevice> alpacaDevices;

            if (alpacaSection.Exists())
                alpacaDevices = alpacaSection.Get<List<AlpacaDevice>>() ?? [];
            else
                alpacaDevices = [];

            // Replace any placeholder / well-known fixed GUID with a freshly generated one.
            // This ensures that every first-run installation receives a unique ASCOM discovery identity
            // regardless of what is written in appsettings.json.
            const string placeholderGuid = "*";
            foreach (var device in alpacaDevices)
            {
                if (string.IsNullOrWhiteSpace(device.UniqueId) ||
                    string.Equals(device.UniqueId, placeholderGuid, StringComparison.OrdinalIgnoreCase))
                {
                    device.UniqueId = Guid.NewGuid().ToString();
                    LogSafe("INFO", $"Generated new UniqueId for device {device.DeviceNumber}: {device.UniqueId}");
                }
            }

            try
            {
                var doc = new { AlpacaDevices = alpacaDevices };
                var json = JsonSerializer.Serialize(doc, _jsonOptions);
                File.WriteAllText(AlpacaDevicesSettingsPath, json, Encoding.UTF8);
                LogSafe("INFO", "Created devices.alpaca.user.json from factory defaults.");
            }
            catch (Exception ex)
            {
                LogSafe("ERROR", $"Failed to create devices.alpaca.user.json: {ex.Message}");
            }
        }

        // -- Alpaca discovery --------------------------------------------------

        public List<AlpacaDevice> GetAlpacaDevices()
        {
            if (!File.Exists(AlpacaDevicesSettingsPath))
                InitialiseAlpacaSettingsFile();

            try
            {
                var json = File.ReadAllText(AlpacaDevicesSettingsPath);
                var doc = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
                if (doc != null && doc.TryGetValue("AlpacaDevices", out var element))
                    return element.Deserialize<List<AlpacaDevice>>() ?? [];
            }
            catch (Exception ex)
            {
                LogSafe("ERROR", $"Error reading AlpacaDevices from devices.alpaca.user.json: {ex.Message}");
            }

            return [];
        }

        public async Task SaveAlpacaDevicesAsync(List<AlpacaDevice> devices)
        {
            if (!await _alpacaFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring Alpaca file lock.");

            try
            {
                await WriteAlpacaDevicesUnlockedAsync(devices);
            }
            finally
            {
                _alpacaFileLock.Release();
            }
        }

        public async Task AddAlpacaDeviceAsync(AlpacaDevice device)
        {
            if (!await _alpacaFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring Alpaca file lock.");

            try
            {
                var devices = ReadAlpacaDevicesForAddUnlocked();

                if (devices.Count >= 100)
                    throw new InvalidOperationException("Maximum of 100 devices reached.");

                if (devices.Any(d => d.DeviceNumber == device.DeviceNumber))
                    throw new InvalidOperationException($"Device {device.DeviceNumber} already exists in AlpacaDevices.");

                devices.Add(device);
                await WriteAlpacaDevicesUnlockedAsync(devices);
            }
            finally
            {
                _alpacaFileLock.Release();
            }
        }

        public async Task RemoveAlpacaDeviceAsync(int deviceNumber)
        {
            if (!await _alpacaFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring Alpaca file lock.");

            try
            {
                var devices = ReadAlpacaDevicesUnlocked();
                devices.RemoveAll(d => d.DeviceNumber == deviceNumber);
                await WriteAlpacaDevicesUnlockedAsync(devices);
            }
            finally
            {
                _alpacaFileLock.Release();
            }
        }

        private List<AlpacaDevice> ReadAlpacaDevicesForAddUnlocked()
        {
            if (!File.Exists(AlpacaDevicesSettingsPath)) return [];

            var json = File.ReadAllText(AlpacaDevicesSettingsPath);
            var doc = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
            if (doc == null || !doc.TryGetValue("AlpacaDevices", out var element))
                throw new InvalidDataException("AlpacaDevices is missing from devices.alpaca.user.json.");
            return element.Deserialize<List<AlpacaDevice>>()
                ?? throw new InvalidDataException("AlpacaDevices must be an array in devices.alpaca.user.json.");
        }

        private List<AlpacaDevice> ReadAlpacaDevicesUnlocked()
        {
            if (!File.Exists(AlpacaDevicesSettingsPath)) return [];

            try
            {
                var json = File.ReadAllText(AlpacaDevicesSettingsPath);
                var doc = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
                if (doc != null && doc.TryGetValue("AlpacaDevices", out var element))
                    return element.Deserialize<List<AlpacaDevice>>() ?? [];
            }
            catch { }

            return [];
        }

        private async Task WriteAlpacaDevicesUnlockedAsync(List<AlpacaDevice> devices)
        {
            var doc = new { AlpacaDevices = devices };
            var json = JsonSerializer.Serialize(doc, _jsonOptions);
            var tempPath = AlpacaDevicesSettingsPath + ".tmp";
            await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
            File.Move(tempPath, AlpacaDevicesSettingsPath, overwrite: true);
        }

        // -- Validation --------------------------------------------------------

        public ValidationResult ValidateDeviceSettings(int deviceNumber)
        {
            var result = new ValidationResult { IsValid = true };
            var path = GetDeviceSettingsPath(deviceNumber);

            if (!File.Exists(path))
            {
                result.Warnings.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_FILE_NOT_FOUND",
                    Severity = "info",
                    DeviceNumber = deviceNumber,
                    Message = $"device-{deviceNumber:D2}.settings.json not found.",
                    Resolution = "File will be created on first save or first-run initialisation."
                });
                return result;
            }

            SkySettings? settings = null;
            try
            {
                var json = File.ReadAllText(path);
                settings = JsonSerializer.Deserialize<SkySettings>(json);
            }
            catch (Exception ex)
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_FILE_PARSE_ERROR",
                    Severity = "error",
                    DeviceNumber = deviceNumber,
                    Message = $"Invalid JSON in device-{deviceNumber:D2}.settings.json: {ex.Message}",
                    Resolution = "Delete the file and restart to regenerate from factory defaults."
                });
                return result;
            }

            if (settings == null)
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_FILE_PARSE_ERROR",
                    Severity = "error",
                    DeviceNumber = deviceNumber,
                    Message = $"device-{deviceNumber:D2}.settings.json deserialised to null.",
                    Resolution = "Delete the file and restart to regenerate from factory defaults."
                });
                return result;
            }

            if (settings.DeviceNumber != deviceNumber)
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_NUMBER_MISMATCH",
                    Severity = "error",
                    DeviceNumber = deviceNumber,
                    Message = $"DeviceNumber in file ({settings.DeviceNumber}) does not match filename ({deviceNumber}).",
                    Resolution = "Edit the file to set DeviceNumber to match the filename, or delete and regenerate."
                });
            }

            if (string.IsNullOrWhiteSpace(settings.DeviceName))
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_MISSING_REQUIRED",
                    Severity = "error",
                    DeviceNumber = deviceNumber,
                    Message = "DeviceName is required but is null or empty.",
                    Resolution = "Edit device-{deviceNumber:D2}.settings.json to set a non-empty DeviceName."
                });
            }

            if (string.IsNullOrEmpty(settings.AlignmentMode) || !Enum.TryParse<AlignmentMode>(settings.AlignmentMode, out _))
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_MISSING_REQUIRED",
                    Severity = "error",
                    DeviceNumber = deviceNumber,
                    Message = $"AlignmentMode '{settings.AlignmentMode}' is not valid. Expected: AltAz, GermanPolar, or Polar.",
                    Resolution = "Edit the file to set a valid AlignmentMode."
                });
            }

            if (string.IsNullOrEmpty(settings.Mount))
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "DEVICE_MISSING_REQUIRED",
                    Severity = "error",
                    DeviceNumber = deviceNumber,
                    Message = "Mount type is required but was null or empty.",
                    Resolution = "Edit the file to set a valid Mount type."
                });
            }

            // Reported as warnings so existing device files still load; the settings editor blocks saving errors.
            foreach (var issue in LimitSettingsValidator.Validate(settings))
            {
                result.Warnings.Add(new ValidationError
                {
                    ErrorCode = $"LIMIT_{issue.Code.ToUpperInvariant()}",
                    Severity = "warning",
                    DeviceNumber = deviceNumber,
                    Message = issue.Message,
                    Resolution = $"Review {issue.Property} in the Limits settings."
                });
            }

            return result;
        }

        public ValidationResult ValidateAlpacaDevices()
        {
            var result = new ValidationResult { IsValid = true };

            if (!File.Exists(AlpacaDevicesSettingsPath))
            {
                result.Warnings.Add(new ValidationError
                {
                    ErrorCode = "ALPACA_FILE_NOT_FOUND",
                    Severity = "info",
                    Message = "devices.alpaca.user.json not found.",
                    Resolution = "File will be created on first run."
                });
                return result;
            }

            List<AlpacaDevice> devices;
            try
            {
                var json = File.ReadAllText(AlpacaDevicesSettingsPath);
                var doc = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json);
                if (doc == null || !doc.TryGetValue("AlpacaDevices", out var element))
                {
                    result.IsValid = false;
                    result.Errors.Add(new ValidationError
                    {
                        ErrorCode = "ALPACA_FILE_PARSE_ERROR",
                        Severity = "error",
                        Message = "AlpacaDevices key missing from devices.alpaca.user.json.",
                        Resolution = "Delete the file and restart to regenerate."
                    });
                    return result;
                }
                devices = element.Deserialize<List<AlpacaDevice>>() ?? [];
            }
            catch (Exception ex)
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "ALPACA_FILE_PARSE_ERROR",
                    Severity = "error",
                    Message = $"Invalid JSON in devices.alpaca.user.json: {ex.Message}",
                    Resolution = "Delete the file and restart to regenerate."
                });
                return result;
            }

            if (devices.Count > 100)
            {
                result.IsValid = false;
                result.Errors.Add(new ValidationError
                {
                    ErrorCode = "ALPACA_MAX_DEVICES_EXCEEDED",
                    Severity = "error",
                    Message = $"AlpacaDevices array has {devices.Count} entries; maximum is 100.",
                    Resolution = "Remove excess entries from devices.alpaca.user.json."
                });
            }

            var seen = new HashSet<int>();
            foreach (var d in devices)
            {
                if (d.DeviceNumber < 0 || d.DeviceNumber > 99)
                {
                    result.IsValid = false;
                    result.Errors.Add(new ValidationError
                    {
                        ErrorCode = "ALPACA_DEVICE_NUMBER_OUT_OF_RANGE",
                        Severity = "error",
                        DeviceNumber = d.DeviceNumber,
                        Message = $"DeviceNumber {d.DeviceNumber} is out of range 0–99.",
                        Resolution = "Correct the DeviceNumber in devices.alpaca.user.json."
                    });
                }

                if (!seen.Add(d.DeviceNumber))
                {
                    result.IsValid = false;
                    result.Errors.Add(new ValidationError
                    {
                        ErrorCode = "ALPACA_DUPLICATE_DEVICE_NUMBER",
                        Severity = "error",
                        DeviceNumber = d.DeviceNumber,
                        Message = $"Duplicate DeviceNumber {d.DeviceNumber} in AlpacaDevices.",
                        Resolution = "Remove duplicate entries from devices.alpaca.user.json."
                    });
                }

                // Warn if no corresponding device file (no auto-repair in v1)
                if (!DeviceSettingsExist(d.DeviceNumber))
                {
                    result.Warnings.Add(new ValidationError
                    {
                        ErrorCode = "ALPACA_ORPHANED_ENTRY",
                        Severity = "warning",
                        DeviceNumber = d.DeviceNumber,
                        Message = $"AlpacaDevices entry for device {d.DeviceNumber} has no corresponding device-{d.DeviceNumber:D2}.settings.json.",
                        Resolution = "Create the device settings file or remove the AlpacaDevices entry."
                        // TODO: Future auto-repair: add device file from template and create matching device file.
                    });
                }
            }

            return result;
        }

        // -- Server configuration ----------------------------------------------

        public ServerConfig GetServerConfig()
        {
            if (!File.Exists(ServerConfigPath))
            {
                // First run: seed from appsettings.json "ServerConfig" section then persist
                var defaults = new ServerConfig();
                _configuration.GetSection("ServerConfig").Bind(defaults);
                LogSafe("INFO", "appsettings.server.user.json not found — seeding from factory defaults.");
                try
                {
                    var seedJson = JsonSerializer.Serialize(defaults, _jsonOptions);
                    var tempPath = ServerConfigPath + ".tmp";
                    File.WriteAllText(tempPath, seedJson, Encoding.UTF8);
                    File.Move(tempPath, ServerConfigPath, overwrite: true);
                    LogSafe("INFO", "Created appsettings.server.user.json from factory defaults.");
                }
                catch (Exception ex)
                {
                    LogSafe("WARNING", $"Failed to write appsettings.server.user.json on first run: {ex.Message}");
                }
                return defaults;
            }

            try
            {
                var json = File.ReadAllText(ServerConfigPath);
                var config = JsonSerializer.Deserialize<ServerConfig>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                return config ?? new ServerConfig();
            }
            catch (Exception ex)
            {
                LogSafe("ERROR", $"Error reading appsettings.server.user.json: {ex.Message} — returning defaults.");
                return new ServerConfig();
            }
        }

        public async Task SaveServerConfigAsync(ServerConfig config)
        {
            ArgumentNullException.ThrowIfNull(config);

            if (!await _serverConfigFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring server config file lock.");

            try
            {
                var json = JsonSerializer.Serialize(config, _jsonOptions);
                var tempPath = ServerConfigPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, ServerConfigPath, overwrite: true);
                LogSafe("INFO", "Server configuration saved to appsettings.server.user.json.");
            }
            finally
            {
                _serverConfigFileLock.Release();
            }

            ServerConfigChanged?.Invoke(this, config);
        }

        // -- Monitor settings --------------------------------------------------

        public MonitorSettings GetMonitorSettings()
        {
            var settings = new MonitorSettings();
            _configuration.GetSection("MonitorSettings").Bind(settings);
            return settings;
        }

        public async Task SaveMonitorSettingsAsync(MonitorSettings settings)
        {
            if (!await _monitorFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring monitor settings lock.");

            try
            {
                var userSettings = await ReadSettingsFileAsync(MonitorSettingsPath);
                userSettings["MonitorSettings"] = JsonSerializer.SerializeToElement(settings);

                var json = JsonSerializer.Serialize(userSettings, _jsonOptions);
                var tempPath = MonitorSettingsPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, MonitorSettingsPath, overwrite: true);

                LogSafe("INFO", $"Monitor settings saved for version {CurrentVersion}");
            }
            finally
            {
                _monitorFileLock.Release();
            }

            MonitorSettingsChanged?.Invoke(this, settings);
        }

        // -- Chart settings ------------------------------------------------------------

        public ChartSettings GetChartSettings()
        {
            if (!File.Exists(ChartSettingsPath))
                return new ChartSettings();

            try
            {
                var json = File.ReadAllText(ChartSettingsPath);
                return JsonSerializer.Deserialize<ChartSettings>(json, _jsonReadOptions)
                    ?? new ChartSettings();
            }
            catch
            {
                return new ChartSettings();
            }
        }

        public async Task SaveChartSettingsAsync(ChartSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);

            if (!await _chartFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring chart settings lock.");

            try
            {
                var json = JsonSerializer.Serialize(settings, _jsonOptions);
                var tempPath = ChartSettingsPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, ChartSettingsPath, overwrite: true);
                LogSafe("INFO", $"Chart settings saved for version {CurrentVersion}");
            }
            finally
            {
                _chartFileLock.Release();
            }

            ChartSettingsChanged?.Invoke(this, settings);
        }

        // -- Observatory settings ------------------------------------------------------

        public ObservatorySettings GetObservatorySettings()
        {
            var observatoryPath = Path.Combine(_currentVersionPath, "observatory.settings.json");

            if (File.Exists(observatoryPath))
            {
                try
                {
                    var json = File.ReadAllText(observatoryPath);
                    var saved = JsonSerializer.Deserialize<ObservatorySettings>(json, _jsonReadOptions);
                    if (saved?.Observatories is { Count: > 0 })
                    {
                        LogSafe("INFO", "Loaded observatory settings from observatory.settings.json");
                        return saved;
                    }
                }
                catch (Exception ex)
                {
                    LogSafe("WARNING", $"Failed to read observatory.settings.json: {ex.Message} — using defaults");
                }
            }

            // First run: create a single default observatory from ObservatoryDefaults config section.
            var firstObs = new ObservatoryInfo();
            _configuration.GetSection("ObservatoryDefaults").Bind(firstObs);
            firstObs.Name = "Default Observatory";
            var defaults = new ObservatorySettings { Observatories = [firstObs] };

            LogSafe("INFO", "observatory.settings.json not found — first-run write from ObservatoryDefaults.");
            try
            {
                var json = JsonSerializer.Serialize(defaults, _jsonOptions);
                var tempPath = observatoryPath + ".tmp";
                File.WriteAllText(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, observatoryPath, overwrite: true);
                LogSafe("INFO", "Created observatory.settings.json from ObservatoryDefaults.");
            }
            catch (Exception ex)
            {
                LogSafe("WARNING", $"Failed to write observatory.settings.json on first run: {ex.Message}");
            }
            return defaults;
        }

        public async Task SaveObservatorySettingsAsync(ObservatorySettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);
            if (settings.Observatories.Count == 0)
                throw new InvalidOperationException("Cannot save an empty observatory list. At least one observatory is required.");

            var observatoryPath = Path.Combine(_currentVersionPath, "observatory.settings.json");

            if (!await _observatoryFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring observatory settings lock.");

            try
            {
                var json = JsonSerializer.Serialize(settings, _jsonOptions);
                var tempPath = observatoryPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, observatoryPath, overwrite: true);
                LogSafe("INFO", $"Observatory settings saved to {observatoryPath}");
            }
            finally
            {
                _observatoryFileLock.Release();
            }
        }

        // -- Mode-aware device creation and change -----------------------------

        public SkySettings BuildDeviceForMode(int deviceNumber, string deviceName, MountType type, AlignmentMode mode)
        {
            var modeName = mode.ToString(); // "GermanPolar", "Polar", or "AltAz"
            var typeName = type.ToString(); // "Simulator" or "SkyWatcher"

            // Bind factory defaults for the requested alignment mode from DeviceTemplates
            var device = new SkySettings();
            _configuration.GetSection($"DeviceTemplates:{modeName}").Bind(device);
            // Set mount type
            device.Mount = typeName;

            // Override observatory properties with the first observatory in the collection
            var observatorySettings = GetObservatorySettings();
            var observatory = observatorySettings.Observatories.FirstOrDefault() ?? new ObservatoryInfo();
            device.Latitude = observatory.Latitude;
            device.Longitude = observatory.Longitude;
            device.Elevation = observatory.Elevation;
            device.UTCOffset = observatory.UTCOffset;

            device.DeviceNumber = deviceNumber;
            device.DeviceName = deviceName;
            device.Enabled = true;
            return device;
        }

        public async Task CreateDeviceForModeAsync(int deviceNumber, string deviceName, MountType type, AlignmentMode mode)
        {
            var device = BuildDeviceForMode(deviceNumber, deviceName, type, mode);
            await SaveDeviceSettingsAsync(deviceNumber, device);
            LogSafe("INFO", $"Created device {deviceNumber} ({deviceName}) for mount {type} and mode {mode}");
        }

        public async Task ChangeAlignmentModeAsync(int deviceNumber, AlignmentMode newMode)
        {
            var modeName = newMode.ToString(); // "GermanPolar", "Polar", or "AltAz"

            var existing = GetDeviceSettings(deviceNumber)
                ?? throw new InvalidOperationException($"Device {deviceNumber} not found.");

            // B2: Bind the new mode's template to get [UniqueSetting] replacement values
            var modeTemplate = new SkySettings();
            _configuration.GetSection($"DeviceTemplates:{modeName}").Bind(modeTemplate);

            // B2: Copy [UniqueSetting] properties from template; all [CommonSetting] properties are preserved
            var uniqueProps = typeof(SkySettings)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.GetCustomAttribute<UniqueSettingAttribute>() != null && p.CanWrite);

            foreach (var prop in uniqueProps)
                prop.SetValue(existing, prop.GetValue(modeTemplate));

            existing.AlignmentMode = newMode.ToString();
            await SaveDeviceSettingsAsync(deviceNumber, existing);
            LogSafe("INFO", $"Changed device {deviceNumber} alignment mode to {modeName}");
        }

        // -- Private helpers ---------------------------------------------------

        private async Task<Dictionary<string, JsonElement>> ReadSettingsFileAsync(string path)
        {
            if (!File.Exists(path))
                return [];

            try
            {
                var json = await File.ReadAllTextAsync(path);
                return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)
                       ?? [];
            }
            catch
            {
                return [];
            }
        }


        // -- Model-set settings ------------------------------------------------

        public ModelSetCollection GetModelSets()
        {
            if (!File.Exists(ModelSetsSettingsPath))
                return DefaultModelSetCollection();

            try
            {
                var json = File.ReadAllText(ModelSetsSettingsPath);
                return JsonSerializer.Deserialize<ModelSetCollection>(json, _jsonReadOptions)
                    ?? DefaultModelSetCollection();
            }
            catch
            {
                return DefaultModelSetCollection();
            }
        }

        public async Task SaveModelSetsAsync(ModelSetCollection modelSets)
        {
            ArgumentNullException.ThrowIfNull(modelSets);

            if (!await _modelSetsFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring model-sets settings lock.");

            try
            {
                var json = JsonSerializer.Serialize(modelSets, _jsonOptions);
                var tempPath = ModelSetsSettingsPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, ModelSetsSettingsPath, overwrite: true);
                LogSafe("INFO", $"Model-set settings saved for version {CurrentVersion}");
            }
            finally
            {
                _modelSetsFileLock.Release();
            }

            ModelSetsChanged?.Invoke(this, modelSets);
        }

        private static ModelSetCollection DefaultModelSetCollection() => new()
        {
            ActiveModelSet = "Prototype",
            ModelSets =
            [
                new ModelSetEntry
                {
                    Name        = "Prototype",
                    Description = "Cylinder placeholders — no .glb files required",
                    Models      = new ModelFiles(),
                    Camera      = null
                }
            ]
        };


        // -- Carousel settings -------------------------------------------------

        // Never overwrites an existing (possibly migrated) file that has slides. Releases before 0.2.7
        // wrote a slide-less default file, which is migrated forward on upgrade and would otherwise
        // hide the bundled images forever, so a file with no slides is repopulated.
        private void EnsureCarouselSettingsFile(string webRootPath)
        {
            var fileExists = File.Exists(CarouselSettingsPath);
            if (fileExists && CarouselFileHasSlides()) return;

            try
            {
                var carouselPath = Path.Combine(webRootPath, "images", "carousel");
                var settings = CarouselSettings.CreateDefault();
                foreach (var directory in Directory.EnumerateDirectories(carouselPath).OrderBy(Path.GetFileName, StringComparer.Ordinal))
                {
                    var folder = Path.GetFileName(directory);
                    if (!CarouselSettings.IsPlainName(folder))
                    {
                        LogSafe("WARNING", $"Carousel folder ignored: invalid name '{folder}'");
                        continue;
                    }

                    var slides = new List<CarouselSlide>();
                    foreach (var file in Directory.EnumerateFiles(directory).OrderBy(Path.GetFileName, StringComparer.Ordinal))
                    {
                        if (!string.Equals(Path.GetExtension(file), ".jpg", StringComparison.OrdinalIgnoreCase)) continue;
                        var name = Path.GetFileName(file);
                        if (!CarouselSettings.IsPlainName(name))
                        {
                            LogSafe("WARNING", $"Carousel image ignored: invalid name '{name}'");
                            continue;
                        }
                        slides.Add(new CarouselSlide { File = name, Caption = Path.GetFileNameWithoutExtension(name) });
                    }

                    var show = settings.Shows.FirstOrDefault(s => string.Equals(s.Id, folder, StringComparison.OrdinalIgnoreCase));
                    if (show is not null && show.Slides.Count > 0)
                    {
                        LogSafe("WARNING", $"Carousel folder ignored: show id '{folder}' already exists");
                        continue;
                    }
                    if (show is null && slides.Count > 0)
                    {
                        show = new CarouselShow { Id = folder, Title = folder };
                        settings.Shows.Add(show);
                    }
                    if (show is not null)
                    {
                        show.Folder = folder;
                        show.Slides = slides;
                    }
                }

                if (fileExists && !settings.Shows.Any(s => s.Slides.Count > 0))
                {
                    LogSafe("WARNING", $"No carousel images found in '{carouselPath}'; existing carousel settings kept.");
                    return;
                }

                var json = JsonSerializer.Serialize(settings, _jsonOptions);
                var tempPath = CarouselSettingsPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(tempPath, json, Encoding.UTF8);
                    File.Move(tempPath, CarouselSettingsPath, overwrite: fileExists);
                }
                finally
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogSafe("WARNING", $"Could not create carousel settings file: {ex.Message}");
            }
        }

        // An unreadable file counts as having slides so a hand-edited file is never overwritten.
        private bool CarouselFileHasSlides()
        {
            try
            {
                var settings = JsonSerializer.Deserialize<CarouselSettings>(File.ReadAllText(CarouselSettingsPath), _jsonReadOptions);
                return settings is null || settings.Shows?.Any(s => s?.Slides?.Count > 0) == true;
            }
            catch (Exception)
            {
                return true;
            }
        }

        public CarouselSettings GetCarouselSettings()
        {
            if (!File.Exists(CarouselSettingsPath))
                return CarouselSettings.CreateDefault();

            try
            {
                var json = File.ReadAllText(CarouselSettingsPath);
                var settings = JsonSerializer.Deserialize<CarouselSettings>(json, _jsonReadOptions);
                if (settings == null)
                    return CarouselSettings.CreateDefault();
                return settings.Sanitize(msg => LogSafe("WARNING", msg));
            }
            catch (Exception ex)
            {
                LogSafe("WARNING", $"Carousel settings unreadable, using defaults: {ex.Message}");
                return CarouselSettings.CreateDefault();
            }
        }

        public async Task SaveCarouselSettingsAsync(CarouselSettings settings)
        {
            ArgumentNullException.ThrowIfNull(settings);

            if (!await _carouselFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring carousel settings lock.");

            try
            {
                var json = JsonSerializer.Serialize(settings, _jsonOptions);
                var tempPath = CarouselSettingsPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, CarouselSettingsPath, overwrite: true);
                LogSafe("INFO", $"Carousel settings saved for version {CurrentVersion}");
            }
            finally
            {
                _carouselFileLock.Release();
            }

            CarouselSettingsChanged?.Invoke(this, settings);
        }

        public async Task SetCarouselActiveShowAsync(string showId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(showId);

            if (!await _carouselFileLock.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new TimeoutException("Timeout acquiring carousel settings lock.");

            CarouselSettings raw;
            try
            {
                if (!File.Exists(CarouselSettingsPath)) return;

                try
                {
                    var current = await File.ReadAllTextAsync(CarouselSettingsPath);
                    raw = JsonSerializer.Deserialize<CarouselSettings>(current, _jsonReadOptions)
                          ?? throw new JsonException("Empty carousel settings");
                }
                catch (Exception ex)
                {
                    LogSafe("WARNING", $"Carousel active show not saved, file unreadable: {ex.Message}");
                    return;
                }

                if (string.Equals(raw.ActiveShow, showId, StringComparison.Ordinal)) return;

                raw.ActiveShow = showId;
                var json = JsonSerializer.Serialize(raw, _jsonOptions);
                var tempPath = CarouselSettingsPath + ".tmp";
                await File.WriteAllTextAsync(tempPath, json, Encoding.UTF8);
                File.Move(tempPath, CarouselSettingsPath, overwrite: true);
            }
            finally
            {
                _carouselFileLock.Release();
            }

            CarouselSettingsChanged?.Invoke(this, raw);
        }

        private void LogSafe(string level, string message)
        {
            try
            {
                switch (level.ToUpperInvariant())
                {
                    case "ERROR":
                        ASCOM.Alpaca.Logging.LogError(message);
                        break;
                    case "WARNING":
                        ASCOM.Alpaca.Logging.LogWarning(message);
                        break;
                    default:
                        ASCOM.Alpaca.Logging.LogVerbose(message);
                        break;
                }
            }
            catch
            {
                var prefix = level switch
                {
                    "ERROR" => "❌ ERROR",
                    "WARNING" => "⚠️ WARNING",
                    _ => "ℹ️ INFO"
                };
                Console.WriteLine($"{prefix} [VersionedSettingsService]: {message}");
            }
        }
    }
}
