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
