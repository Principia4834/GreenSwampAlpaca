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
using SkyErrorCode = GreenSwamp.Alpaca.Mount.SkyWatcher.ErrorCode;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>
/// Transaction-layer tests for Commands using the fault-injecting serial port
/// (docs\SerialTransaction-PositionReads-ImplementationPlan.md, Phase 1).
/// Position :j replies are little-endian: "=123456" is 0x563412, minus the 0x800000 offset.
/// </summary>
public class CommandsTransactionTests
{
    private const double J123456 = 0x563412 - 0x800000;

    private static (Commands Commands, FaultInjectingSerialPort Port) Create(
        Func<int, string, IEnumerable<ScriptedReply>> responder)
    {
        var port = new FaultInjectingSerialPort { ReadTimeout = 50, Responder = responder };
        var commands = new Commands();
        commands.Initialize(port);
        return (commands, port);
    }

    [Fact]
    public void NormalReply_IsOneWriteOneTransaction()
    {
        var (commands, port) = Create((_, _) => [new ScriptedReply("=\r", 2)]);

        commands.StartMotion(Axis.Axis1);

        Assert.Single(port.Writes);
        Assert.StartsWith(":J1", port.Writes[0]);
    }

    [Fact]
    public void SilentPort_MotionCommandIsSentOnceAndNoStopIsSent()
    {
        var (commands, port) = Create((_, _) => []);

        var ex = Assert.Throws<MountControlException>(() => commands.StartMotion(Axis.Axis1));

        Assert.Equal(SkyErrorCode.ErrNoResponseAxis1, ex.ErrorCode);
        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":J1")));
        Assert.DoesNotContain(port.Writes, w => w.StartsWith(":K"));
    }

    [Fact]
    public void RejectedNotStopped_DoesNotSendStopOrWait()
    {
        var (commands, port) = Create((_, _) => [new ScriptedReply("!2\r", 2)]);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var ex = Assert.Throws<MountControlException>(() => commands.SetMotionMode(Axis.Axis1, 1, 0, false));
        sw.Stop();

        Assert.Equal(SkyErrorCode.ErrCommandRejected, ex.ErrorCode);

        Assert.DoesNotContain(port.Writes, w => w.StartsWith(":K"));
        Assert.True(sw.ElapsedMilliseconds < 400, $"took {sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void DroppedStatusReply_ThrowsNoResponseAndDoesNotStop()
    {
        var (commands, port) = Create((_, _) => []);

        var ex = Assert.Throws<MountControlException>(() => commands.GetAxisStatus(Axis.Axis2));

        Assert.Equal(SkyErrorCode.ErrNoResponseAxis2, ex.ErrorCode);
        Assert.DoesNotContain(port.Writes, w => w.StartsWith(":K"));
    }

    [Fact]
    public void PositionCounter_BasicSet_ThrowsNoResponseInsteadOfParsingNull()
    {
        var (commands, _) = Create((_, _) => []);

        var ex = Assert.Throws<MountControlException>(() => commands.GetAxisPositionCounter(Axis.Axis1));

        Assert.Equal(SkyErrorCode.ErrNoResponseAxis1, ex.ErrorCode);
    }

    [Fact]
    public void TryGetAxisSteps_ReportsTimeoutAndSuccess()
    {
        var (silent, _) = Create((_, _) => []);
        Assert.Equal(Commands.TransactionStatus.Timeout, silent.TryGetAxisSteps(Axis.Axis1, out var none));
        Assert.True(double.IsNaN(none));

        var (ok, _) = Create((_, _) => [new ScriptedReply("=123456\r", 2)]);
        Assert.Equal(Commands.TransactionStatus.Ok, ok.TryGetAxisSteps(Axis.Axis1, out var steps));
        Assert.Equal(J123456, steps);
    }

    [Fact]
    public void SilentPort_InquiryIsResent5TimesThenReturnsNaN()
    {
        var (commands, port) = Create((_, _) => []);

        var result = commands.Get_j(Axis.Axis1);

        Assert.True(double.IsNaN(result));
        Assert.Equal(5, port.Writes.Count(w => w.StartsWith(":j1")));
    }

    [Fact]
    public void LateReply_IsDrainedAndNotReturnedForTheNextAttempt()
    {
        // the first reply arrives after the 50 ms read timeout; the resend gets its own reply
        var (commands, port) = Create((index, _) => index switch
        {
            0 => [new ScriptedReply("=800000\r", 80)],
            _ => [new ScriptedReply("=123456\r", 2)],
        });

        var result = commands.Get_j(Axis.Axis1);

        Assert.Equal(J123456, result);
        Assert.Equal(2, port.Writes.Count);
    }

    [Fact]
    public void ExtraDataAfterReply_InquiryIsDiscardedAndResent()
    {
        var (commands, port) = Create((index, _) => index switch
        {
            0 => [new ScriptedReply("=800000\r", 2), new ScriptedReply("=111111\r", 2)],
            _ => [new ScriptedReply("=123456\r", 2)],
        });

        var result = commands.Get_j(Axis.Axis1);

        Assert.Equal(J123456, result);
        Assert.Equal(2, port.Writes.Count);
    }

    [Fact]
    public void ExtraDataAfterFault_IsWatchedForAndInquiryIsResent()
    {
        // the first attempt times out, so the line is suspect and the reply is watched for a stray frame that follows it
        var (commands, port) = Create((index, _) => index switch
        {
            0 => [],
            1 => [new ScriptedReply("=800000\r", 2), new ScriptedReply("=111111\r", 4)],
            _ => [new ScriptedReply("=123456\r", 2)],
        });

        var result = commands.Get_j(Axis.Axis1);

        Assert.Equal(J123456, result);
        Assert.Equal(3, port.Writes.Count);
    }

    [Fact]
    public void CleanLine_LateStrayFrame_IsNotWaitedForButNeverTakenAsTheNextReply()
    {
        // no fault and not a pair: the reply is accepted without waiting, and the next send finds and drains the stray frame
        var (commands, port) = Create((index, _) => index switch
        {
            0 => [new ScriptedReply("=123456\r", 2), new ScriptedReply("=111111\r", 6)],
            _ => [new ScriptedReply("=123456\r", 2)],
        });

        var first = commands.Get_j(Axis.Axis1);
        Thread.Sleep(30);
        var second = commands.Get_j(Axis.Axis1);

        Assert.Equal(J123456, first);
        Assert.Equal(J123456, second);
        Assert.Equal(2, port.Writes.Count);
    }

    [Fact]
    public void ReplyWait_ReturnsWithinOneTimerTick()
    {
        // Thread.Sleep(1) can sleep a whole 15.6 ms Windows tick; the reply wait spins first, so a 2 ms reply is not quantised
        var (commands, _) = Create((_, _) => [new ScriptedReply("=123456\r", 2)]);
        commands.Get_j(Axis.Axis1);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 20; i++) { commands.Get_j(Axis.Axis1); }
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds / 20.0 < 12, $"average {sw.ElapsedMilliseconds / 20.0:F1} ms per transaction");
    }

    [Fact]
    public void WrongShapeReply_IsNotAcceptedAsPosition()
    {
        var (commands, port) = Create((index, _) => index switch
        {
            0 => [new ScriptedReply("=1234\r", 2)],
            _ => [new ScriptedReply("=123456\r", 2)],
        });

        var result = commands.Get_j(Axis.Axis1);

        Assert.Equal(J123456, result);
        Assert.Equal(2, port.Writes.Count);
    }

    [Fact]
    public void SetCommand_WithUnexpectedReplyDigits_IsAcceptedAndSentOnce()
    {
        var (commands, port) = Create((_, _) => [new ScriptedReply("=0000\r", 2)]);

        commands.StartMotion(Axis.Axis1);

        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":J1")));
    }

    [Fact]
    public void StatusInquiry_WithSixDigitReply_IsNotAccepted_AndThreeDigitReplyIs()
    {
        var (commands, port) = Create((index, _) => index switch
        {
            0 => [new ScriptedReply("=000000\r", 2)],
            _ => [new ScriptedReply("=601\r", 2)],
        });

        var status = commands.GetAxisStatus(Axis.Axis1);

        Assert.True(status.FullStop);
        Assert.Equal(2, port.Writes.Count);
    }

    [Fact]
    public void RejectedReply_EndsTheTransactionWithoutResend()
    {
        var (commands, port) = Create((_, _) => [new ScriptedReply("!4\r", 2)]);

        Assert.Throws<MountControlException>(() => commands.StartMotion(Axis.Axis1));
        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":J1")));

        var (commands2, port2) = Create((_, _) => [new ScriptedReply("!0\r", 2)]);
        Assert.True(double.IsNaN(commands2.Get_j(Axis.Axis1)));
        Assert.Single(port2.Writes);
    }

    [Fact]
    public void PositionPoll_UsesOneAttempt()
    {
        var (commands, port) = Create((_, _) => []);

        var result = commands.GetAxisStepsNaN(Axis.Axis1);

        Assert.True(double.IsNaN(result));
        Assert.Single(port.Writes);
    }

    [Theory]
    [InlineData('j', null, true)]
    [InlineData('X', "0003", true)]
    [InlineData('X', "0F00000000", true)]
    [InlineData('f', null, true)]
    [InlineData('J', null, false)]
    [InlineData('G', "30", false)]
    [InlineData('X', "0504", false)]
    [InlineData('K', null, false)]
    public void IsInquiry_ClassifiesCommands(char command, string? data, bool expected)
    {
        Assert.Equal(expected, Commands.IsInquiry(command, data));
    }
}
