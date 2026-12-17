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
using Avalonia.Threading;

namespace GreenSwamp.Alpaca.Desktop;

// Restores a window's size and position when it is made, keeps them in line with the screens that are there, and
// saves them as they change (after a short pause) and when the window closes.
internal sealed class PlacementTracker
{
    private readonly Window _window;
    private readonly string _key;
    private readonly PlacementStore _store;
    private readonly double _minWidth;
    private readonly double _minHeight;
    private readonly Size? _initialSize;
    private readonly WindowStartupLocation _fallbackLocation;
    private readonly DispatcherTimer _pause = new() { Interval = TimeSpan.FromMilliseconds(500) };

    // The last place the window had while it was neither maximised nor minimised, which is where it returns to.
    private (PixelPoint Position, Size Size)? _normal;
    // A move or resize not yet known to be the person's own: the platform reports the move and resize of a
    // maximise before the window's state, so a change counts only once the window has stayed normal for a while.
    private (PixelPoint Position, Size Size)? _pending;
    private bool _opened;
    private bool _positioned;
    // False for a window whose size is set by its content: only its position is restored and saved.
    private readonly bool _keepSize;

    public PlacementTracker(
        Window window, string key, PlacementStore store, double minWidth, double minHeight,
        Size? initialSize = null, WindowStartupLocation fallbackLocation = WindowStartupLocation.CenterScreen,
        bool keepSize = true)
    {
        _keepSize = keepSize;
        _window = window;
        _key = key;
        _store = store;
        _minWidth = minWidth;
        _minHeight = minHeight;
        _initialSize = initialSize;
        _fallbackLocation = fallbackLocation;

        Restore();
        window.PositionChanged += (_, _) => Changed();
        if (keepSize) window.Resized += (_, e) => Changed(e.ClientSize);
        window.Opened += (_, _) => AfterOpen();
        window.Closing += (_, _) => Flush();
        window.PropertyChanged += (_, e) =>
        {
            // Whatever was reported with a change away from normal belongs to that change.
            if (e.Property != Window.WindowStateProperty || window.WindowState == WindowState.Normal) return;
            _pending = null;
            _pause.Stop();
        };
        _pause.Tick += (_, _) => Flush();
    }

    private IReadOnlyList<ScreenArea> Areas() =>
        _window.Screens?.All.Select(s => ToArea(s.WorkingArea)).ToList() ?? [];

    private ScreenArea? Primary() =>
        _window.Screens?.Primary is { } primary ? ToArea(primary.WorkingArea) : Areas().Cast<ScreenArea?>().FirstOrDefault();

    private static ScreenArea ToArea(PixelRect r) => new(r.X, r.Y, r.Width, r.Height);

    // Applied before the window is shown, so it opens in the right place at the right size.
    private void Restore()
    {
        if (Primary() is not { } primary) return;
        var scale = _window.RenderScaling;
        var (w, h) = _initialSize is { } wanted
            ? PlacementGuard.ClampSize(wanted.Width, wanted.Height, primary, scale, _minWidth, _minHeight)
            : PlacementGuard.DefaultSize(primary, scale, _minWidth, _minHeight);
        if (_store.Load(_key) is not { } saved)
        {
            (_window.Width, _window.Height) = (w, h);
            _window.WindowStartupLocation = _fallbackLocation;
            return;
        }

        var place = PlacementGuard.Resolve(saved, Areas(), primary, scale, _minWidth, _minHeight);
        if (!_keepSize) place = place with { Width = w, Height = h, Maximized = false };
        _window.Width = place.Width;
        _window.Height = place.Height;
        if (place.X is { } x && place.Y is { } y)
        {
            _window.WindowStartupLocation = WindowStartupLocation.Manual;
            _window.Position = new PixelPoint(x, y);
            _positioned = true;
            _normal = (_window.Position, new Size(place.Width, place.Height));
        }
        else
        {
            _window.WindowStartupLocation = _fallbackLocation;
        }
        if (place.Maximized) _window.WindowState = WindowState.Maximized;
    }

    // The real screen and scaling are known only once the window is open: check again, and bring the window back
    // if it came up where it cannot be reached or is larger than its screen.
    private void AfterOpen()
    {
        _opened = true;
        if (_window.WindowState != WindowState.Normal) return;
        var screen = _window.Screens?.ScreenFromWindow(_window);
        var scale = _window.RenderScaling;
        var area = screen is null ? Primary() : ToArea(screen.WorkingArea);
        if (area is not { } here) return;

        var (width, height) = PlacementGuard.ClampSize(_window.Width, _window.Height, here, scale, _minWidth, _minHeight);
        if (width < _window.Width || height < _window.Height)
        {
            _window.Width = width;
            _window.Height = height;
        }

        // A system that does not let a program place its windows (some Wayland sessions) puts it elsewhere, which is
        // accepted; only a window that cannot be reached is moved.
        if (!PlacementGuard.IsReachable(_window.Position.X, _window.Position.Y, width, scale, Areas()))
        {
            var (x, y) = PlacementGuard.Centre(here, width, height, scale);
            _window.Position = new PixelPoint(x, y);
        }
        Changed();
    }

    private void Changed(Size? size = null)
    {
        if (!_opened || _window.WindowState != WindowState.Normal) return;
        if (size is { } s && PlacementGuard.FillsScreen(s.Width, s.Height, _window.RenderScaling, Areas())) return;
        _pending = (_window.Position, size ?? _pending?.Size ?? _normal?.Size ?? _window.ClientSize);
        _pause.Stop();
        _pause.Start();
    }

    private void Flush()
    {
        _pause.Stop();
        if (!_opened) return;
        if (_pending is { } settled && _window.WindowState == WindowState.Normal) _normal = settled;
        _pending = null;
        // Normal: as it is now. Maximised or minimised: as it was last; with no normal place known there is nothing
        // to add to what is saved.
        if (_normal is null && _window.WindowState != WindowState.Normal) return;
        var (position, size) = _normal ?? (_window.Position, _window.ClientSize);
        _store.Save(_key, new WindowPlacement(
            position.X, position.Y, size.Width, size.Height, _window.WindowState == WindowState.Maximized, _window.RenderScaling));
    }
}
