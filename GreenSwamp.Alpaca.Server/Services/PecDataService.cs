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

using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.MountControl.Pec;
using GreenSwamp.Alpaca.Server.Hubs;
using GreenSwamp.Alpaca.Server.Models;
using Microsoft.AspNetCore.SignalR;
using System.Collections.Concurrent;
using static GreenSwamp.Alpaca.Server.Services.TelescopeStateService;

namespace GreenSwamp.Alpaca.Server.Services
{
    /// <summary>
    /// Singleton service behind the PEC windows. It reads each mount's PEC and PPEC state, serves its saved models
    /// as chart data, carries out model management, and streams live status to <see cref="PecHub"/> groups.
    ///
    /// Live status rides on <see cref="TelescopeStateService.DeviceStateChanged"/> (about every 250 ms) and is only
    /// built for devices with a subscribed window. Groups are named "Pec-{n}" like the chart hub's.
    /// </summary>
    public sealed class PecDataService : IDisposable
    {
        /// <summary>Live readings kept per device for a window that joins late.</summary>
        public const int MaxLivePoints = 1200;

        /// <summary>Points sampled round the worm turn for a drawn curve.</summary>
        public const int CurvePoints = 360;

        /// <summary>Most captured points sent for a drawn model; more are thinned evenly.</summary>
        public const int MaxCapturePoints = 2000;

        private readonly IHubContext<PecHub> _hub;
        private readonly TelescopeStateService _telescopeState;
        private readonly ILogger<PecDataService> _logger;

        private readonly ConcurrentDictionary<int, int> _subscribers = new();
        private readonly ConcurrentDictionary<int, ConcurrentQueue<PecLivePointDto>> _live = new();
        private readonly ConcurrentDictionary<int, PecStatusDto> _lastStatus = new();

        public PecDataService(IHubContext<PecHub> hub, TelescopeStateService telescopeState, ILogger<PecDataService> logger)
        {
            _hub = hub;
            _telescopeState = telescopeState;
            _logger = logger;
            _telescopeState.DeviceStateChanged += OnDeviceStateChanged;
        }

        // -- Subscriber gate (called by PecHub) -----------------------------------------------------

        public void OnClientJoined(int deviceNumber) =>
            _subscribers.AddOrUpdate(deviceNumber, 1, (_, v) => v + 1);

        public void OnClientLeft(int deviceNumber) =>
            _subscribers.AddOrUpdate(deviceNumber, 0, (_, v) => Math.Max(0, v - 1));

        private void OnDeviceStateChanged(object? sender, TelescopeStateChangedEventArgs e)
        {
            if (!_subscribers.TryGetValue(e.DeviceNumber, out var subs) || subs <= 0) return;
            try
            {
                var status = GetStatus(e.DeviceNumber);
                _lastStatus[e.DeviceNumber] = status;

                if (status.Playing && status.Phase is { } phase)
                {
                    var queue = _live.GetOrAdd(e.DeviceNumber, _ => new());
                    queue.Enqueue(new PecLivePointDto(status.TimestampMs, phase, status.CorrectionArcsecPerSec));
                    while (queue.Count > MaxLivePoints && queue.TryDequeue(out _)) { }
                }

                _ = _hub.Clients.Group(GroupName(e.DeviceNumber)).SendAsync("ReceivePecStatus", status);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "PEC status broadcast failed for device {Device}", e.DeviceNumber);
            }
        }

        public static string GroupName(int deviceNumber) => $"Pec-{deviceNumber}";

        // -- Status and history ---------------------------------------------------------------------

        /// <summary>The PEC and PPEC state of a mount now. A mount that is not there is reported as not connected.</summary>
        public PecStatusDto GetStatus(int deviceNumber)
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var mount = MountRegistry.GetInstance(deviceNumber);
            if (mount is null)
                return new PecStatusDto(deviceNumber, now, false, "", false, false, null, 0, 0, null, false, false, false, false);

            var state = mount.PecPlaybackState;
            return new PecStatusDto(
                deviceNumber, now, mount.IsConnected, mount.Settings.PecModelName,
                state.Running, state.Active, state.Phase, state.CorrectionArcsecondsPerSecond, state.Cycles, state.Problem,
                mount.CanPPec, mount.PPecOn, mount.PecTraining, mount.PecTrainInProgress);
        }

        /// <summary>Live readings since playback began, oldest first.</summary>
        public IReadOnlyList<PecLivePointDto> GetLiveHistory(int deviceNumber) =>
            _live.TryGetValue(deviceNumber, out var q) ? q.ToArray() : [];

        public void ClearLiveHistory(int deviceNumber)
        {
            if (_live.TryGetValue(deviceNumber, out var q)) while (q.TryDequeue(out _)) { }
        }

        // -- Models ---------------------------------------------------------------------------------

        /// <summary>The saved models of a mount.</summary>
        public IReadOnlyList<PecModelInfoDto> ListModels(int deviceNumber)
        {
            var store = RequireMount(deviceNumber).PecModels;
            var list = new List<PecModelInfoDto>();
            foreach (var name in store.Names())
            {
                var m = store.Get(name);
                if (m is null) continue;
                list.Add(new PecModelInfoDto(m.Name, m.CreatedUtc, m.Source, m.Lineage, m.Harmonics, m.Cycles,
                    m.PeakToPeak(), m.ResidualRmsArcseconds));
            }
            return list;
        }

        /// <summary>A model as chart data, or null if there is no such model.</summary>
        public PecCurveDto? GetCurve(int deviceNumber, string name)
        {
            var model = RequireMount(deviceNumber).PecModels.Get(name);
            return model is null ? null : ToCurve(model);
        }

        public static PecCurveDto ToCurve(PecModel model)
        {
            var phase = new double[CurvePoints];
            var error = new double[CurvePoints];
            var rate = new double[CurvePoints];
            for (var i = 0; i < CurvePoints; i++)
            {
                phase[i] = (double)i / CurvePoints;
                error[i] = model.Error(phase[i]);
                rate[i] = model.Rate(phase[i]);
            }

            var amplitudes = new double[model.Harmonics];
            for (var n = 1; n <= model.Harmonics; n++) amplitudes[n - 1] = model.Amplitude(n);

            var points = model.Points ?? [];
            var stride = Math.Max(1, (int)Math.Ceiling(points.Length / (double)MaxCapturePoints));
            var captured = new List<PecCapturePointDto>(Math.Min(points.Length, MaxCapturePoints));
            for (var i = 0; i < points.Length; i += stride)
                captured.Add(new PecCapturePointDto(points[i].Phase, points[i].ErrorArcseconds, points[i].Cycle));

            return new PecCurveDto(model.Name, model.WormPeriodSeconds, model.StepsPerWormCycle, model.Harmonics,
                model.PeakToPeak(), model.ResidualRmsArcseconds, phase, error, rate, amplitudes, captured);
        }

        /// <summary>Takes a model file in and returns the name it was saved under.</summary>
        /// <exception cref="InvalidOperationException">It is neither this server's JSON nor an EQMOD PEC file.</exception>
        public string ImportModel(int deviceNumber, string contents, string? fileName, int harmonics = PecModel.DefaultHarmonics) =>
            RequireMount(deviceNumber).PecModels.Import(contents, fileName, harmonics);

        /// <summary>A model as a file: this server's JSON, or an EQMOD PEC file.</summary>
        /// <exception cref="KeyNotFoundException">There is no such model.</exception>
        public (string FileName, string Contents) ExportModel(int deviceNumber, string name, bool eqmod) =>
            RequireMount(deviceNumber).PecModels.Export(name, eqmod);

        /// <summary>Deletes a model. Playback of that model is stopped first.</summary>
        public bool DeleteModel(int deviceNumber, string name)
        {
            var mount = RequireMount(deviceNumber);
            if (mount.IsPecPlaying && string.Equals(mount.Settings.PecModelName, name, StringComparison.OrdinalIgnoreCase))
                mount.StopPecPlayback();
            return mount.PecModels.Delete(name);
        }

        // -- Control --------------------------------------------------------------------------------

        /// <summary>Plays a model, or the one selected in settings if no name is given.</summary>
        /// <exception cref="InvalidOperationException">The mount is not running, has no such model, or PPEC is in use.</exception>
        public void StartPlayback(int deviceNumber, string? name = null)
        {
            ClearLiveHistory(deviceNumber);
            RequireMount(deviceNumber).StartPecPlayback(name);
        }

        public void StopPlayback(int deviceNumber) => RequireMount(deviceNumber).StopPecPlayback();

        /// <summary>Applies the settings' gain and phase shift to playback in progress.</summary>
        public void ApplyPlaybackSettings(int deviceNumber) => RequireMount(deviceNumber).UpdatePecPlayback();

        /// <summary>
        /// Sets the playback gain and/or phase shift. The mount's settings save them, and playback in progress picks them up.
        /// Values outside 0 to 1.2 (gain) or -180 to 180 (phase shift) are clamped by the settings.
        /// </summary>
        public void SetPlaybackSettings(int deviceNumber, double? gain, double? phaseShiftDegrees)
        {
            var mount = RequireMount(deviceNumber);
            if (gain.HasValue) mount.Settings.PecGain = gain.Value;
            if (phaseShiftDegrees.HasValue) mount.Settings.PecPhaseShiftDegrees = phaseShiftDegrees.Value;
            mount.UpdatePecPlayback();
        }

        /// <exception cref="InvalidOperationException">The mount is not running or does not support PPEC.</exception>
        public void SetPPec(int deviceNumber, bool on) => RequireMount(deviceNumber).PPecOn = on;

        /// <exception cref="InvalidOperationException">The mount is not running or does not support PPEC.</exception>
        public void SetPecTraining(int deviceNumber, bool on) => RequireMount(deviceNumber).PecTraining = on;

        private static GreenSwamp.Alpaca.MountControl.Mount RequireMount(int deviceNumber) =>
            MountRegistry.GetInstance(deviceNumber)
            ?? throw new InvalidOperationException($"Device {deviceNumber} has no mount");

        public void Dispose() => _telescopeState.DeviceStateChanged -= OnDeviceStateChanged;
    }
}
