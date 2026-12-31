using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

partial class PanelWindow {
    Window settingsWindow;
    Border settingsButton;
    ScrollViewer settingsScroll;
    readonly double[] tabOffsets=new double[3];
    int settingsSide;
    double settingsHeight=690;
    static readonly ResourceDictionary scrollStyles=new ResourceDictionary {
        Source=new Uri("pack://application:,,,/SettingsScroll.xaml",UriKind.Absolute)
    };

    [StructLayout(LayoutKind.Sequential)]
    struct ScreenRect { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct ScreenInfo { public int Size; public ScreenRect Monitor,Work; public int Flags; }
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle,uint flags);
    [DllImport("user32.dll",EntryPoint="GetMonitorInfoW",ExactSpelling=true)]
    static extern bool GetMonitorInfo(IntPtr monitor,ref ScreenInfo info);

    Rect PanelWorkArea(){
        var source=PresentationSource.FromVisual(this) as HwndSource;
        if(source!=null && source.CompositionTarget!=null){
            var info=new ScreenInfo{Size=Marshal.SizeOf(typeof(ScreenInfo))};
            var monitor=MonitorFromWindow(source.Handle,2); // MONITOR_DEFAULTTONEAREST
            if(monitor!=IntPtr.Zero && GetMonitorInfo(monitor,ref info)){
                var scale=source.CompositionTarget.TransformFromDevice;
                var r=info.Work;
                return new Rect(scale.Transform(new Point(r.Left,r.Top)),scale.Transform(new Point(r.Right,r.Bottom)));
            }
        }
        return SystemParameters.WorkArea;
    }
    void PositionSettings(){
        if(settingsWindow==null || WindowState==WindowState.Minimized)return;
        var panel=new Rect(Left,Top,Width,ActualHeight);
        var rect=SettingsPlacement.Beside(panel,PanelWorkArea(),settingsHeight,settingsSide);
        if(rect.IsEmpty)return;
        if(rect.Right<=panel.Left)settingsSide=-1;
        if(rect.Left>=panel.Right)settingsSide=1;
        settingsWindow.Width=rect.Width;
        settingsWindow.Height=rect.Height;
        settingsWindow.Left=rect.Left;
        settingsWindow.Top=rect.Top;
    }
    static double SettingsHeight(FrameworkElement frame,double width){
        frame.Measure(new Size(width,double.PositiveInfinity));
        return Math.Min(690,Math.Ceiling(frame.DesiredSize.Height));
    }
    void FitSettings(){
        if(settingsWindow?.Content is not FrameworkElement frame)return;
        settingsHeight=SettingsHeight(frame,settingsWindow.Width);
        PositionSettings();
    }
    void UpdateSettingsButton(){
        bool open=settingsWindow!=null;
        string tip=open?"Close settings":"Settings";
        // The active color and accessible name already indicate the current state.
        AutomationProperties.SetName(settingsButton,tip);
        settingsButton.Background=open?Paint(Surface):Brushes.Transparent;
        ((TextBlock)settingsButton.Child).Foreground=Paint(open?Accent:Muted);
    }
    void SettingsEscape(object sender,KeyEventArgs e){
        if(e.Key==Key.Escape && resizeDrag!=null){
            e.Handled=true;EndResize(false);return;
        }
        if(e.Key==Key.Escape && settingsWindow!=null){
            e.Handled=true;
            if(widgetDrag!=null)EndWidgetDrag(false);
            else CloseSettings();
        }
    }
    void CloseSettings(){
        if(settingsWindow!=null)settingsWindow.Close();
    }
    void ToggleSettings(){
        if(settingsWindow!=null){CloseSettings();return;}
        settingsSide=0;
        var side=new Window {
            Title="Agent Monitor settings",Owner=this,ShowInTaskbar=false,ShowActivated=Opacity>0,
            WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.Manual,Topmost=Topmost,
            AllowsTransparency=true,Background=Brushes.Transparent,UseLayoutRounding=true,Opacity=Opacity
        };
        TextOptions.SetTextFormattingMode(side,TextFormattingMode.Display);
        settingsWindow=side;
        settingsGlass=new Glass(this,side);
        side.PreviewKeyDown+=SettingsEscape;
        side.Closed+=(s,e)=>{
            EndWidgetDrag(false);
            Array.Clear(widgetHandles,0,widgetHandles.Length);
            if(settingsScroll!=null)tabOffsets[tab]=settingsScroll.VerticalOffset;
            settingsScroll=null;
            settingsWindow=null;
            settingsGlass=null;
            UpdateSettingsButton();
            UpdateBar();
        };
        RefreshSettings();
        side.Show();
        UpdateSettingsButton();
    }
    void RefreshSettings(){
        if(settingsWindow==null)return;
        EndWidgetDrag(false);
        Array.Clear(widgetHandles,0,widgetHandles.Length);
        if(settingsScroll!=null)tabOffsets[tab]=settingsScroll.VerticalOffset;
        settingsWindow.Topmost=Topmost;
        PositionSettings();
        settingsWindow.Content=SettingsFrame();
        settingsGlass.Refresh();
        FitSettings();
        settingsScroll.ScrollToVerticalOffset(tabOffsets[tab]);
    }
    Border SettingsFrame(){
        var dock=new DockPanel();
        var top=new StackPanel();
        var heading=new DockPanel{Margin=new Thickness(15,10,9,8)};
        Right(heading,Btn(Symbol("M0,0 L10,10 M0,10 L10,0",Muted,1.45),"Close settings",CloseSettings));
        heading.Children.Add(Text("Settings",15,Fg,true));
        top.Children.Add(heading);
        var tabs=Segments(new[]{"Widgets","Display","Agents"},tab,i=>{
            if(tab==i)return;
            tabOffsets[tab]=settingsScroll.VerticalOffset;
            settingsScroll=null;
            tab=i;
            RefreshSettings();
        });
        tabs.Margin=new Thickness(14,0,14,5);
        top.Children.Add(tabs);
        DockPanel.SetDock(top,Dock.Top);dock.Children.Add(top);

        var footer=new StackPanel();
        footer.Children.Add(Divider());
        var actions=new DockPanel{Margin=new Thickness(10,4,13,10)};
        var done=Btn(Text("Done",13,palette.OnFill,true),"Close settings",CloseSettings);
        Explain(done,SettingDescription("Done"));
        ((TextBlock)done.Child).HorizontalAlignment=HorizontalAlignment.Center;
        done.Width=80;done.Height=31;done.CornerRadius=new CornerRadius(8);
        done.Background=Paint(palette.Fill);
        OutlineControl(done);
        done.MouseEnter+=(s,e)=>done.Background=Paint(palette.Hover);
        done.MouseLeave+=(s,e)=>done.Background=Paint(palette.Fill);
        Right(actions,done);
        var reset=Word("Reset layout","Restore original widgets and appearance",()=>{
            int agent=opt.Agent;opt=new PanelOptions{Agent=agent};expanded=false;Change();
        },false);
        reset.HorizontalAlignment=HorizontalAlignment.Left;
        Explain(reset,SettingDescription("Reset layout"));
        ((TextBlock)reset.Child).Foreground=Paint(Muted);
        actions.Children.Add(reset);footer.Children.Add(actions);
        DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);

        settingsScroll=new ScrollViewer{Content=Editor(),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,PanningMode=PanningMode.VerticalOnly};
        if(!SystemParameters.HighContrast){
            settingsScroll.Resources["ScrollInk"]=Paint(Muted);
            settingsScroll.Resources.MergedDictionaries.Add(scrollStyles);
        }
        dock.Children.Add(settingsScroll);
        return new Border{CornerRadius=new CornerRadius(16),BorderBrush=Paint(Outline),
            BorderThickness=new Thickness(1),Background=Paint(Backdrop),Child=dock};
    }
}
