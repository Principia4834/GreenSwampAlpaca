using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.SkyWatcher;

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
    public void SilentPort_MotionCommandIsSentOnceThenStopsBothAxes()
    {
        var (commands, port) = Create((_, _) => []);

        Assert.Throws<MountControlException>(() => commands.StartMotion(Axis.Axis1));

        // the K to both axes is the Phase 2 item; the resend of a motion command is gone
        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":J1")));
        Assert.Contains(port.Writes, w => w.StartsWith(":K1"));
        Assert.Contains(port.Writes, w => w.StartsWith(":K2"));
    }

    [Fact]
    public void SilentPort_InquiryIsResent11TimesThenReturnsNaN()
    {
        var (commands, port) = Create((_, _) => []);

        var result = commands.Get_j(Axis.Axis1);

        Assert.True(double.IsNaN(result));
        Assert.Equal(11, port.Writes.Count(w => w.StartsWith(":j1")));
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
