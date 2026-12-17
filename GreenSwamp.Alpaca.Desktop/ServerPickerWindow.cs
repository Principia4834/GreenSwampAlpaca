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

using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace GreenSwamp.Alpaca.Desktop;

// Modal list of saved servers with Add and Remove. Edits the supplied list in place; returns the chosen server, or null on cancel.
internal sealed class ServerPickerWindow : Window
{
    public ServerPickerWindow(List<ServerEntry> servers, Func<string?, string?> normalize, string example)
    {
        Title = "Select server";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;

        var items = new ObservableCollection<ServerEntry>(servers);
        var list = new ListBox { ItemsSource = items, Height = 160, SelectedIndex = items.Count > 0 ? 0 : -1 };
        var connect = new Button { Content = "Connect", IsDefault = true, IsEnabled = items.Count > 0 };
        var add = new Button { Content = "Add..." };
        var remove = new Button { Content = "Remove" };
        var cancel = new Button { Content = "Cancel", IsCancel = true };

        list.SelectionChanged += (_, _) => connect.IsEnabled = remove.IsEnabled = list.SelectedItem is not null;
        remove.IsEnabled = list.SelectedItem is not null;
        connect.Click += (_, _) => Close(list.SelectedItem as ServerEntry);
        cancel.Click += (_, _) => Close(null);
        remove.Click += (_, _) =>
        {
            if (list.SelectedItem is not ServerEntry selected) return;
            items.Remove(selected);
            servers.Remove(selected);
            list.SelectedIndex = items.Count > 0 ? 0 : -1;
        };
        add.Click += async (_, _) =>
        {
            string? text = null;
            while (true)
            {
                text = await new PromptWindow("Add server", $"Enter the server address, for example {example}",
                    "Add", withInput: true, initialText: text).ShowDialog<string?>(this);
                if (text is null) return;
                var url = normalize(text);
                if (url is null) continue;
                var existing = items.FirstOrDefault(s => s.Url == url);
                if (existing is null)
                {
                    var name = await new PromptWindow("Server name", "Enter a name for this server",
                        "Save", withInput: true, initialText: new Uri(url).Host).ShowDialog<string?>(this);
                    if (name is null) return;
                    existing = new ServerEntry(string.IsNullOrWhiteSpace(name) ? new Uri(url).Host : name.Trim(), url);
                    items.Add(existing);
                    servers.Add(existing);
                }
                list.SelectedItem = existing;
                return;
            }
        };

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { add, remove, connect, cancel }
        };
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { list, buttons } };
    }
}
