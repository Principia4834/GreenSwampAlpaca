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

namespace GreenSwamp.Alpaca.MountControl.Tests;

public class GotoPollingEstimateTests
{
    [Theory]
    [InlineData(0.0, 3.5, 1.5)]
    [InlineData(90.0, 3.5, 1.5 + 90.0 / 3.5)]
    [InlineData(-180.0, 3.5, 1.5 + 180.0 / 3.5)]
    public void EstimateAxisSlewSec_RampPlusDistanceOverRate(double dist, double rate, double expected)
        => Assert.Equal(expected, Mount.EstimateAxisSlewSec(dist, rate), 6);

    [Theory]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void EstimateAxisSlewSec_NonPositiveRate_IsNaN(double rate)
        => Assert.True(double.IsNaN(Mount.EstimateAxisSlewSec(90.0, rate)));

    [Fact]
    public void EstimateAxisSlewSec_NaNDistance_IsNaN()
        => Assert.True(double.IsNaN(Mount.EstimateAxisSlewSec(double.NaN, 3.5)));

    [Theory]
    [InlineData(52.929, 52.929 - (2.0 + 0.05 * 52.929))]
    [InlineData(14.358, 14.358 - (2.0 + 0.05 * 14.358))]
    [InlineData(1.5, 0.0)]
    [InlineData(3.0, 0.85)]
    public void QuietPollEndSec_EstimateLessTwoSecondsAndFivePercent(double est, double expected)
        => Assert.Equal(expected, Mount.QuietPollEndSec(est), 6);

    [Fact]
    public void QuietPollEndSec_NoEstimate_PollsImmediately()
        => Assert.Equal(0.0, Mount.QuietPollEndSec(double.NaN));

    [Fact]
    public void QuietPollEndSec_CoversObservedLongestShortfall()
    {
        // 180 deg slew: estimated 52.9 s, finished in 51.1 s (1.8 s early).
        var est = Mount.EstimateAxisSlewSec(180.0, 3.5);
        Assert.True(Mount.QuietPollEndSec(est) < 51.1);
    }
}
