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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System;
using System.Net.Http.Headers;
using System.Text;

namespace ASCOM.Alpaca
{
    public class AuthorizationFilter(IUserService _userService) : IAuthorizationFilter
    {
        public string BasicRealm { get; set; }

        private IUserService userService = _userService;

        public void OnAuthorization(AuthorizationFilterContext filterContext)
        {
            // If not using Auth don't even check
            if (!userService.UseAuth)
            {
                return;
            }

            // Allow Anonymous endpoints without check
            var endpoint = filterContext.HttpContext.GetEndpoint();
            if (endpoint?.Metadata?.GetMetadata<IAllowAnonymous>() != null)
                return;

            // Check if client has an Asp.Net core auth token or cookie
            if (filterContext.HttpContext.User.Identity.IsAuthenticated)
            {
                return;
            }

            // Check for Authorization header and allow through if correct
            var req = filterContext.HttpContext.Request;
            var auth = req.Headers["Authorization"];
            if (!string.IsNullOrEmpty(auth))
            {
                var authHeader = AuthenticationHeaderValue.Parse(auth);
                var credentialBytes = Convert.FromBase64String(authHeader.Parameter);
                var credentials = Encoding.UTF8.GetString(credentialBytes).Split([':'], 2);
                var username = credentials[0];
                var password = credentials[1];

                if (userService.Authenticate(username, password).Result)
                {
                    return;
                }
            }

            // Auth failed, block request
            filterContext.HttpContext.Response.Headers.Append("WWW-Authenticate", string.Format(System.Globalization.CultureInfo.InvariantCulture, "Basic realm=\"{0}\"", BasicRealm ?? "Alpaca"));
            filterContext.Result = new UnauthorizedResult();
        }
    }
}