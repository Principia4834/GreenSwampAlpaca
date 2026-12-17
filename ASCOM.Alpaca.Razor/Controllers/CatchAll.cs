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

using Microsoft.AspNetCore.Mvc;

namespace ASCOM.Alpaca
{
    /// <summary>
    /// This controller catches all requests on the /api that do not have a controller and return an HTTP 400.
    /// To have this not catch something create the route.
    /// </summary>
    [ServiceFilter(typeof(AuthorizationFilter))]
    [ApiController]
    [ApiExplorerSettings(IgnoreApi = true)]
    [Route("api", Order = 999)]
    public class CatchAll : Controller
    {
        [HttpGet]
        [Route("{**catchAll}")]
        public IActionResult CatchAllApiGets()
        {
            string error = $"Alpaca API route {HttpContext.Request.Path} was not found on this driver";
            Logging.LogError(error);
            return BadRequest(error);
        }

        [HttpPut]
        [Route("{**catchAll}")]
        public IActionResult CatchAllApiPuts()
        {
            string error = $"Alpaca API route {HttpContext.Request.Path} was not found on this driver";
            Logging.LogError(error);
            return BadRequest(error);
        }
    }
}