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

using GreenSwamp.Alpaca.Shared.Transport;

namespace GreenSwamp.Alpaca.MountControl.Tests;

/// <summary>One scripted reply: data becomes readable DelayMs after the command is written.</summary>
internal readonly record struct ScriptedReply(string Data, int DelayMs = 0);

/// <summary>
/// In-memory ISerialPort for fault-injection tests. A responder script decides, per written command,
/// which replies arrive and when. Only data that has already arrived is affected by DiscardInBuffer,
/// so a late reply survives a discard exactly as it would on a real port.
/// </summary>
internal sealed class FaultInjectingSerialPort : ISerialPort
{
    private readonly object _lock = new();
    private readonly List<(DateTime At, string Data)> _pending = [];
    private readonly List<string> _writes = [];
    private int _readStallMs;

    /// <summary>Returns the replies for a written command (write index from 0, command text including CR).</summary>
    public Func<int, string, IEnumerable<ScriptedReply>> Responder { get; set; } = (_, _) => [];

    /// <summary>When set, Write throws the returned exception (null means no fault).</summary>
    public Func<int, string, Exception?>? WriteFault { get; set; }

    public int ReadTimeout { get; set; } = 50;
    public bool IsOpen { get; set; } = true;

    public IReadOnlyList<string> Writes
    {
        get { lock (_lock) return _writes.ToList(); }
    }

    public void ClearWrites()
    {
        lock (_lock) _writes.Clear();
    }

    /// <summary>Blocks the next ReadExisting call for the given time to simulate a host stall.</summary>
    public void StallNextRead(int milliseconds) => Interlocked.Exchange(ref _readStallMs, milliseconds);

    public void Open() => IsOpen = true;

    public void Write(string data)
    {
        int index;
        lock (_lock)
        {
            index = _writes.Count;
            _writes.Add(data);
        }

        var fault = WriteFault?.Invoke(index, data);
        if (fault != null) throw fault;

        var now = DateTime.UtcNow;
        lock (_lock)
        {
            foreach (var reply in Responder(index, data))
            {
                _pending.Add((now.AddMilliseconds(reply.DelayMs), reply.Data));
            }
        }
    }

    public string ReadExisting()
    {
        var stall = Interlocked.Exchange(ref _readStallMs, 0);
        if (stall > 0) Thread.Sleep(stall);

        lock (_lock)
        {
            var now = DateTime.UtcNow;
            var ready = _pending.Where(p => p.At <= now).OrderBy(p => p.At).ToList();
            _pending.RemoveAll(p => p.At <= now);
            return string.Concat(ready.Select(p => p.Data));
        }
    }

    public void DiscardInBuffer()
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            _pending.RemoveAll(p => p.At <= now);
        }
    }

    public void DiscardOutBuffer()
    {
    }

    public void Dispose()
    {
    }
}
