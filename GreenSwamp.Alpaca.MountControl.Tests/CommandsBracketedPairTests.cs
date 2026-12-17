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
/// Basic command set (:j) bracketed pair (plan Phase 3b): axis 1 then axis 2 under one lock hold,
/// restarted from axis 1 on any retry, resync or long span.
/// </summary>
public class CommandsBracketedPairTests
{
    private const string J1 = "=000080\r";   // 0x800000 -> 0 steps
    private const string J2 = "=010080\r";   // 0x800001 -> 1 step

    private static (Commands Commands, FaultInjectingSerialPort Port) CreateBasic(
        Func<int, string, IEnumerable<ScriptedReply>> responder, int readTimeout = 50)
    {
        var port = new FaultInjectingSerialPort { ReadTimeout = readTimeout, Responder = responder };
        var commands = new Commands();
        commands.Initialize(port);
        Assert.Equal(Commands.PositionSource.Basic, commands.EffectivePositionSource);
        return (commands, port);
    }

    private static IEnumerable<ScriptedReply> Reply(string written, int j2DelayMs = 2)
    {
        if (written.StartsWith(":j1")) return [new ScriptedReply(J1, 2)];
        if (written.StartsWith(":j2")) return [new ScriptedReply(J2, j2DelayMs)];
        return [];
    }

    [Fact]
    public void Pair_IsAxis1ThenAxis2_OneTransactionEach()
    {
        var (commands, port) = CreateBasic((_, w) => Reply(w));

        var status = commands.TryGetSteps(out var s1, out var s2);

        Assert.Equal(Commands.TransactionStatus.Ok, status);
        Assert.Equal(0, s1);
        Assert.Equal(1, s2);
        Assert.Equal(2, port.Writes.Count);
        Assert.StartsWith(":j1", port.Writes[0]);
        Assert.StartsWith(":j2", port.Writes[1]);
    }

    [Fact]
    public void RetryOfAxis2_RestartsThePairFromAxis1()
    {
        var j2Count = 0;
        var (commands, port) = CreateBasic((_, w) =>
            w.StartsWith(":j2") && j2Count++ == 0 ? [] : Reply(w));

        var positions = commands.GetAxisPositionsNaN();

        Assert.False(double.IsNaN(positions[0]) || double.IsNaN(positions[1]));
        Assert.Equal([":j1", ":j2", ":j1", ":j2"], port.Writes.Select(w => w[..3]).ToArray());
    }

    [Fact]
    public void LongSpan_IsReadAgainOnce_AndPersistentGapIsATypedFailure()
    {
        var j2Count = 0;
        var (commands, port) = CreateBasic((_, w) =>
            Reply(w, w.StartsWith(":j2") && j2Count++ == 0 ? 300 : 2), 500);

        var positions = commands.GetAxisPositionsNaN();

        Assert.False(double.IsNaN(positions[0]) || double.IsNaN(positions[1]));
        Assert.Equal([":j1", ":j2", ":j1", ":j2"], port.Writes.Select(w => w[..3]).ToArray());

        var (slow, _) = CreateBasic((_, w) => Reply(w, 300), 500);
        var status = slow.TryGetSteps(out var s1, out var s2);

        Assert.Equal(Commands.TransactionStatus.PairGap, status);
        Assert.True(double.IsNaN(s1) && double.IsNaN(s2));
    }

    [Fact]
    public void ExtraDataAfterAxis1Reply_NeverBecomesAPair()
    {
        // axis 1 reply followed by a stray frame: the inquiry is discarded and resent, so the pair is not built from the stray value
        var j1Count = 0;
        var (commands, port) = CreateBasic((_, w) =>
            w.StartsWith(":j1") && j1Count++ == 0
                ? [new ScriptedReply(J1, 2), new ScriptedReply("=FFFFFF\r", 3)]
                : Reply(w));

        var positions = commands.GetAxisPositionsNaN();

        Assert.False(double.IsNaN(positions[0]) || double.IsNaN(positions[1]));
        Assert.StartsWith(":j1", port.Writes[0]);
        Assert.Equal(1, port.Writes.Count(w => w.StartsWith(":j2")));
    }
}
