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

using System.Collections.Concurrent;

namespace GreenSwamp.Alpaca.Server.Services;

/// <summary>
/// Tracks active device view sessions across multiple browser tabs. Each tab has a unique session ID, and this registry maps those IDs to the device number being viewed and the last time the view was active. It allows for determining which devices are currently being viewed and cleaning up stale entries after a specified duration.
/// </summary>
public sealed class ActiveDeviceViewRegistry
{
    private sealed record ViewEntry(int DeviceNumber, DateTime LastSeenUtc);

    // key: per-browser-tab view session id
    private readonly ConcurrentDictionary<string, ViewEntry> _views = new();

    public void Touch(string viewSessionId, int deviceNumber)
        => _views[viewSessionId] = new ViewEntry(deviceNumber, DateTime.UtcNow);

    public void Remove(string viewSessionId)
        => _views.TryRemove(viewSessionId, out _);

    public IReadOnlyList<int> GetActiveDeviceNumbers(TimeSpan staleAfter)
    {
        var cutoff = DateTime.UtcNow - staleAfter;

        foreach (var kvp in _views)
        {
            if (kvp.Value.LastSeenUtc < cutoff)
                _views.TryRemove(kvp.Key, out _);
        }

        return [.. _views.Values
            .Select(v => v.DeviceNumber)
            .Distinct()];
    }
}