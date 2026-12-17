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

using ASCOM.Alpaca;
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.MountControl.Pec;
using GreenSwamp.Alpaca.Server.Models;
using GreenSwamp.Alpaca.Server.Services;
using Microsoft.AspNetCore.Mvc;
using System.Net.Mime;
using System.Text;

namespace GreenSwamp.Alpaca.Server.Controllers
{
    /// <summary>
    /// Periodic-error correction (PEC) and PPEC for one mount: status, saved models, playback and PPEC control.
    /// <para>
    /// Models live beside the mount's settings in <c>device-nn.pec\</c>. Import accepts this server's JSON or an
    /// EQMOD/PEMPro PEC file; export gives either. Every endpoint needs the same authorisation as the other
    /// management APIs.
    /// </para>
    /// </summary>
    [ServiceFilter(typeof(AuthorizationFilter))]
    [ApiExplorerSettings(GroupName = "PEC")]
    [ApiController]
    [Route("api/pec/{deviceNumber:int}")]
    [Produces(MediaTypeNames.Application.Json)]
    public class PecController(PecDataService pec, ILogger<PecController> logger) : ControllerBase
    {
        /// <summary>Largest model file accepted, in bytes.</summary>
        public const long MaxUploadBytes = 2 * 1024 * 1024;

        private readonly PecDataService _pec = pec ?? throw new ArgumentNullException(nameof(pec));
        private readonly ILogger<PecController> _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        // -- Status ---------------------------------------------------------------------------------

        /// <summary>The PEC and PPEC state of the mount now.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <response code="200">Status returned. A mount that is not connected reports <c>Connected: false</c>.</response>
        /// <response code="404">There is no such device.</response>
        [HttpGet("status")]
        [ProducesResponseType(typeof(PecStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult GetStatus(int deviceNumber) =>
            MountMissing(deviceNumber) ?? Ok(_pec.GetStatus(deviceNumber));

        // -- Models ---------------------------------------------------------------------------------

        /// <summary>The saved models of the mount.</summary>
        /// <response code="200">Models returned, possibly none.</response>
        /// <response code="404">There is no such device.</response>
        [HttpGet("models")]
        [ProducesResponseType(typeof(IReadOnlyList<PecModelInfoDto>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult ListModels(int deviceNumber) =>
            MountMissing(deviceNumber) ?? Ok(_pec.ListModels(deviceNumber));

        /// <summary>A model as chart data: the fitted curve round one worm turn and the points it was fitted to.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="name">The model name.</param>
        /// <response code="200">Curve returned.</response>
        /// <response code="404">There is no such device or model.</response>
        [HttpGet("models/{name}")]
        [ProducesResponseType(typeof(PecCurveDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult GetModel(int deviceNumber, string name)
        {
            if (MountMissing(deviceNumber) is { } missing) return missing;
            var curve = _pec.GetCurve(deviceNumber, name);
            return curve is null ? NotFound(Error($"PEC model '{name}' was not found.")) : Ok(curve);
        }

        /// <summary>Imports a model file: this server's JSON or an EQMOD/PEMPro PEC file.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="file">The model file, up to 2 MB.</param>
        /// <param name="harmonics">Harmonics to fit to an EQMOD file, 1 to 10. Ignored for JSON.</param>
        /// <response code="201">Model saved. The body gives its name and curve.</response>
        /// <response code="400">No file, or it is neither JSON nor an EQMOD PEC file.</response>
        /// <response code="404">There is no such device.</response>
        /// <response code="413">The file is over 2 MB.</response>
        [HttpPost("models/import")]
        [Consumes("multipart/form-data")]
        [ProducesResponseType(typeof(PecCurveDto), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status413RequestEntityTooLarge)]
        public async Task<IActionResult> ImportModelAsync(int deviceNumber, IFormFile file, [FromQuery] int harmonics = PecModel.DefaultHarmonics)
        {
            if (MountMissing(deviceNumber) is { } missing) return missing;
            if (file is null || file.Length == 0)
                return BadRequest(Error("No file was uploaded or the file is empty."));
            if (file.Length > MaxUploadBytes)
                return StatusCode(StatusCodes.Status413RequestEntityTooLarge,
                    Error($"File size {file.Length:N0} bytes exceeds the 2 MB limit."));
            if (harmonics is < 1 or > 10)
                return BadRequest(Error("harmonics must be 1 to 10."));

            string text;
            using (var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8))
                text = await reader.ReadToEndAsync();

            try
            {
                var name = _pec.ImportModel(deviceNumber, text, file.FileName, harmonics);
                _logger.LogInformation("PEC model {Name} imported for device {Device}", name, deviceNumber);
                var curve = _pec.GetCurve(deviceNumber, name);
                return CreatedAtAction(nameof(GetModel), new { deviceNumber, name }, curve);
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException)
            {
                return BadRequest(Error(ex.Message));
            }
        }

        /// <summary>Downloads a model as a file.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="name">The model name.</param>
        /// <param name="format"><c>json</c> (default) or <c>eqmod</c>.</param>
        /// <response code="200">The file, as an attachment.</response>
        /// <response code="400">Unknown format.</response>
        /// <response code="404">There is no such device or model.</response>
        [HttpGet("models/{name}/export")]
        [Produces("application/octet-stream", MediaTypeNames.Application.Json)]
        [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult ExportModel(int deviceNumber, string name, [FromQuery] string format = "json")
        {
            if (MountMissing(deviceNumber) is { } missing) return missing;
            var eqmod = string.Equals(format, "eqmod", StringComparison.OrdinalIgnoreCase);
            if (!eqmod && !string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
                return BadRequest(Error("format must be 'json' or 'eqmod'."));

            try
            {
                var (fileName, contents) = _pec.ExportModel(deviceNumber, name, eqmod);
                return File(Encoding.UTF8.GetBytes(contents), eqmod ? MediaTypeNames.Text.Plain : MediaTypeNames.Application.Json, fileName);
            }
            catch (KeyNotFoundException)
            {
                return NotFound(Error($"PEC model '{name}' was not found."));
            }
        }

        /// <summary>Deletes a model. Playback of that model is stopped first.</summary>
        /// <response code="204">Deleted.</response>
        /// <response code="404">There is no such device or model.</response>
        [HttpDelete("models/{name}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult DeleteModel(int deviceNumber, string name)
        {
            if (MountMissing(deviceNumber) is { } missing) return missing;
            if (!_pec.DeleteModel(deviceNumber, name))
                return NotFound(Error($"PEC model '{name}' was not found."));
            _logger.LogInformation("PEC model {Name} deleted for device {Device}", name, deviceNumber);
            return NoContent();
        }

        // -- Playback -------------------------------------------------------------------------------

        /// <summary>Starts software PEC playback.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="name">The model to play. Omit it to play the one selected in the mount's settings.</param>
        /// <response code="200">Playback started. The body is the new status.</response>
        /// <response code="404">There is no such device.</response>
        /// <response code="409">The mount is not running, has no such model, or PPEC or PPEC training is in use.</response>
        [HttpPost("playback/start")]
        [ProducesResponseType(typeof(PecStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
        public IActionResult StartPlayback(int deviceNumber, [FromQuery] string? name = null) =>
            Control(deviceNumber, () => _pec.StartPlayback(deviceNumber, name));

        /// <summary>Stops software PEC playback and takes the correction away.</summary>
        /// <response code="200">Playback stopped. The body is the new status.</response>
        /// <response code="404">There is no such device.</response>
        [HttpPost("playback/stop")]
        [ProducesResponseType(typeof(PecStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult StopPlayback(int deviceNumber) =>
            Control(deviceNumber, () => _pec.StopPlayback(deviceNumber));

        /// <summary>Sets the playback gain and/or phase shift. They are saved with the mount's settings.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="settings">The values to change. An omitted value is left as it is.</param>
        /// <response code="200">Applied. The body is the new status.</response>
        /// <response code="400">A value is out of range: gain 0 to 1.2, phase shift -180 to 180 degrees.</response>
        /// <response code="404">There is no such device.</response>
        [HttpPut("playback/settings")]
        [ProducesResponseType(typeof(PecStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        public IActionResult SetPlaybackSettings(int deviceNumber, [FromBody] PecPlaybackSettingsRequest settings)
        {
            if (settings is null) return BadRequest(Error("Request body is required."));
            if (settings.Gain is { } g && (!double.IsFinite(g) || g < 0 || g > 1.2))
                return BadRequest(Error("gain must be 0 to 1.2."));
            if (settings.PhaseShiftDegrees is { } p && (!double.IsFinite(p) || p < -180 || p > 180))
                return BadRequest(Error("phaseShiftDegrees must be -180 to 180."));

            return Control(deviceNumber, () => _pec.SetPlaybackSettings(deviceNumber, settings.Gain, settings.PhaseShiftDegrees));
        }

        // -- PPEC -----------------------------------------------------------------------------------

        /// <summary>Turns the mount's own PPEC on or off. Turning it on stops software PEC.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="on">True to turn PPEC on.</param>
        /// <response code="200">Done. The body is the new status.</response>
        /// <response code="404">There is no such device.</response>
        /// <response code="409">The mount is not running or does not support PPEC.</response>
        [HttpPut("ppec")]
        [ProducesResponseType(typeof(PecStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
        public IActionResult SetPPec(int deviceNumber, [FromQuery] bool on) =>
            Control(deviceNumber, () => _pec.SetPPec(deviceNumber, on));

        /// <summary>Starts or stops PPEC training on the mount. Starting it stops software PEC.</summary>
        /// <param name="deviceNumber">The device number.</param>
        /// <param name="on">True to start training.</param>
        /// <response code="200">Done. The body is the new status.</response>
        /// <response code="404">There is no such device.</response>
        /// <response code="409">The mount is not running or does not support PPEC.</response>
        [HttpPut("ppec/training")]
        [ProducesResponseType(typeof(PecStatusDto), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
        [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
        public IActionResult SetPecTraining(int deviceNumber, [FromQuery] bool on) =>
            Control(deviceNumber, () => _pec.SetPecTraining(deviceNumber, on));

        // -- Helpers --------------------------------------------------------------------------------

        private static ErrorResponse Error(string message) => new() { Error = message };

        private IActionResult? MountMissing(int deviceNumber) =>
            MountRegistry.GetInstance(deviceNumber) is null
                ? NotFound(Error($"Device {deviceNumber} has no mount."))
                : null;

        // Runs a control action and returns the new status; a refused action is a state conflict.
        private IActionResult Control(int deviceNumber, Action action)
        {
            if (MountMissing(deviceNumber) is { } missing) return missing;
            try
            {
                action();
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(Error(ex.Message));
            }
            return Ok(_pec.GetStatus(deviceNumber));
        }
    }

    /// <summary>Playback settings to change. An omitted value is left as it is.</summary>
    public class PecPlaybackSettingsRequest
    {
        /// <summary>Correction scale, 0 to 1.2.</summary>
        public double? Gain { get; set; }

        /// <summary>Shift round the worm turn in degrees, -180 to 180.</summary>
        public double? PhaseShiftDegrees { get; set; }
    }
}
