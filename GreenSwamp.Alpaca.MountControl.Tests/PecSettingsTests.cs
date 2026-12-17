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

using ASCOM.Common.DeviceInterfaces;
using GreenSwamp.Alpaca.Settings.Models;
using GreenSwamp.Alpaca.Settings.Services;
using Microsoft.Extensions.Configuration;

namespace GreenSwamp.Alpaca.MountControl.Tests;

// Serialised: the service resolves its folder from a process-wide environment variable.
[Collection("SettingsPathEnv")]
public class PecSettingsTests : IDisposable
{
    private const string EnvVar = "GREENSWAMP_SETTINGS_PATH";
    private readonly string? _oldEnv = Environment.GetEnvironmentVariable(EnvVar);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gs-pec-" + Guid.NewGuid().ToString("N"));

    public PecSettingsTests()
    {
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable(EnvVar, _root);
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(EnvVar, _oldEnv);
        try { Directory.Delete(_root, true); } catch { /* best effort */ }
    }

    private static VersionedSettingsService CreateService()
        => new(new ConfigurationBuilder().Build());

    private static Settings.Models.SkySettings NewDevice(VersionedSettingsService svc)
        => svc.BuildDeviceForMode(0, "PecTest", MountType.Simulator, AlignmentMode.GermanPolar);

    [Fact]
    public void NewDevice_HasPecDefaults_AndNoModelSelected()
    {
        var svc = CreateService();
        var device = NewDevice(svc);

        Assert.Equal(string.Empty, device.PecModel);
        Assert.Equal(1.0, device.PecGain);
        Assert.Equal(0.0, device.PecPhaseShiftDegrees);
        Assert.Equal(0.0, device.PecWormPeriodSeconds);
        Assert.Equal(5, device.PecHarmonics);
        Assert.Equal(3, device.PecCaptureCycles);
        Assert.False(device.PecPlayOnConnect);
        Assert.False(device.PpecOn);

        var runtime = new SkySettings(device, svc);
        Assert.Equal(string.Empty, runtime.PecModelName);
        Assert.Equal(1.0, runtime.PecGain);
        Assert.False(runtime.PecPlayOnConnect);
    }

    [Fact]
    public void ApplySettings_ClampsOutOfRangeValues()
    {
        var svc = CreateService();
        var device = NewDevice(svc);
        device.PecGain = 5;
        device.PecPhaseShiftDegrees = -400;
        device.PecWormPeriodSeconds = -3;
        device.PecHarmonics = 99;
        device.PecCaptureCycles = 0;
        device.PecModel = "  Night one ";

        var runtime = new SkySettings(device, svc);

        Assert.Equal(1.2, runtime.PecGain);
        Assert.Equal(-180, runtime.PecPhaseShiftDegrees);
        Assert.Equal(0, runtime.PecWormPeriodSeconds);
        Assert.Equal(10, runtime.PecHarmonics);
        Assert.Equal(1, runtime.PecCaptureCycles);
        Assert.Equal("Night one", runtime.PecModelName);
    }

    [Fact]
    public async Task PecSettings_RoundTripThroughDeviceFile()
    {
        var svc = CreateService();
        var device = NewDevice(svc);
        await svc.SaveDeviceSettingsAsync(device.DeviceNumber, device);

        var runtime = new SkySettings(svc.GetDeviceSettings(device.DeviceNumber)!, svc)
        {
            PecModelName = "Night one",
            PecGain = 0.8,
            PecPhaseShiftDegrees = 45,
            PecWormPeriodSeconds = 479,
            PecHarmonics = 7,
            PecCaptureCycles = 4,
            PecPlayOnConnect = true,
            PecReversePhd = true,
            PecLineage = "sensor:abc"
        };
        await runtime.SaveAsync();

        var saved = svc.GetDeviceSettings(device.DeviceNumber)!;
        Assert.Equal("Night one", saved.PecModel);
        Assert.Equal(0.8, saved.PecGain);
        Assert.Equal(45, saved.PecPhaseShiftDegrees);
        Assert.Equal(479, saved.PecWormPeriodSeconds);
        Assert.Equal(7, saved.PecHarmonics);
        Assert.Equal(4, saved.PecCaptureCycles);
        Assert.True(saved.PecPlayOnConnect);
        Assert.True(saved.PecReversePhd);
        Assert.Equal("sensor:abc", saved.PecLineage);

        var reloaded = new SkySettings(saved, svc);
        Assert.Equal("Night one", reloaded.PecModelName);
        Assert.Equal(0.8, reloaded.PecGain);
        Assert.Equal(4, reloaded.PecCaptureCycles);
        Assert.True(reloaded.PecPlayOnConnect);
    }

    [Fact]
    public void DevicePecFolder_SitsBesideDeviceSettingsFile()
    {
        var svc = CreateService();
        var settingsDir = Path.GetDirectoryName(svc.GetDeviceSettingsPath(3));

        Assert.Equal(Path.Combine(settingsDir!, "device-03.pec"), svc.GetDevicePecFolder(3));
        Assert.Throws<ArgumentOutOfRangeException>(() => svc.GetDevicePecFolder(100));
    }

    [Fact]
    public async Task Export_IncludesDevicePecFiles()
    {
        var svc = CreateService();
        var device = NewDevice(svc);
        await svc.SaveDeviceSettingsAsync(device.DeviceNumber, device);
        var folder = svc.GetDevicePecFolder(device.DeviceNumber);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Night one.json"), "{}");

        var exporter = new SettingsExportService(svc);
        using var zip = await exporter.GenerateExportZipAsync();
        using var archive = new System.IO.Compression.ZipArchive(zip, System.IO.Compression.ZipArchiveMode.Read);

        Assert.Contains(archive.Entries, e => e.FullName == "settings/device-00.pec/Night one.json");
        Assert.True((await exporter.GetExportInfoAsync()).FileCount >= 2);
    }

    [Fact]
    public void VersionUpgrade_CopiesDevicePecFiles()
    {
        var old = Path.Combine(_root, "0.0.1");
        Directory.CreateDirectory(Path.Combine(old, "device-00.pec"));
        File.WriteAllText(Path.Combine(old, "device-00.settings.json"), "{}");
        File.WriteAllText(Path.Combine(old, "device-00.pec", "Night one.json"), "{}");

        var svc = CreateService();

        Assert.True(File.Exists(Path.Combine(svc.GetDevicePecFolder(0), "Night one.json")));
    }

    [Fact]
    public async Task DeleteDevice_RemovesPecFolder()
    {
        var svc = CreateService();
        var device = NewDevice(svc);
        await svc.SaveDeviceSettingsAsync(device.DeviceNumber, device);
        var folder = svc.GetDevicePecFolder(device.DeviceNumber);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "Night one.json"), "{}");

        await svc.DeleteDeviceSettingsAsync(device.DeviceNumber);

        Assert.False(Directory.Exists(folder));
        Assert.False(File.Exists(svc.GetDeviceSettingsPath(device.DeviceNumber)));
    }
}
