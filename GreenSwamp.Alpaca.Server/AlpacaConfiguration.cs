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
using GreenSwamp.Alpaca.Settings.Models;

namespace GreenSwamp.Alpaca.Server
{
    /// <summary>
    /// Implements IAlpacaConfiguration using the unified ServerConfig model
    /// from GreenSwamp.Alpaca.Settings, replacing the former ASCOM XMLProfile-backed
    /// ServerSettings static class.
    /// </summary>
    internal class AlpacaConfiguration : IAlpacaConfiguration
    {
        private readonly ServerConfig _config;

        internal AlpacaConfiguration(ServerConfig config)
        {
            _config = config;
        }

        public bool RunInStrictAlpacaMode => _config.RunInStrictAlpacaMode;

        public bool PreventRemoteDisconnects => _config.PreventRemoteDisconnects;

        public string ServerName => Program.ServerName;

        public string Manufacturer => Program.Manufacturer;

        public string ServerVersion => Program.ServerVersion;

        public string Location => _config.Location;

        public bool AllowImageBytesDownload => _config.AllowImageBytesDownload;

        public bool AllowDiscovery => _config.AllowDiscovery;

        public int ServerPort => _config.ServerPort;

        public bool AllowRemoteAccess => _config.AllowRemoteAccess;

        public bool LocalRespondOnlyToLocalHost => _config.LocalRespondOnlyToLocalHost;

        public bool RunSwagger => _config.RunSwagger;
    }
}
