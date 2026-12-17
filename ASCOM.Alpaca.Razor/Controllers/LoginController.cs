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

using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace ASCOM.Alpaca
{
    [ApiExplorerSettings(GroupName = "Authorisation")]
    public class LoginController(IUserService service) : ControllerBase
    {
        IUserService _userService = service;

        [HttpPost]
        [Route("/login")]
        public async Task<IActionResult> Login([FromForm] string username, [FromForm] string password, string url = "/")
        {
            try
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
            catch
            {
            }

            bool auth = false;

            try
            {
                if (_userService.UseAuth)
                {
                    auth = await _userService.Authenticate(username, password);
                }
            }
            catch
            {
                return Redirect(url);
            }

            if (!auth)
                return Redirect(url);

            var claims = new List<Claim>
            {
                new (ClaimTypes.Name, username ?? "Default"),
            };

            var claimsIdentity = new ClaimsIdentity(

                claims, CookieAuthenticationDefaults.AuthenticationScheme);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true,
                RedirectUri = this.Request.Host.Value
            };

            try
            {
                await HttpContext.SignInAsync(

                CookieAuthenticationDefaults.AuthenticationScheme,

                new ClaimsPrincipal(claimsIdentity),

                authProperties);
            }
            catch (Exception ex)
            {
                Logging.LogError(ex.Message);
            }

            return Redirect(url);
        }

        [HttpGet]
        [Route("/logout")]
        public async Task<IActionResult> Logout(string returnUrl = "/")
        {
            await HttpContext

                .SignOutAsync(

                CookieAuthenticationDefaults.AuthenticationScheme);

            return Redirect(returnUrl);
        }
    }
}