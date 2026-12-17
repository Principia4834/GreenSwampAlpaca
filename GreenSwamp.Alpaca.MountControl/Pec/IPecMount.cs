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
namespace GreenSwamp.Alpaca.MountControl.Pec;

/// <summary>
/// What the PEC engine needs of a mount, so that the same playback can drive this server's own mounts or another
/// through ASCOM.
/// </summary>
public interface IPecMount
{
    /// <summary>The right ascension axis's motor position in steps, as the controller counts them.</summary>
    long GetRaMotorSteps();

    /// <summary>
    /// Adds a speed to right ascension tracking, in arcseconds of hour angle a second: positive turns the axis
    /// further west than tracking alone would. Zero takes the correction away.
    /// </summary>
    void SetRaRateOffsetArcsecPerSec(double arcsecPerSec);

    /// <summary>Tracking is on.</summary>
    bool IsTracking { get; }

    /// <summary>A slew, goto, move or park is under way: playback stands aside.</summary>
    bool IsSlewing { get; }
}
