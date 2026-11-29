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
using GreenSwamp.Alpaca.MountControl;
using GreenSwamp.Alpaca.Server.Components.Dialogs;
using Microsoft.Extensions.Localization;
using Microsoft.JSInterop;
using MudBlazor;

namespace GreenSwamp.Alpaca.Server.Components.Dialogs
{
    /// <summary>
    /// Helper class for showing a shutdown confirmation dialog and handling the shutdown process.
    /// </summary>
    public static class ShutdownDialogHelper
    {
        /// <summary>
        /// Shows a shutdown confirmation dialog and attempts to shut down the application if confirmed.
        /// </summary>
        /// <param name="dialogService">The dialog service used to show the confirmation dialog.</param>
        /// <param name="snackbar">The snackbar service used to show notifications.</param>
        /// <param name="js">The JS runtime used to close child windows and navigate to the static stopping page, which then stops the host.</param>
        /// <param name="loc">The localizer used for dialog and notification text.</param>
        /// <returns>A task that represents the asynchronous operation.</returns>
        public static async Task ShowShutdownDialogAsync(
            IDialogService dialogService,
            ISnackbar snackbar,
            IJSRuntime js,
            IStringLocalizer loc)
        {
            var contextText = loc["Shutdown_Question"].Value;
            var connectedCount = MountRegistry.ConnectedCount;

            if (connectedCount > 0)
            {
                contextText = connectedCount switch
                {
                    1 => loc["Shutdown_OneMount"].Value + " " + contextText,
                    _ => loc["Shutdown_ManyMounts", connectedCount].Value + " " + contextText
                };
            }

            var confirmed = await ConfirmAsync(dialogService, contextText, loc["Nav_Shutdown"].Value, loc["Common_Confirm"].Value);
            if (!confirmed) return;

            try
            {
                await js.InvokeVoidAsync("gsShutdown.begin");
            }
            catch (Exception ex)
            {
                snackbar.Add(loc["Shutdown_Failed", ex.Message].Value, Severity.Error);
            }
        }

        /// <summary>
        /// Shows a confirmation dialog with the specified message and confirm button text.
        /// </summary>
        /// <param name="dialogService">The dialog service used to show the confirmation dialog.</param>
        /// <param name="message">The message to display in the confirmation dialog.</param>
        /// <param name="confirmText">The text for the confirm button.</param>
        /// <param name="title">The title of the confirmation dialog.</param>
        /// <returns>A task that represents the asynchronous operation. The task result contains true if the user confirmed; otherwise, false.</returns>
        private static async Task<bool> ConfirmAsync(
            IDialogService dialogService,
            string message,
            string confirmText,
            string title)
        {
            var parameters = new DialogParameters<ConfirmDialog>
            {
                { x => x.ContentText, message },
                { x => x.ConfirmText, confirmText }
            };

            var options = new DialogOptions
            {
                CloseButton = false,
                CloseOnEscapeKey = true,
                MaxWidth = MaxWidth.ExtraSmall,
                FullWidth = false
            };

            var dialog = await dialogService.ShowAsync<ConfirmDialog>(title, parameters, options);
            var result = await dialog.Result;

            return result is { Canceled: false };
        }
    }
}