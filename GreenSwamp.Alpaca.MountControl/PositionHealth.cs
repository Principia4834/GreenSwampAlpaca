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

using GreenSwamp.Alpaca.Mount.SkyWatcher;
using SkyWatcherErrorCode = GreenSwamp.Alpaca.Mount.SkyWatcher.ErrorCode;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>Outcome of one position-health evaluation made on the mount timer tick.</summary>
    internal enum PositionHealthState
    {
        /// <summary>A position arrived since the previous tick, or no poll was outstanding.</summary>
        Ok,
        /// <summary>The poll issued on the previous tick produced no position. Transient until the miss limit.</summary>
        Missed,
        /// <summary>The mount is moving and the last position is older than the stale limit. Raised once per episode.</summary>
        Stale,
        /// <summary>Consecutive missed polls reached the limit. Fatal.</summary>
        Fatal
    }

    /// <summary>
    /// Mount-layer view of position freshness. Positions arrive asynchronously from the queue, so a
    /// failed poll is inferred when a poll was issued on the previous tick and no position has arrived since.
    /// </summary>
    internal sealed class PositionFreshnessMonitor
    {
        internal const int DefaultMaxConsecutiveMisses = 3;
        internal const int DefaultStaleLimitMs = 3000;

        private readonly Func<long> _nowMs;
        private readonly int _maxMisses;
        private readonly int _staleLimitMs;
        private long _sequence;
        private long _lastPositionMs;
        private int _misses;
        private bool _pollOutstanding;
        private bool _staleRaised;

        public PositionFreshnessMonitor(Func<long> nowMs, int maxMisses = DefaultMaxConsecutiveMisses, int staleLimitMs = DefaultStaleLimitMs)
        {
            _nowMs = nowMs;
            _maxMisses = maxMisses;
            _staleLimitMs = staleLimitMs;
            Reset();
        }

        /// <summary>Count of positions received. Changes only when a new position is stored.</summary>
        public long Sequence => Interlocked.Read(ref _sequence);

        public int ConsecutiveMisses => Volatile.Read(ref _misses);

        /// <summary>Age in milliseconds of the most recent position.</summary>
        public long AgeMs => _nowMs() - Interlocked.Read(ref _lastPositionMs);

        /// <summary>Restarts monitoring; call when the mount (re)starts.</summary>
        public void Reset()
        {
            Interlocked.Exchange(ref _lastPositionMs, _nowMs());
            Volatile.Write(ref _misses, 0);
            Volatile.Write(ref _pollOutstanding, false);
            Volatile.Write(ref _staleRaised, false);
        }

        /// <summary>Records a newly stored position. Call after the position state has been written.</summary>
        public void RecordPosition()
        {
            Interlocked.Exchange(ref _lastPositionMs, _nowMs());
            Volatile.Write(ref _misses, 0);
            Volatile.Write(ref _pollOutstanding, false);
            Volatile.Write(ref _staleRaised, false);
            Interlocked.Increment(ref _sequence);
        }

        /// <summary>
        /// Evaluates freshness at the start of a tick, before the tick issues its own poll.
        /// </summary>
        /// <param name="moving">True while a slew, axis move or pulse guide is in progress.</param>
        /// <param name="tickPeriodMs">The timer period. The stale limit is never shorter than twice this.</param>
        public PositionHealthState Evaluate(bool moving, int tickPeriodMs)
        {
            var state = PositionHealthState.Ok;

            if (Volatile.Read(ref _pollOutstanding))
            {
                _misses++;
                state = _misses >= _maxMisses && AgeMs >= _staleLimitMs ? PositionHealthState.Fatal : PositionHealthState.Missed;
            }

            Volatile.Write(ref _pollOutstanding, true);

            if (state == PositionHealthState.Fatal) return state;

            var limit = Math.Max(_staleLimitMs, 2 * tickPeriodMs);
            if (moving && !_staleRaised && AgeMs > limit)
            {
                _staleRaised = true;
                return PositionHealthState.Stale;
            }

            return state;
        }
    }

    /// <summary>
    /// Confirms a limit condition only after it has been seen on several distinct positions,
    /// so one bad sample cannot trigger a limit action.
    /// </summary>
    internal sealed class LimitDebouncer
    {
        private readonly int _required;
        private long _lastSequence = -1;
        private int _hits;

        public LimitDebouncer(int required = 2)
        {
            _required = required;
        }

        /// <summary>Clears any accumulated evidence.</summary>
        public void Reset()
        {
            _lastSequence = -1;
            _hits = 0;
        }

        /// <summary>Records an active limit seen at <paramref name="sequence"/>. Repeats of one position count once.</summary>
        /// <returns>True when the limit has been seen on the required number of distinct positions.</returns>
        public bool Confirm(long sequence)
        {
            if (sequence != _lastSequence)
            {
                _lastSequence = sequence;
                _hits++;
            }
            return _hits >= _required;
        }
    }

    /// <summary>Reports true at most once per interval; true on the first call.</summary>
    internal sealed class PeriodicGate
    {
        private readonly Func<long> _nowMs;
        private readonly long _intervalMs;
        private long _lastMs;
        private bool _started;

        public PeriodicGate(Func<long> nowMs, long intervalMs)
        {
            _nowMs = nowMs;
            _intervalMs = intervalMs;
        }

        public bool Due()
        {
            var now = _nowMs();
            if (_started && now - _lastMs < _intervalMs) return false;
            _started = true;
            _lastMs = now;
            return true;
        }

        public void Reset() => _started = false;
    }

    /// <summary>Decides whether an error seen on the timer tick is transient (log and count) or fatal (stop the mount).</summary>
    internal static class MountErrorClassifier
    {
        public static bool IsTransient(Exception ex)
        {
            return ex switch
            {
                TimeoutException => true,
                MountControlException mce => mce.ErrorCode is SkyWatcherErrorCode.ErrNoResponseAxis1
                                                           or SkyWatcherErrorCode.ErrNoResponseAxis2
                                                           or SkyWatcherErrorCode.ErrBadReply,
                _ => false
            };
        }
    }
}
