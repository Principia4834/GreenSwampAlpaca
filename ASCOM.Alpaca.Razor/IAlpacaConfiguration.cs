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

namespace ASCOM.Alpaca
{
    public interface IAlpacaConfiguration
    {
        public bool RunInStrictAlpacaMode
        {
            get;
        }

        public bool PreventRemoteDisconnects
        {
            get;
        }

        public string ServerName
        {
            get;
        }

        public string Manufacturer
        {
            get;
        }

        public string ServerVersion
        {
            get;
        }

        public string Location
        {
            get;
        }

        public bool AllowImageBytesDownload
        {
            get;
        }

        public bool AllowDiscovery
        {
            get;
        }

        public int ServerPort
        {
            get;
        }

        public bool AllowRemoteAccess
        {
            get;
        }

        public bool LocalRespondOnlyToLocalHost
        {
            get;
        }
        bool RunSwagger { get; }
    }
}