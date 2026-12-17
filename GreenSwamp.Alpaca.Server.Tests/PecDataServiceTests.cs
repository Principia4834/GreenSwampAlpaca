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

using GreenSwamp.Alpaca.MountControl.Pec;
using GreenSwamp.Alpaca.Server.Services;
using Xunit;

namespace GreenSwamp.Alpaca.Server.Tests;

public class PecDataServiceTests
{
    private static PecModel Model(int points) => new()
    {
        Name = "Test",
        WormPeriodSeconds = 479.0,
        StepsPerWormCycle = 1000,
        C0 = 0,
        A = [4.0, 1.0],
        B = [0.0, 2.0],
        Cycles = 3,
        Points = [.. Enumerable.Range(0, points).Select(i => new PecPoint(i / (double)points, 1.0, i % 3))]
    };

    [Fact]
    public void ToCurve_SamplesOneWormTurnFromTheModel()
    {
        var model = Model(10);

        var curve = PecDataService.ToCurve(model);

        Assert.Equal(PecDataService.CurvePoints, curve.Phase.Length);
        Assert.Equal(0.0, curve.Phase[0]);
        Assert.Equal(model.Error(curve.Phase[7]), curve.ErrorArcsec[7], 9);
        Assert.Equal(model.Rate(curve.Phase[7]), curve.RateArcsecPerSec[7], 9);
        Assert.Equal(2, curve.HarmonicAmplitudesArcsec.Length);
        Assert.Equal(4.0, curve.HarmonicAmplitudesArcsec[0], 9);
        Assert.Equal(model.PeakToPeak(), curve.PeakToPeakArcsec, 9);
    }

    [Fact]
    public void ToCurve_ThinsCapturedPointsToTheLimit()
    {
        var curve = PecDataService.ToCurve(Model(PecDataService.MaxCapturePoints * 3));

        Assert.InRange(curve.Points.Count, 1, PecDataService.MaxCapturePoints);
    }

    [Fact]
    public void ToCurve_KeepsAllPointsWhenUnderTheLimit()
    {
        Assert.Equal(10, PecDataService.ToCurve(Model(10)).Points.Count);
    }
}
