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

using ASCOM.Alpaca;
using GreenSwamp.Alpaca.Settings.Services;

namespace GreenSwamp.Alpaca.Server.Data
{
	internal class UserService(IVersionedSettingsService settings) : IUserService
	{
		private readonly IVersionedSettingsService _settings = settings;

        public async Task<bool> Authenticate(string username, string password)
		{
			return await Task.Run(() =>
			{
				try
				{
					var config = _settings.GetServerConfig();
					return username == config.UserName && Hash.Validate(config.Password, password);
				}
				catch
				{
					return false;
				}
			});
		}

		public bool UseAuth => _settings.GetServerConfig().UseAuth;
	}
}
