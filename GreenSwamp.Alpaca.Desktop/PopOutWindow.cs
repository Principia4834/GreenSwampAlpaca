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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace GreenSwamp.Alpaca.Desktop;

// A server page (chart, telescope view, pop-out) in a window of its own. It is an ordinary window holding a web view,
// so that its size and position can be kept and restored on every platform the web view runs on.
internal sealed class PopOutWindow : Window
{
    private readonly NativeWebView _web = new();
    private bool _userSized;

    public PopOutWindow(
        Window owner, string key, Uri page, int width, int height, string? background,
        Action<Uri?, Action> guardNavigation, Action closed)
    {
        Title = owner.Title;
        Icon = owner.Icon;
        CanResize = true;
        MinWidth = PlacementGuard.PopOutMinWidth;
        MinHeight = PlacementGuard.PopOutMinHeight;
        Content = _web;
        if (background is not null && Color.TryParse(background, out var color)) Background = new SolidColorBrush(color);

        // Only the position is remembered; the page always asks for the size it wants.
        _ = new PlacementTracker(this, "child-" + key, PlacementStore.Default,
            PlacementGuard.PopOutMinWidth, PlacementGuard.PopOutMinHeight, new Size(width, height), WindowStartupLocation.CenterOwner,
            keepSize: false);
        Resized += (_, e) =>
        {
            if (e.Reason == WindowResizeReason.User) _userSized = true;
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F5 || (e.Key == Key.R && e.KeyModifiers == KeyModifiers.Control))
            {
                e.Handled = true;
                _web.Refresh();
            }
        };
        _web.EnvironmentRequested += (_, e) => MainWindow.ConfigureEnvironment(e);
        _web.NavigationStarted += (_, e) => guardNavigation(e.Request, () => e.Cancel = true);
        _web.NewWindowRequested += (_, e) =>
        {
            e.Handled = true;
            guardNavigation(e.Request, () => { });
        };
        _web.WebMessageReceived += (_, e) => Dispatcher.UIThread.Post(() => OnMessage(e.Body));
        Opened += (_, _) => _web.Source = page;
        Closing += (_, _) => closed();
    }

    // Brings an open window forward when the page asks for it again.
    public void Raise()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void OnMessage(string? body)
    {
        var message = MainWindow.ParseMessage(body);
        if (message is null || !message.Value.TryGetProperty("op", out var op) || op.GetString() != "resize") return;
        ResizeFromPage(MainWindow.ClampSize(message.Value, "width", 640), MainWindow.ClampSize(message.Value, "height", 480));
    }

    // The page's wish for a size, which gives way once the person has sized the window themselves.
    private void ResizeFromPage(int width, int height)
    {
        if (_userSized || WindowState != WindowState.Normal) return;
        var screen = Screens?.ScreenFromWindow(this) ?? Screens?.Primary;
        if (screen is null) return;
        var area = new ScreenArea(screen.WorkingArea.X, screen.WorkingArea.Y, screen.WorkingArea.Width, screen.WorkingArea.Height);
        (Width, Height) = PlacementGuard.ClampSize(width, height, area, RenderScaling, PlacementGuard.PopOutMinWidth, PlacementGuard.PopOutMinHeight);
    }
}
