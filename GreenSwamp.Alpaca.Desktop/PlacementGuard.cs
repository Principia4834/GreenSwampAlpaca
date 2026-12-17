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

namespace GreenSwamp.Alpaca.Desktop;

// A screen's usable area (not under the taskbar or dock) in screen pixels.
internal readonly record struct ScreenArea(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

// What a saved placement allows, once checked against the screens that are there now.
internal readonly record struct ResolvedPlacement(double Width, double Height, int? X, int? Y, bool Maximized);

// The rules for putting a window back where it was, with no dependence on the UI so that they can be tested.
internal static class PlacementGuard
{
    public const double MainMinWidth = 800;
    public const double MainMinHeight = 500;
    public const double PopOutMinWidth = 100;
    public const double PopOutMinHeight = 60;

    // The strip of the title bar that has to be on a screen for the window to be reachable.
    private const int TitleStrip = 40;
    private const int ReachableHeight = 20;
    private const int ReachableWidth = 100;

    // About 80% of the screen, for a window with no saved place.
    public static (double Width, double Height) DefaultSize(ScreenArea screen, double scale, double minWidth, double minHeight)
        => ClampSize(screen.Width * 0.8 / scale, screen.Height * 0.8 / scale, screen, scale, minWidth, minHeight);

    // Keeps a size inside the screen, and above the smallest the window is usable at (unless the screen is smaller).
    public static (double Width, double Height) ClampSize(
        double width, double height, ScreenArea screen, double scale, double minWidth, double minHeight)
    {
        var largestWidth = Math.Max(1, screen.Width / scale);
        var largestHeight = Math.Max(1, screen.Height / scale);
        return (Math.Clamp(width, Math.Min(minWidth, largestWidth), largestWidth),
                Math.Clamp(height, Math.Min(minHeight, largestHeight), largestHeight));
    }

    // True if enough of the title bar is on some screen to be grabbed.
    public static bool IsReachable(int x, int y, double width, double scale, IEnumerable<ScreenArea> screens)
    {
        var strip = Math.Max(1, (int)(width * scale));
        foreach (var screen in screens)
        {
            var across = Math.Min(x + strip, screen.Right) - Math.Max(x, screen.X);
            var down = Math.Min(y + TitleStrip, screen.Bottom) - Math.Max(y, screen.Y);
            if (across >= Math.Min(strip, ReachableWidth) && down >= ReachableHeight) return true;
        }
        return false;
    }

    // The position that centres a window of the given size on a screen.    // A resize can be reported with the maximised size just before the window's state is. A size within a title bar
    // and border of a whole screen is taken to be that, and is not kept as the size the window returns to.
    public static bool FillsScreen(double width, double height, double scale, IEnumerable<ScreenArea> screens)
        => screens.Any(s => width * scale >= s.Width - FillTolerance && height * scale >= s.Height - FillTolerance);

    private const int FillTolerance = 64;

    // The position that centres a window of the given size on a screen.
    public static (int X, int Y) Centre(ScreenArea screen, double width, double height, double scale) => (
        screen.X + Math.Max(0, (screen.Width - (int)(width * scale)) / 2),
        screen.Y + Math.Max(0, (screen.Height - (int)(height * scale)) / 2));

    // Decides what to use of a saved placement. The size is always kept (made to fit the screen). The position is
    // kept only if the screen's scaling is as it was, which says it is the same screen set-up, and the title bar
    // would be reachable; otherwise it is left for the system to choose (null).
    public static ResolvedPlacement Resolve(
        WindowPlacement saved, IReadOnlyList<ScreenArea> screens, ScreenArea primary, double currentScale,
        double minWidth, double minHeight)
    {
        var (width, height) = ClampSize(saved.Width, saved.Height, primary, currentScale, minWidth, minHeight);
        var sameScale = Math.Abs(saved.Scale - currentScale) < 0.01;
        var usePosition = sameScale && IsReachable(saved.X, saved.Y, width, currentScale, screens);
        return new ResolvedPlacement(width, height, usePosition ? saved.X : null, usePosition ? saved.Y : null, saved.Maximized);
    }
}
