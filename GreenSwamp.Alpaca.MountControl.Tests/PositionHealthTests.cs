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

using GreenSwamp.Alpaca.Mount.SkyWatcher;
using SkyWatcherErrorCode = GreenSwamp.Alpaca.Mount.SkyWatcher.ErrorCode;

namespace GreenSwamp.Alpaca.MountControl.Tests;

public class PositionHealthTests
{
    private long _now;

    private PositionFreshnessMonitor NewMonitor() => new(() => _now);

    [Fact]
    public void PositionEveryTick_StaysOk()
    {
        var m = NewMonitor();
        for (var i = 0; i < 10; i++)
        {
            _now += 2000;
            Assert.Equal(PositionHealthState.Ok, m.Evaluate(true, 2000));
            m.RecordPosition();
        }
    }

    [Fact]
    public void SingleMissedPoll_IsNotFatalAndRecovers()
    {
        var m = NewMonitor();
        Assert.Equal(PositionHealthState.Ok, m.Evaluate(false, 2000));
        _now += 2000;
        Assert.Equal(PositionHealthState.Missed, m.Evaluate(false, 2000));
        m.RecordPosition();
        _now += 2000;
        Assert.Equal(PositionHealthState.Ok, m.Evaluate(false, 2000));
        Assert.Equal(0, m.ConsecutiveMisses);
    }

    [Fact]
    public void ConsecutiveMisses_BecomeFatalAtLimit()
    {
        var m = NewMonitor();
        m.Evaluate(false, 2000);
        _now += 2000;
        Assert.Equal(PositionHealthState.Missed, m.Evaluate(false, 2000));
        _now += 2000;
        Assert.Equal(PositionHealthState.Missed, m.Evaluate(false, 2000));
        _now += 2000;
        Assert.Equal(PositionHealthState.Fatal, m.Evaluate(false, 2000));
    }

    [Fact]
    public void Misses_NotFatalWhilePositionIsYoung()
    {
        var m = NewMonitor();
        m.Evaluate(false, 100);
        for (var i = 0; i < 5; i++)
        {
            _now += 100;
            Assert.NotEqual(PositionHealthState.Fatal, m.Evaluate(false, 100));
        }
    }

    [Fact]
    public void StalePositionWhileMoving_RaisedOncePerEpisode()
    {
        var m = new PositionFreshnessMonitor(() => _now, maxMisses: 100);
        m.Evaluate(true, 500);
        _now += 3500;
        Assert.Equal(PositionHealthState.Stale, m.Evaluate(true, 500));
        _now += 500;
        Assert.Equal(PositionHealthState.Missed, m.Evaluate(true, 500));
        m.RecordPosition();
        _now += 3500;
        Assert.Equal(PositionHealthState.Stale, m.Evaluate(true, 500));
    }

    [Fact]
    public void StalePositionWhileNotMoving_IsNotStale()
    {
        var m = new PositionFreshnessMonitor(() => _now, maxMisses: 100);
        m.Evaluate(false, 500);
        _now += 10000;
        Assert.NotEqual(PositionHealthState.Stale, m.Evaluate(false, 500));
    }

    [Fact]
    public void StaleLimit_ScalesWithSlowTimer()
    {
        var m = new PositionFreshnessMonitor(() => _now, maxMisses: 100);
        m.Evaluate(true, 2000);
        _now += 3500; // above 3 s but below 2 x 2000 ms
        Assert.NotEqual(PositionHealthState.Stale, m.Evaluate(true, 2000));
    }

    [Fact]
    public void Sequence_ChangesOnlyOnNewPosition()
    {
        var m = NewMonitor();
        var s0 = m.Sequence;
        m.Evaluate(false, 2000);
        Assert.Equal(s0, m.Sequence);
        m.RecordPosition();
        Assert.Equal(s0 + 1, m.Sequence);
    }

    [Fact]
    public void LimitDebouncer_RequiresTwoDistinctPositions()
    {
        var d = new LimitDebouncer();
        Assert.False(d.Confirm(5));
        Assert.False(d.Confirm(5)); // same position repeated
        Assert.True(d.Confirm(6));
    }

    [Fact]
    public void LimitDebouncer_ResetClearsEvidence()
    {
        var d = new LimitDebouncer();
        d.Confirm(1);
        d.Reset();
        Assert.False(d.Confirm(2));
        Assert.True(d.Confirm(3));
    }

    [Fact]
    public void PeriodicGate_DueFirstThenEveryInterval()
    {
        var g = new PeriodicGate(() => _now, 5000);
        Assert.True(g.Due());
        _now += 4999;
        Assert.False(g.Due());
        _now += 1;
        Assert.True(g.Due());
        g.Reset();
        Assert.True(g.Due());
    }

    [Theory]
    [InlineData(SkyWatcherErrorCode.ErrNoResponseAxis1, true)]
    [InlineData(SkyWatcherErrorCode.ErrNoResponseAxis2, true)]
    [InlineData(SkyWatcherErrorCode.ErrBadReply, true)]
    [InlineData(SkyWatcherErrorCode.ErrCommandRejected, false)]
    [InlineData(SkyWatcherErrorCode.ErrTooManyRetries, false)]
    [InlineData(SkyWatcherErrorCode.ErrNotConnected, false)]
    public void Classifier_MountControlException(SkyWatcherErrorCode code, bool transient)
    {
        Assert.Equal(transient, MountErrorClassifier.IsTransient(new MountControlException(code)));
    }

    [Fact]
    public void Classifier_TimeoutTransient_OthersFatal()
    {
        Assert.True(MountErrorClassifier.IsTransient(new TimeoutException()));
        Assert.False(MountErrorClassifier.IsTransient(new IOException()));
        Assert.False(MountErrorClassifier.IsTransient(new InvalidOperationException()));
    }

    [Fact]
    public void LowVoltageEventArgs_CarriesState()
    {
        Assert.True(new LowVoltageEventArgs(true).State);
        Assert.False(new LowVoltageEventArgs(false).State);
    }
}
