using System;
using System.Windows;

public static class PlacementSmoke {
    static void Expect(string scenario, Rect panel, Rect area, double height, int side, Rect expected) {
        Rect actual = SettingsPlacement.Beside(panel, area, height, side);
        const double tolerance = 0.0001;
        if (!(Math.Abs(actual.X - expected.X) < tolerance && Math.Abs(actual.Y - expected.Y) < tolerance &&
              Math.Abs(actual.Width - expected.Width) < tolerance && Math.Abs(actual.Height - expected.Height) < tolerance))
            throw new InvalidOperationException(scenario + " expected " + expected + " but got " + actual);
    }

    public static void Check() {
        var screen = new Rect(0, 0, 1920, 1080);
        var start = new Rect(200, 220, 326, 300);
        var work = new Rect(48, 30, 1872, 1002);
        foreach (int x in new[] { -1, 1 })
        foreach (int y in new[] { -1, 1 }) {
            var proposed = new Rect(x * 3000, y * 2000, 326, 300);
            var flush = new Rect(x < 0 ? work.Left : work.Right - 326,
                                 y < 0 ? work.Top : work.Bottom - 300, 326, 300);
            if (SettingsPlacement.Within(proposed, work) != flush ||
                SettingsPlacement.Within(flush, work) != flush)
                throw new InvalidOperationException("All four corners must meet the work area exactly");
            var settings = SettingsPlacement.Beside(flush, work, 690, x);
            if (!work.Contains(settings) || settings.IntersectsWith(flush))
                throw new InvalidOperationException("Settings must stay beside the panel at screen edges");
        }
        var nearEdge = new Rect(48.5, 31.25, 326, 300);
        if (SettingsPlacement.Within(nearEdge, work) != nearEdge ||
            SettingsPlacement.Within(new Rect(100, 700, 326, 500), work) != new Rect(100, 532, 326, 500))
            throw new InvalidOperationException("In-bounds positions must not snap, and growth must clear the taskbar");
        Console.WriteLine("PASS  Moving and growing respect the taskbar, exact corners and settings placement");
        var secondary = new Rect(-1600, -900, 1600, 852);
        var tab=new Size(SettingsPlacement.TabWidth,SettingsPlacement.TabHeight);
        foreach (var area in new[]{screen,work,secondary}) {
            foreach(var size in new[]{new Size(326,257),new Size(451,413),area.Size})
            foreach(double x in new[]{area.Left,area.Right-size.Width})
            foreach(double y in new[]{area.Top,area.Bottom-size.Height}){
                var normal=new Rect(new Point(x,y),size);
                var anchor=SettingsPlacement.FoldAnchor.ForPanel(normal,area);
                var mini=new Rect(anchor.Tab(normal),tab);
                if(anchor.Panel(mini.TopLeft,size,area)!=normal.TopLeft || !normal.Contains(mini))
                    throw new InvalidOperationException("A tab round trip moved the full panel");
            }
            foreach(double x in new[]{area.Left,area.Left+63,area.Left+area.Width/2,area.Right-tab.Width})
            foreach(double y in new[]{area.Top,area.Top+5,area.Top+area.Height/2,area.Bottom-tab.Height-2,area.Bottom-tab.Height}){
                var mini=new Rect(new Point(x,y),tab);
                var anchor=SettingsPlacement.FoldAnchor.ForTab(mini,area);
                var space=anchor.Available(mini.TopLeft,area);
                foreach(var desired in new[]{new Size(326,257),new Size(428,516),area.Size}){
                    var size=new Size(Math.Min(space.Width,desired.Width),Math.Min(space.Height,desired.Height));
                    var full=new Rect(anchor.Panel(mini.TopLeft,size,area),size);
                    if(!area.Contains(full) || !full.Contains(mini) || anchor.Tab(full)!=mini.TopLeft)
                        throw new InvalidOperationException("The collapse arrow must stay under the cursor as content grows");
                }
            }
        }
        Console.WriteLine("PASS  Both arrows share the same target at screen edges and as content grows");
        if (SettingsPlacement.Within(start, secondary) != new Rect(-326, -348, 326, 300) ||
            SettingsPlacement.Within(new Rect(-1500, -820, 326, 300), work) != new Rect(48, 30, 326, 300) ||
            SettingsPlacement.Within(new Rect(400, 500, 1920, 1080), secondary) != secondary)
            throw new InvalidOperationException("Cross-monitor positions or oversized saved panels must stay visible");
        Console.WriteLine("PASS  Crossing displays respects negative origins and smaller work areas");
        foreach (int x in new[] { -1, 0, 1 })
        foreach (int y in new[] { -1, 0, 1 }) {
            if (x == 0 && y == 0) continue;
            var result = SettingsPlacement.Resize(start, screen, x, y, new Vector(x * 34, y * 47));
            var expected = new Rect(x < 0 ? 166 : 200, y < 0 ? 173 : 220,
                                    x == 0 ? 326 : 360, y == 0 ? 300 : 347);
            if (result != expected) throw new InvalidOperationException("Resize moved the wrong edges");
        }
        var far = new Vector(2000, 2000);
        if (SettingsPlacement.Resize(start, screen, -1, -1, far) != new Rect(200, 416, 326, 104) ||
            SettingsPlacement.Resize(start, screen, 1, 1, far) != new Rect(200, 220, 1720, 860) ||
            SettingsPlacement.Resize(start, screen, -1, -1, -far) != new Rect(0, 0, 526, 520))
            throw new InvalidOperationException("Resize minimums or screen bounds failed");
        Console.WriteLine("PASS  Resize anchors all eight directions and respects the work area and minimum size");
        if (SettingsPlacement.Resize(start, screen, 0, -1, far, 236) != new Rect(200, 284, 326, 236) ||
            SettingsPlacement.Resize(start, screen, 1, 1, -far, 236) != new Rect(200, 220, 326, 236))
            throw new InvalidOperationException("Resizing past the content minimum moved the fixed edge");
        if (SettingsPlacement.Resize(start, screen, 0, -1, far, 1500) != new Rect(200, 0, 326, 1080) ||
            SettingsPlacement.Resize(start, screen, 0, 1, -far, 1500) != new Rect(200, 0, 326, 1080))
            throw new InvalidOperationException("Oversized content does not fit the usable work area");
        Console.WriteLine("PASS  Live content limits vertical resizing without pushing the panel beyond the screen");
        Expect("Left edge opens right", new Rect(6, 44, 326, 300), screen, 500, 0,
               new Rect(342, 44, 384, 500));
        Expect("Right edge switches sides and clamps bottom", new Rect(1568, 949, 346, 92), screen, 500, 1,
               new Rect(1174, 574, 384, 500));
        var middle = new Rect(760, 100, 360, 300);
        Expect("Keep preferred left", middle, screen, 600, -1, new Rect(366, 100, 384, 600));
        Expect("Keep preferred right", middle, screen, 600, 1, new Rect(1130, 100, 384, 600));
        Expect("Full width beats a narrow preferred side", new Rect(350, 100, 326, 700), screen, 600, -1,
               new Rect(686, 100, 384, 600));
        Expect("Narrow placement keeps fractional dimensions", new Rect(342.5, 12, 321, 682),
               new Rect(0, 0, 1000, 800), 530.25, 1, new Rect(673.5, 12, 320.5, 530.25));
        Expect("Negative scaled monitor", new Rect(-409.75, -480.25, 320, 230.5),
               new Rect(-1600.25, -900.75, 1520.5, 810.5), 450.5, 0, new Rect(-803.75, -546.75, 384, 450.5));
        Expect("Oversized settings stay in offset work area", new Rect(40, -30, 300, 360),
               new Rect(24, 30, 900, 540), 760, 0, new Rect(350, 36, 384, 528));

        var portrait = new Rect(0, 0, 600, 940);
        Expect("Shorten below", new Rect(141, 150, 320, 250), portrait, 620, 0, new Rect(141, 410, 384, 524));
        Expect("Above and clamped horizontally", new Rect(285, 645, 280, 210), portrait, 520, 0,
               new Rect(210, 115, 384, 520));
        Expect("Least overlap on a small work area", new Rect(35, 20, 300, 410), new Rect(0, 0, 600, 550),
               300, 0, new Rect(210, 244, 384, 300));
        Expect("Tiny display", new Rect(3, 5, 261, 180), new Rect(0, 0, 268, 185), 600, 0,
               new Rect(6, 6, 256, 173));
    }
}
