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

using System.Reflection;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace GreenSwamp.Alpaca.Server.Components.About;

/// <summary>
/// Modal dialog showing project information, license text and credits read from embedded resources.
/// </summary>
public partial class AboutDialog
{
    [CascadingParameter]
    private IMudDialogInstance MudDialog { get; set; } = default!;

    private string _aboutText = string.Empty;
    private string _licenseText = string.Empty;
    private string _creditsText = string.Empty;

    protected override async Task OnInitializedAsync()
    {
        _aboutText = await ReadEmbeddedResourceAsync("About.txt");
        _licenseText = await ReadEmbeddedResourceAsync("License.txt");
        _creditsText = await ReadEmbeddedResourceAsync("Credits.txt");
    }

    private void Close() => MudDialog.Close();

    private async Task<string> ReadEmbeddedResourceAsync(string resourceFileName)
    {
        var assembly = Assembly.GetExecutingAssembly();

        var resourceName = assembly
            .GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith(resourceFileName, StringComparison.OrdinalIgnoreCase));

        if (resourceName is null)
        {
            return Loc["About_ContentUnavailable"];
        }

        await using var stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            return Loc["About_ContentUnavailable"];
        }

        using var reader = new StreamReader(stream, leaveOpen: false);
        return await reader.ReadToEndAsync();
    }
}
