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

    // Keep the nearer horizontal edge fixed when switching to or from the tab.
    public static Point ResizeOrigin(Rect from,Size size,Rect area){
        double left=from.Left+from.Width/2>area.Left+area.Width/2?from.Right-size.Width:from.Left;
        return Within(new Rect(new Point(left,from.Top),size),area).TopLeft;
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
