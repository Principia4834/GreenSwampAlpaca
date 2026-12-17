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
/// Advanced command set position reads (plan Phase 3): one :X10F per sample, shape checks, probe and step-down ladder.
/// The :X10F reply is = + 8 hex axis 1 + 8 hex axis 2 + 16 hex timer.
/// </summary>
public class CommandsAtomicPositionTests
{
    private const string GoodX0F = "=00001000FFFFF0000000000000000000\r";   // 4096 and -4096

    private static (Commands Commands, FaultInjectingSerialPort Port) CreateAdvanced(
        Func<int, string, IEnumerable<ScriptedReply>> responder)
    {
        var port = new FaultInjectingSerialPort { ReadTimeout = 50 };
        var commands = new Commands();
        commands.Initialize(port);
        commands.AllowAdvancedCommandSet = true;

        // :e1 reply 3.27 selects the advanced set; then the test responder takes over
        port.Responder = (_, written) => written.StartsWith(":e1") ? [new ScriptedReply("=032723\r", 2)] : [];
        commands.GetAxisVersion(Axis.Axis1);
        Assert.True(commands.SupportAdvancedCommandSet);

        port.ClearWrites();
        port.Responder = responder;
        return (commands, port);
    }

    [Fact]
    public void Sample_IsOneX10FTransactionForBothAxes()
    {
        var (commands, port) = CreateAdvanced((_, _) => [new ScriptedReply(GoodX0F, 2)]);

        var status = commands.TryGetSteps(out var s1, out var s2);

        Assert.Equal(Commands.TransactionStatus.Ok, status);
        Assert.Equal(4096, s1);
        Assert.Equal(-4096, s2);
        Assert.Single(port.Writes);
        Assert.StartsWith(":X10F", port.Writes[0]);
    }

    [Fact]
    public void DegreesSampleAndPositionCounter_UseOneTransactionEach()
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();   // a real mount clock never repeats a reading
        var (commands, port) = CreateAdvanced((_, _) =>
            [new ScriptedReply($"=00001000FFFFF000{clock.ElapsedTicks * 1_000_000 / System.Diagnostics.Stopwatch.Frequency + 1:X16}\r", 2)]);

        var positions = commands.GetAxisPositionsNaN();
        Assert.False(double.IsNaN(positions[0]) || double.IsNaN(positions[1]));
        Assert.Single(port.Writes);

        Assert.Equal(-4096, commands.GetAxisPositionCounter(Axis.Axis2, raw: true));
        Assert.Equal(2, port.Writes.Count);
        Assert.All(port.Writes, w => Assert.StartsWith(":X10F", w));
    }

    [Theory]
    [InlineData("=123456\r")]                        // a :j reply arriving for :X10F
    [InlineData("=00001000\r")]                      // an :X10003 reply arriving for :X10F
    [InlineData("=00001000FFFFF000000000000000\r")]  // truncated
    public void WrongShapeReply_IsNeverAcceptedAsAPosition(string reply)
    {
        var (commands, _) = CreateAdvanced((_, _) => [new ScriptedReply(reply, 2)]);

        var status = commands.TryGetSteps(out var s1, out var s2);

        Assert.Equal(Commands.TransactionStatus.BadShape, status);
        Assert.True(double.IsNaN(s1) && double.IsNaN(s2));
    }

    [Fact]
    public void Probe_ValidReplyKeepsAtomic_RejectedReplyStepsDownToSingleAxis()
    {
        var (good, _) = CreateAdvanced((_, _) => [new ScriptedReply(GoodX0F, 2)]);
        good.ProbePositionSource();
        Assert.Equal(Commands.PositionSource.Atomic, good.EffectivePositionSource);

        var (rejecting, _) = CreateAdvanced((_, _) => [new ScriptedReply("!0\r", 2)]);
        rejecting.ProbePositionSource();
        Assert.Equal(Commands.PositionSource.SingleAxis, rejecting.EffectivePositionSource);

        var (silent, _) = CreateAdvanced((_, _) => []);
        silent.ProbePositionSource();
        Assert.Equal(Commands.PositionSource.Atomic, silent.EffectivePositionSource);
    }

    [Fact]
    public void ThreeRejectedSamples_StepAtomicToSingleAxisThenToBasic()
    {
        var (commands, port) = CreateAdvanced((_, _) => [new ScriptedReply("!0\r", 2)]);

        for (var i = 0; i < 3; i++) { commands.TryGetSteps(out _, out _); }
        Assert.Equal(Commands.PositionSource.SingleAxis, commands.EffectivePositionSource);

        port.ClearWrites();
        commands.TryGetSteps(out _, out _);
        Assert.StartsWith(":X10003", port.Writes[0]);

        for (var i = 0; i < 2; i++) { commands.TryGetSteps(out _, out _); }
        Assert.Equal(Commands.PositionSource.Basic, commands.EffectivePositionSource);

        port.ClearWrites();
        commands.TryGetSteps(out _, out _);
        Assert.StartsWith(":j1", port.Writes[0]);
    }

    [Fact]
    public void Timeouts_DoNotStepTheSourceDown()
    {
        var (commands, _) = CreateAdvanced((_, _) => []);

        for (var i = 0; i < 5; i++) { commands.TryGetSteps(out _, out _); }

        Assert.Equal(Commands.PositionSource.Atomic, commands.EffectivePositionSource);
    }
}
