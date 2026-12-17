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

using GreenSwamp.Alpaca.Desktop;

namespace GreenSwamp.Alpaca.Desktop.Tests;

public sealed class PlacementGuardTests
{
    private static readonly ScreenArea Left = new(0, 0, 1920, 1040);
    private static readonly ScreenArea Right = new(1920, 0, 1920, 1040);

    [Fact]
    public void DefaultSize_IsEightyPercentOfScreen_InWindowUnits()
    {
        var (w, h) = PlacementGuard.DefaultSize(Left, 1.5, 800, 500);
        Assert.Equal(1920 * 0.8 / 1.5, w, 6);
        Assert.Equal(1040 * 0.8 / 1.5, h, 6);
    }

    [Fact]
    public void ClampSize_ShrinksToScreen_AndRaisesToMinimum()
    {
        Assert.Equal((1920.0, 1040.0), PlacementGuard.ClampSize(5000, 5000, Left, 1, 800, 500));
        Assert.Equal((800.0, 500.0), PlacementGuard.ClampSize(10, 10, Left, 1, 800, 500));
    }

    [Fact]
    public void ClampSize_ScreenSmallerThanMinimum_FitsScreen()
    {
        var small = new ScreenArea(0, 0, 640, 480);
        Assert.Equal((640.0, 480.0), PlacementGuard.ClampSize(1000, 1000, small, 1, 800, 500));
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(1900, 100, false)]   // only 20 px of the title bar is on this screen
    [InlineData(-5000, 100, false)]
    [InlineData(100, -500, false)]
    [InlineData(100, 1030, false)]
    public void IsReachable_SingleScreen(int x, int y, bool expected)
    {
        Assert.Equal(expected, PlacementGuard.IsReachable(x, y, 1000, 1, [Left]));
    }

    [Fact]
    public void IsReachable_WindowSpanningTwoScreens_IsReachable()
        => Assert.True(PlacementGuard.IsReachable(1500, 50, 1000, 1, [Left, Right]));

    [Fact]
    public void IsReachable_NoScreens_IsFalse()
        => Assert.False(PlacementGuard.IsReachable(0, 0, 1000, 1, []));

    [Fact]
    public void FillsScreen_MaximisedClientSize_IsDetected()
        => Assert.True(PlacementGuard.FillsScreen(1920, 1040 - 31, 1, [Left]));

    [Fact]
    public void FillsScreen_OrdinaryWindow_IsNot()
        => Assert.False(PlacementGuard.FillsScreen(1200, 700, 1, [Left]));

    [Fact]
    public void Centre_PutsWindowInMiddleOfScreen()
        => Assert.Equal((1920 + 460, 270), PlacementGuard.Centre(Right, 1000, 500, 1));

    [Fact]
    public void Resolve_SameScaleAndOnScreen_KeepsEverything()
    {
        var saved = new WindowPlacement(100, 120, 1200, 700, true, 1.0);
        var resolved = PlacementGuard.Resolve(saved, [Left], Left, 1.0, 800, 500);
        Assert.Equal(new ResolvedPlacement(1200, 700, 100, 120, true), resolved);
    }

    [Fact]
    public void Resolve_ScreenGone_KeepsSizeDropsPosition()
    {
        var saved = new WindowPlacement(2500, 100, 1200, 700, false, 1.0);
        var resolved = PlacementGuard.Resolve(saved, [Left], Left, 1.0, 800, 500);
        Assert.Null(resolved.X);
        Assert.Null(resolved.Y);
        Assert.Equal(1200, resolved.Width);
    }

    [Fact]
    public void Resolve_ScaleChanged_KeepsSizeDropsPosition()
    {
        var saved = new WindowPlacement(100, 100, 1200, 700, false, 1.0);
        var resolved = PlacementGuard.Resolve(saved, [Left], Left, 1.5, 800, 500);
        Assert.Null(resolved.X);
        Assert.Equal(1200, resolved.Width);
    }

    [Fact]
    public void Resolve_SizeLargerThanScreen_IsClamped()
    {
        var saved = new WindowPlacement(0, 0, 9000, 9000, false, 1.0);
        var resolved = PlacementGuard.Resolve(saved, [Left], Left, 1.0, 800, 500);
        Assert.Equal(1920, resolved.Width);
        Assert.Equal(1040, resolved.Height);
    }
}

public sealed class PlacementStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "gsplace-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_folder, "window.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    [Fact]
    public void Load_NoFile_IsNull()
        => Assert.Null(new PlacementStore(File_).Load("main"));

    [Fact]
    public void SaveThenLoad_RoundTrips_PerKey()
    {
        var store = new PlacementStore(File_);
        var main = new WindowPlacement(10, 20, 1200, 700, false, 1.25);
        var chart = new WindowPlacement(30, 40, 640, 480, true, 1.0);
        store.Save("main", main);
        store.Save("chart-1", chart);

        var again = new PlacementStore(File_);
        Assert.Equal(main, again.Load("main"));
        Assert.Equal(chart, again.Load("chart-1"));
        Assert.Null(again.Load("other"));
    }

    [Fact]
    public void Load_CorruptFile_IsNull_AndSaveRecovers()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, "{ not json");
        var store = new PlacementStore(File_);
        Assert.Null(store.Load("main"));

        var placement = new WindowPlacement(1, 2, 900, 600, false, 1.0);
        store.Save("main", placement);
        Assert.Equal(placement, store.Load("main"));
    }

    [Fact]
    public void Load_NonsenseSize_IsNull()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, """{"main":{"X":0,"Y":0,"Width":5,"Height":99999,"Maximized":false,"Scale":1}}""");
        Assert.Null(new PlacementStore(File_).Load("main"));
    }

    [Fact]
    public void Save_NonsenseSize_IsIgnored()
    {
        var store = new PlacementStore(File_);
        store.Save("main", new WindowPlacement(0, 0, 1, 1, false, 1.0));
        Assert.False(File.Exists(File_));
    }
}
