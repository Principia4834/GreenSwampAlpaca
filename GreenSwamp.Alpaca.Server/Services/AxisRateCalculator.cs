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

using GreenSwamp.Alpaca.Server.Models;

namespace GreenSwamp.Alpaca.Server.Services
{
    /// <summary>
    /// Derives the actual (measured) axis slew rate, as a multiple of sidereal, from successive
    /// axis step snapshots. The rate is smoothed with a four-sample weighted moving average
    /// (weights 1..4, newest sample weighted highest). Not thread-safe: call from one loop only.
    /// </summary>
    public sealed class AxisRateCalculator
    {
        /// <summary>Sidereal rate in arcseconds per second.</summary>
        public const double SiderealArcSecPerSec = 15.041067;

        private const int Window = 4;

        private sealed class DeviceHistory
        {
            public double[]? PrevSteps;
            public DateTime PrevTime;
            public readonly double[][] Samples = [new double[Window], new double[Window]];
            public readonly int[] Counts = new int[2];
            public readonly double[] Smoothed = new double[2];
        }

        private readonly Dictionary<int, DeviceHistory> _history = [];

        /// <summary>Steps per arcsecond for an axis, from its steps-per-revolution.</summary>
        public static double StepsPerArcSec(long stepsPerRevolution) => stepsPerRevolution / 360.0 / 3600;

        /// <summary>
        /// Updates the history for a device with a new snapshot and returns the smoothed
        /// rate for each axis as a multiple of sidereal.
        /// </summary>
        public double[] Update(int deviceNumber, TelescopeStateModel state)
        {
            if (!_history.TryGetValue(deviceNumber, out var h))
                _history[deviceNumber] = h = new DeviceHistory();

            var steps = state.AxisSteps;
            if (state.LastUpdate == default || steps is null || steps.Length < 2)
            {
                Reset(h);
                return [0, 0];
            }

            if (h.PrevSteps is null)
            {
                h.PrevSteps = [steps[0], steps[1]];
                h.PrevTime = state.LastUpdate;
                return [0, 0];
            }

            var dt = (state.LastUpdate - h.PrevTime).TotalSeconds;
            if (dt <= 0) return [h.Smoothed[0], h.Smoothed[1]];

            for (var axis = 0; axis < 2; axis++)
            {
                var stepsPerRev = state.StepsPerRevolution is { Length: > 1 } ? state.StepsPerRevolution[axis] : 0;
                var stepsPerArcSec = StepsPerArcSec(stepsPerRev);
                var rate = stepsPerArcSec > 0
                    ? Math.Abs(steps[axis] - h.PrevSteps[axis]) / stepsPerArcSec / dt / SiderealArcSecPerSec
                    : 0.0;
                h.Smoothed[axis] = Push(h, axis, rate);
                h.PrevSteps[axis] = steps[axis];
            }

            h.PrevTime = state.LastUpdate;
            return [h.Smoothed[0], h.Smoothed[1]];
        }

        private static double Push(DeviceHistory h, int axis, double rate)
        {
            var buf = h.Samples[axis];
            // Shift oldest out, newest at the end
            for (var i = 0; i < Window - 1; i++) buf[i] = buf[i + 1];
            buf[Window - 1] = rate;
            if (h.Counts[axis] < Window) h.Counts[axis]++;

            var n = h.Counts[axis];
            double sum = 0, weights = 0;
            for (var k = 0; k < n; k++)
            {
                var w = k + 1;
                sum += buf[Window - n + k] * w;
                weights += w;
            }
            return sum / weights;
        }

        private static void Reset(DeviceHistory h)
        {
            h.PrevSteps = null;
            Array.Clear(h.Counts);
            Array.Clear(h.Smoothed);
            foreach (var s in h.Samples) Array.Clear(s);
        }
    }
}
