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

namespace GreenSwamp.Alpaca.Server.Models
{
    /// <summary>Where PEC and PPEC stand on one mount. Sent to PEC chart and editor windows about four times a second.</summary>
    public record PecStatusDto(
        int DeviceNumber,
        long TimestampMs,
        bool Connected,
        string ModelName,
        bool Playing,
        bool Active,
        double? Phase,
        double CorrectionArcsecPerSec,
        long Cycles,
        string? Problem,
        bool CanPPec,
        bool PPecOn,
        bool PecTraining,
        bool PecTrainInProgress);

    /// <summary>One live playback reading, for the phase and correction trace.</summary>
    public record PecLivePointDto(long TimestampMs, double Phase, double CorrectionArcsecPerSec);

    /// <summary>A saved model in a list.</summary>
    public record PecModelInfoDto(
        string Name,
        DateTime CreatedUtc,
        string Source,
        string Lineage,
        int Harmonics,
        int Cycles,
        double PeakToPeakArcsec,
        double ResidualRmsArcsec);

    /// <summary>A captured point as drawn, phase in turns.</summary>
    public record PecCapturePointDto(double Phase, double ErrorArcsec, int Cycle);

    /// <summary>A model as drawn: the fitted curve sampled round one worm turn, and the points it was fitted to.</summary>
    public record PecCurveDto(
        string Name,
        double WormPeriodSeconds,
        double StepsPerWormCycle,
        int Harmonics,
        double PeakToPeakArcsec,
        double ResidualRmsArcsec,
        double[] Phase,
        double[] ErrorArcsec,
        double[] RateArcsecPerSec,
        double[] HarmonicAmplitudesArcsec,
        IReadOnlyList<PecCapturePointDto> Points);
}
