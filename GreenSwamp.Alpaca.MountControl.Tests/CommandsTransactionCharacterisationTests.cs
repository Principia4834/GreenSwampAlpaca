using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.SkyWatcher;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>
/// Phase 0 seed tests. These document the CURRENT Commands transaction behaviour
/// (see docs\SerialTransaction-PositionReads-ImplementationPlan.md). Later phases change
/// the behaviour and flip the assertions marked "current".
/// </summary>
public class CommandsTransactionCharacterisationTests
{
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
    public void SilentPort_Current_ResendsMotionCommand11TimesThenStopsBothAxes()
    {
        var (commands, port) = Create((_, _) => []);

        Assert.Throws<MountControlException>(() => commands.StartMotion(Axis.Axis1));

        // current: a non-inquiry command is resent on every empty reply, then K is sent to both axes
        Assert.Equal(11, port.Writes.Count(w => w.StartsWith(":J1")));
        Assert.Contains(port.Writes, w => w.StartsWith(":K1"));
        Assert.Contains(port.Writes, w => w.StartsWith(":K2"));
    }

    [Fact]
    public void LateReply_Current_IsAcceptedAsReplyToTheNextAttempt()
    {
        // The first reply arrives after the 50 ms read timeout, so attempt 2 has already started.
        var (commands, port) = Create((index, _) => index == 0 ? [new ScriptedReply("=\r", 80)] : []);

        commands.StartMotion(Axis.Axis1);

        // current: the transaction succeeds on attempt 2 using the late reply from attempt 1
        Assert.Equal(2, port.Writes.Count);
    }
}
