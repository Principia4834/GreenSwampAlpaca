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

using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace GreenSwamp.Alpaca.Server.Localization
{
    public static class LocalizerExtensions
    {
        /// <summary>
        /// Localized text that contains trusted markup (for example <c>&lt;strong&gt;</c>) in the resource.
        /// Arguments are HTML-encoded before they are inserted, so device names and other user data are safe.
        /// Pass a <see cref="MarkupString"/> argument to insert markup unencoded. Avoid format specifiers
        /// such as <c>{0:N2}</c> in these resources.
        /// </summary>
        public static MarkupString Html(this IStringLocalizer localizer, string key, params object?[] args)
        {
            var encoded = new object?[args.Length];
            for (var i = 0; i < args.Length; i++)
            {
                encoded[i] = args[i] is MarkupString markup
                    ? markup.Value
                    : WebUtility.HtmlEncode(Convert.ToString(args[i], CultureInfo.CurrentCulture));
            }

            return new MarkupString(localizer[key, encoded!].Value);
        }
    }
}
