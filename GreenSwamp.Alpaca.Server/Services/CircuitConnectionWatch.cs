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

using Microsoft.AspNetCore.Components.Server.Circuits;

namespace GreenSwamp.Alpaca.Server.Services
{
    /// <summary>
    /// Per-circuit connection monitor. Views that command motion subscribe to <see cref="Lost"/>
    /// so anything they hold is released as soon as their browser connection drops.
    /// </summary>
    public sealed class CircuitConnectionWatch : CircuitHandler
    {
        public event Action? Lost;

        public override Task OnConnectionDownAsync(Circuit circuit, CancellationToken cancellationToken)
        {
            Lost?.Invoke();
            return Task.CompletedTask;
        }
    }
}
