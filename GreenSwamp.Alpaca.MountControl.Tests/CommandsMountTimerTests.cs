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

using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.SkyWatcher;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>
/// Mount timer checks on the :X10F reply (plan Phase 5): T2 strictly newer, T5 clock reset, T1 fits the host interval.
/// </summary>
public class CommandsMountTimerTests
{
    private static (Commands Commands, FaultInjectingSerialPort Port, Func<long, long> SetTimer) Create()
    {
        var port = new FaultInjectingSerialPort { ReadTimeout = 50 };
        var commands = new Commands();
        commands.Initialize(port);
        commands.AllowAdvancedCommandSet = true;
        port.Responder = (_, written) => written.StartsWith(":e1") ? [new ScriptedReply("=032723\r", 2)] : [];
        commands.GetAxisVersion(Axis.Axis1);
        Assert.True(commands.SupportAdvancedCommandSet);
        port.ClearWrites();

        var timer = 0L;
        port.Responder = (_, _) => [new ScriptedReply($"=0000100000001000{timer:X16}\r", 2)];
        return (commands, port, t => timer = t);
    }

    private static Commands.TransactionStatus Read(Commands commands, out long timerUs) =>
        commands.TryGetSteps(out _, out _, out timerUs);

    [Fact]
    public void TimerIsDecodedAsMicroseconds()
    {
        var (commands, _, setTimer) = Create();
        setTimer(123_456_789);

        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out var timerUs));
        Assert.Equal(123_456_789, timerUs);
    }

    [Fact]
    public void ForwardTimerMatchingTheHostInterval_IsAccepted()
    {
        var (commands, _, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        Thread.Sleep(100);
        setTimer(1_100_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));
    }

    [Theory]
    [InlineData(1_000_000)]   // equal: not strictly newer
    [InlineData(900_000)]     // small step back
    public void TimerNotNewer_IsRejected(long second)
    {
        var (commands, _, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        Thread.Sleep(50);
        setTimer(second);
        Assert.Equal(Commands.TransactionStatus.TimerReject, Read(commands, out _));
    }

    [Fact]
    public void TimerAdvanceLongerThanTheHostInterval_IsRejected()
    {
        var (commands, _, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        Thread.Sleep(50);
        setTimer(6_000_000);   // 5 s of mount time in about 50 ms of host time
        Assert.Equal(Commands.TransactionStatus.TimerReject, Read(commands, out _));
    }

    [Fact]
    public void LargeStepBack_IsAClockResetAndRebaselines()
    {
        var (commands, _, setTimer) = Create();
        setTimer(500_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        setTimer(2_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        Thread.Sleep(100);
        setTimer(102_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));
    }

    [Fact]
    public void ThreeConsecutiveRejects_ReplaceTheBaseline()
    {
        var (commands, _, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        setTimer(40_000_000);   // forward jump that fits no host interval
        Assert.Equal(Commands.TransactionStatus.TimerReject, Read(commands, out _));
        Assert.Equal(Commands.TransactionStatus.TimerReject, Read(commands, out _));
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        Thread.Sleep(100);
        setTimer(40_100_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));
    }

    [Fact]
    public void TimerRejects_NeverStepDownThePositionSource()
    {
        var (commands, _, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        for (var i = 0; i < 2; i++)
        {
            setTimer(1_000_000);
            Assert.Equal(Commands.TransactionStatus.TimerReject, Read(commands, out _));
        }

        Assert.Equal(Commands.PositionSource.Atomic, commands.EffectivePositionSource);
    }

    [Fact]
    public void RetryingRead_RecoversFromOneRejectedTimer()
    {
        var (commands, port, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        var calls = 0;
        port.Responder = (_, _) =>
        {
            var timer = calls++ == 0 ? 1_000_000 : 1_000_000 + 60_000;
            return [new ScriptedReply($"=0000100000001000{timer:X16}\r", 2)];
        };

        Thread.Sleep(50);
        Assert.Equal(4096, commands.GetAxisPositionCounter(Axis.Axis1, raw: true));
        Assert.Equal(2, calls);
    }

    [Fact]
    public void HostWindow_StartsAtTheSuccessfulWrite_NotBeforeAnEarlierSilentAttempt()
    {
        var (commands, port, setTimer) = Create();
        setTimer(1_000_000);
        Assert.Equal(Commands.TransactionStatus.Ok, Read(commands, out _));

        // the first attempt is lost; the late attempt answers with a timer only 1 ms on, which cannot fit the host time
        // that passed before that attempt was written
        var calls = 0;
        port.Responder = (_, _) => calls++ == 0 ? [] : [new ScriptedReply($"=0000100000001000{1_001_000:X16}\r", 2)];

        var positions = commands.GetAxisPositionsNaN();

        Assert.True(double.IsNaN(positions[0]));
    }

    [Theory]
    [InlineData(100, 1.0, true)]            // 100 steps in 1 s: tracking and small slews
    [InlineData(1_000_000, 1.0, true)]      // about 16 deg of 360 in 1 s is within the 15 deg/s limit plus margin
    [InlineData(10_000_000, 1.0, false)]    // a whole revolution in 1 s is corruption
    [InlineData(-10_000_000, 1.0, false)]
    [InlineData(10_000_000, 30.0, true)]    // the same change over 30 s is a normal slew
    public void StepChange_IsJudgedAgainstTheMountTimerInterval(double change, double seconds, bool expected)
    {
        Assert.Equal(expected, SkyWatcher.IsStepChangePlausible(change, 36_000_000, seconds));
    }

    [Fact]
    public void StepChange_WithUnknownResolution_IsNotJudged()
    {
        Assert.True(SkyWatcher.IsStepChangePlausible(1e9, 0, 1.0));
    }
}
