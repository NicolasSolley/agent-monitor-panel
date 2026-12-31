using System;
using System.Windows;

internal static class SettingsPlacement {
    const double Gap = 10, Inset = 6, Width = 384, MinimumWidth = 320, MinimumHeight = 200;
    public const double PanelMinWidth=326, PanelMinHeight=104;
    public const double TabWidth=56, TabHeight=32;

    static double Clamp(double value, double min, double max) {
        return Math.Max(min, Math.Min(value, max));
    }

    // Use either native pixels or WPF units, never a mix of the two.
    public static Rect Within(Rect panel, Rect area) {
        double width = Math.Min(panel.Width, area.Width);
        double height = Math.Min(panel.Height, area.Height);
        return new Rect(Clamp(panel.Left, area.Left, area.Right - width),
                        Clamp(panel.Top, area.Top, area.Bottom - height), width, height);
    }

    // The tab and the full header share one screen-space target. Normally
    // the header has 8 DIPs of breathing room above the button. A tab dragged
    // flush against the work area can use that space too.
    public readonly record struct FoldAnchor(bool Right,bool Bottom,double Inset) {
        public static FoldAnchor ForPanel(Rect panel,Rect area) =>
            new(panel.Left+panel.Width/2>area.Left+area.Width/2,false,8);

        public static FoldAnchor ForTab(Rect tab,Rect area){
            bool bottom=tab.Top+tab.Height/2>area.Top+area.Height/2;
            double space=bottom?area.Bottom-tab.Bottom:tab.Top-area.Top;
            return new(tab.Left+tab.Width/2>area.Left+area.Width/2,bottom,Clamp(space,0,8));
        }
        public Point Tab(Rect panel) => new(Right?panel.Right-TabWidth:panel.Left,
            Bottom?panel.Bottom-Inset-TabHeight:panel.Top+Inset);

        // Keep the control fixed as new rows arrive. The existing scroll
        // viewer handles content taller than the space on this side.
        public Rect Available(Point tab,Rect area){
            double top=Bottom?area.Top:Clamp(tab.Y-Inset,area.Top,area.Bottom);
            double bottom=Bottom?Clamp(tab.Y+TabHeight+Inset,area.Top,area.Bottom):area.Bottom;
            double left=Right?area.Left:Clamp(tab.X,area.Left,area.Right);
            double right=Right?Clamp(tab.X+TabWidth,area.Left,area.Right):area.Right;
            return new Rect(left,top,right-left,bottom-top);
        }
        public Point Panel(Point tab,Size size,Rect area){
            double left=Right?tab.X+TabWidth-size.Width:tab.X;
            double top=Bottom?tab.Y+TabHeight+Inset-size.Height:tab.Y-Inset;
            return Within(new Rect(new Point(left,top),size),area).TopLeft;
        }
    }

    // A negative direction pulls the near edge. The opposite edge stays anchored.
    public static Rect Resize(Rect start,Rect area,int x,int y,Vector delta,double minHeight=PanelMinHeight){
        double left=start.Left,right=start.Right,top=start.Top,bottom=start.Bottom;
        double minWidth=Math.Min(PanelMinWidth,area.Width);
        minHeight=Math.Min(minHeight,area.Height);
        if(x<0)left=Clamp(left+delta.X,area.Left,right-minWidth);
        if(x>0)right=Clamp(right+delta.X,left+minWidth,area.Right);
        if(y<0){
            bottom=Math.Max(bottom,area.Top+minHeight);
            top=Clamp(top+delta.Y,area.Top,bottom-minHeight);
        }
        if(y>0){
            top=Math.Min(top,area.Bottom-minHeight);
            bottom=Clamp(bottom+delta.Y,top+minHeight,area.Bottom);
        }
        return new Rect(new Point(left,top),new Point(right,bottom));
    }

    // Panel and work area are in the same WPF coordinate space, including negative origins.
    public static Rect Beside(Rect panel, Rect area, double preferredHeight, int preferredSide) {
        if (area.IsEmpty) return Rect.Empty;
        var bounds = area;
        bounds.Inflate(area.Width > 2 * Inset ? -Inset : 0, area.Height > 2 * Inset ? -Inset : 0);
        double width = Math.Min(Width, bounds.Width);
        double height = preferredHeight > 0 ? Math.Min(preferredHeight, bounds.Height) : bounds.Height;
        if (panel.IsEmpty) return new Rect(bounds.Left, bounds.Top, width, height);

        double left = panel.Left - Gap - bounds.Left;
        double right = bounds.Right - panel.Right - Gap;
        double widest = Math.Max(left, right);
        if (widest >= MinimumWidth) {
            // Keep the previous side when both choices permit the same width class.
            double required = widest >= Width ? Width : MinimumWidth;
            bool useLeft = left > right;
            if (preferredSide < 0 && left >= required) useLeft = true;
            if (preferredSide > 0 && right >= required) useLeft = false;
            width = Math.Min(width, useLeft ? left : right);
            double x = useLeft ? panel.Left - Gap - width : panel.Right + Gap;
            return new Rect(Clamp(x, bounds.Left, bounds.Right - width),
                            Clamp(panel.Top, bounds.Top, bounds.Bottom - height), width, height);
        }

        double above = panel.Top - Gap - bounds.Top;
        double below = bounds.Bottom - panel.Bottom - Gap;
        double tallest = Math.Max(above, below);
        if (tallest >= Math.Min(height, MinimumHeight)) {
            height = Math.Min(height, tallest);
            double y = above > below ? panel.Top - Gap - height : panel.Bottom + Gap;
            return new Rect(Clamp(panel.Left, bounds.Left, bounds.Right - width),
                            Clamp(y, bounds.Top, bounds.Bottom - height), width, height);
        }

        // Neither direction can fit a usable window. The farthest corner minimizes
        // intersection with the panel while keeping the requested content area.
        bool anchorLeft = left > right || (left == right && preferredSide < 0);
        return new Rect(anchorLeft ? bounds.Left : bounds.Right - width,
                        above >= below ? bounds.Top : bounds.Bottom - height, width, height);
    }
}
