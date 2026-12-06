using GreenSwamp.Alpaca.Mount.Commands;
using GreenSwamp.Alpaca.Mount.SkyWatcher;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>
/// Device-layer status check after a lost reply (plan Phase 2, item 7).
/// Basic-set :f reply (3 digits, as seen on a real mount) "=001" is full stop and initialised; "=011" is running.
/// </summary>
public class SkyWatcherStatusCheckTests
{
    private const string FullStop = "=001\r";
    private const string Running = "=011\r";

    private static (SkyWatcher Sky, FaultInjectingSerialPort Port) Create(string statusReply)
    {
        var port = new FaultInjectingSerialPort
        {
            ReadTimeout = 50,
            Responder = (_, written) =>
            {
                if (written.StartsWith(":f")) { return [new ScriptedReply(statusReply, 2)]; }
                if (written.StartsWith(":j")) { return [new ScriptedReply("=123456\r", 2)]; }
                return []; // K, J and the rest never reply
            }
        };
        var sky = new SkyWatcher();
        sky.Initialize(port);
        return (sky, port);
    }

    [Fact]
    public void Stop_ReplyLostButAxisStopped_IsAcceptedWithoutResend()
    {
        var (sky, port) = Create(FullStop);

        sky.AxisStop(Axis.Axis1);

        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":f1")));
        Assert.DoesNotContain(port.Writes, w => w.StartsWith(":K2"));
    }

    [Fact]
    public void StartMotion_ReplyLostButAxisRunning_IsAcceptedWithoutResend()
    {
        var (sky, port) = Create(Running);

        sky.StartMotion(Axis.Axis1);

        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":J1")));
        Assert.DoesNotContain(port.Writes, w => w.StartsWith(":K"));
    }

    [Fact]
    public void StartMotion_ReplyLostAndAxisStopped_ResendsOnceThenFails()
    {
        var (sky, port) = Create(FullStop);

        Assert.Throws<MountControlException>(() => sky.StartMotion(Axis.Axis1));

        Assert.Equal(2, port.Writes.Count(w => w.StartsWith(":J1")));
        Assert.DoesNotContain(port.Writes, w => w.StartsWith(":K"));
    }
}
