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

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace GreenSwamp.Alpaca.Server.Localization
{
    /// <summary>
    /// Layout equivalent of <see cref="LocalizedComponentBase"/>: provides <see cref="Loc"/> and keeps
    /// renders and <see cref="InvokeAsync(Action)"/> work on this browser circuit's cultures.
    /// </summary>
    public abstract class LocalizedLayoutComponentBase : LayoutComponentBase
    {
        [Inject]
        private CircuitCulture CircuitCultureService { get; set; } = default!;

        /// <summary>UI text in the current display language.</summary>
        [Inject]
        protected IStringLocalizer<SharedResource> Loc { get; set; } = default!;

        protected override bool ShouldRender()
        {
            CircuitCultureService.Apply();
            return true;
        }

        protected new Task InvokeAsync(Action workItem) => base.InvokeAsync(() =>
        {
            using (CircuitCultureService.Enter())
            {
                workItem();
            }
        });

        protected new Task InvokeAsync(Func<Task> workItem) => base.InvokeAsync(async () =>
        {
            using (CircuitCultureService.Enter())
            {
                await workItem();
            }
        });
    }
}
