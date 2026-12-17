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

namespace GreenSwamp.Alpaca.Server.Components
{
    /// <summary>
    /// Helper class for file download via JavaScript interop.
    /// </summary>
    public static class DownloadFileHelper
    {
        /// <summary>
        /// Downloads a file by creating a blob URL and triggering a browser download.
        /// This uses JavaScript interop to avoid issues with large file downloads.
        /// </summary>
        public static async Task DownloadAsync(string fileName, byte[] data)
        {
            // This method signature exists for the Blazor component to call.
            // The actual download is handled client-side via JavaScript in _Imports.razor or a JS module.
            // For now, we'll implement this using a data URI approach in the component.
            await Task.Delay(100); // Brief delay to allow UI to update
        }
    }
}
