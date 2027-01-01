// Agent Monitor Panel — native pinned view. See the repository license.
using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;
using P = System.IO.Path;
using Shape = System.Windows.Shapes.Path;
using Brush = System.Windows.Media.Brush;

partial class PanelWindow : Window {
    readonly string data=P.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AgentMonitor");
    readonly MonitorData reader;
    readonly DesktopUsage usage=new DesktopUsage();
    StackPanel list=new StackPanel();
    Border pin;
    Shape pinIcon;
    ScrollViewer scroll;
    Dictionary<TextBlock,double> times=new Dictionary<TextBlock,double>();
    string last=null;
    PanelOptions opt;
    bool expanded;
    int tab;
    DockPanel container;
    Board current=new Board();
    readonly List<Row> recent=new List<Row>();
    readonly Dictionary<string,string> prior=new Dictionary<string,string>();
    bool primed;
    string Backdrop {get{return Light?AccentPalette.LightBackground:AccentPalette.DarkBackground;}}
    string Outline {get{return Light?"#A9B5C3":"#505057";}}
    string Fg {get{return Light?"#202936":"#F1F1F3";}}
    string Muted {get{return Light?"#505D6E":"#A9A9B3";}}
    string Accent {get{return palette.Ink;}}
    string Surface {get{return Light?"#F5F7FA":"#303035";}}
    string Rule {get{return Light?"#C1CBD6":"#404045";}}
    string Hover {get{return Light?"#D3DCE6":"#3F3F46";}}
    bool Light {get{return opt.Theme==1;}}
    string Ink(Row r){return !Light?r.color:r.state=="error"?"#A52932":r.blocked?"#803E0D":r.state=="working"?"#1A558A":r.state=="yourTurn"?"#116447":"#535D70";}
    string AgentColor(string a){return a=="Codex"?(Light?"#235794":"#68ACFF"):(Light?"#984224":"#EFA383");}
    static Border Space(double h){return new Border{Height=h};}
    Border Divider(){return new Border{Height=1,Background=Paint(Rule),Margin=new Thickness(15,1,15,4)};}
    static void LeftOf(DockPanel panel,UIElement child){DockPanel.SetDock(child,Dock.Left);panel.Children.Add(child);}
    static TextBlock Para(string t,double size,string c){var b=Text(t,size,c,false);b.TextWrapping=TextWrapping.Wrap;return b;}
    bool reading;
    static readonly FontFamily Ui = new FontFamily("Segoe UI");
    static Brush Paint(string color){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(color);b.Freeze();return b;}
    static TextBlock Text(string s,double size,string c,bool strong) {
        return new TextBlock{Text=s,FontSize=size,FontFamily=Ui,Foreground=Paint(c),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static Shape Symbol(string path,string c,double thickness) {
        return new Shape {Data=Geometry.Parse(path),Stroke=Paint(c),StrokeThickness=thickness,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    }
    Border PanelButton(UIElement icon,string name,Action fn) {
        var b=new Border {Child=icon,Width=27,Height=26,CornerRadius=new CornerRadius(6),Background=Brushes.Transparent,Cursor=Cursors.Hand,Focusable=true};
        b.MouseLeftButtonDown+=(s,e)=>{e.Handled=true;};
        b.MouseLeftButtonUp+=(s,e)=>{e.Handled=true;fn();};
        b.KeyDown+=(s,e)=>{if(e.Key==Key.Space||e.Key==Key.Enter){e.Handled=true;fn();}};
        System.Windows.Automation.AutomationProperties.SetName(b,name);
        return b;
    }
    Border PanelCell(UIElement child,string name,Action fn){
        var b=PanelButton(child,name,fn);
        b.Width=b.Height=double.NaN;
        b.Padding=new Thickness(5,6,5,6);b.Margin=new Thickness(1);
        return b;
    }
    static void Right(DockPanel d,UIElement child){DockPanel.SetDock(child,Dock.Right);d.Children.Add(child);}
    static string Age(double at) {
        if(at<=1)return "";
        double s=Math.Max(0,MonitorData.Now-at);
        if(s<5)return "now";
        if(s<60)return (int)s+"s ago";
        if(s<3600)return (int)(s/60)+"m ago";
        if(s<86400)return (int)(s/3600)+"h ago";
        return (int)(s/86400)+"d ago";
    }
    FrameworkElement StatusMark(Row r) {
        Grid g=new Grid {Width=20,Height=20,Margin=new Thickness(0,0,9,0)};
        var halo=new Ellipse{Fill=Paint(Ink(r)),Opacity=0.12};
        g.Children.Add(halo);
        if(r.state=="working"){
           var ink=Paint(Ink(r));
           g.Children.Add(new Ellipse{Width=19,Height=19,Stroke=ink,StrokeThickness=1.5,Opacity=.27});
           g.Children.Add(new Ellipse{Width=7,Height=7,Fill=ink});
           if(SystemParameters.ClientAreaAnimation){
               var spin=new RotateTransform(0,10,10);
               var arc=Symbol("M10,1.5 A8.5,8.5 0 0 1 17.36,14.25",Ink(r),2.5);
               arc.Width=arc.Height=20;
               arc.RenderTransform=spin;
               g.Children.Add(arc);
               // Preserve the rotation phase when a new log event rebuilds the row.
               const int period=1200;
               var rotation=new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(period)){
                   RepeatBehavior=RepeatBehavior.Forever,
                   BeginTime=TimeSpan.FromMilliseconds(-(Environment.TickCount64%period))
               };
               Timeline.SetDesiredFrameRate(rotation,30);
               spin.BeginAnimation(RotateTransform.AngleProperty,rotation);
           }
        } else if(r.state=="yourTurn"){
           g.Children.Add(Symbol("M0,4 L3,7 10,0",Ink(r),1.9));
        } else if(r.blocked){
           var t=Text(r.state=="question"?"?":"!",13,Ink(r),true); t.HorizontalAlignment=HorizontalAlignment.Center;t.Margin=new Thickness(0,-1,0,0);g.Children.Add(t);
        } else {
           g.Children.Add(new Ellipse{Width=7,Height=7,StrokeThickness=1.4,Stroke=Paint(Ink(r))});
        }
        return g;
    }
    void Open(Row row) {
        try {
            if(row.agent=="codex") {
                string target=MonitorData.IsThread(row.id)?"codex://threads/"+row.id:"codex://";
                Process.Start(new ProcessStartInfo(target){UseShellExecute=true});return;
            }
            if(MonitorData.IsLocalId(row.host)) {
                Process.Start(new ProcessStartInfo("claude://code/continue?session="+row.host){UseShellExecute=true});return;
            }
            Process.Start(new ProcessStartInfo("claude://"){UseShellExecute=true});
        } catch {MessageBox.Show(this,"Open "+row.source+" to return to this session.","Agent Monitor",MessageBoxButton.OK,MessageBoxImage.Information);}
    }
    async void Tick() {
        if(reading)return;
        reading=true;
        int selected=opt.Agent;
        try {
            bool showLimits=selected!=1 && reader.DefaultClaudeHome && opt.DesktopMeters && (opt.Has(3)||opt.Has(4));
            var hidden=opt.HiddenQuestions;
            var next=await System.Threading.Tasks.Task.Run(()=>reader.Fetch(selected,hidden));
            if(selected!=opt.Agent || !IsLoaded)return;
            if(hidden!=opt.HiddenQuestions){
                // A click during this read changed which request should be shown.
                _=Dispatcher.BeginInvoke(new Action(Tick));
                return;
            }
            if(showLimits)usage.Merge(next,data);
            bool alert=false;
            int previousDismissals=opt.Dismissed.Count;
            foreach(var row in next.rows.OrderBy(r=>r.at)) {
                opt.Observe(row);
                string k=row.agent+row.id;
                string old;bool known=prior.TryGetValue(k,out old);
                string status=row.blocked?row.state+"@"+row.at.ToString("R",CultureInfo.InvariantCulture)+row.questionKey:row.state;
                if(!known || old!=status) {
                    if(primed && (row.blocked || row.state=="yourTurn") && (known||MonitorData.Now-row.at<5))alert=true;
                    prior[k]=status;
                    recent.Insert(0,row);
                }
            }
            if(previousDismissals!=opt.Dismissed.Count)opt.Save(data);
            if(recent.Count>5)recent.RemoveRange(5,recent.Count-5);
            primed=true;
            if(alert&&opt.Sounds)System.Media.SystemSounds.Asterisk.Play();
            current=next;UpdateBar();Render();
        }catch(Exception){
            current=new Board();current.rows.Add(new Row{state="unavailable",title="Retrying the local connection"});UpdateBar();Render();
        }finally{reading=false;}
    }
    void Save(){
        try {
            Directory.CreateDirectory(data);
            var position=isMini?anchor.Panel(new Point(Left,Top),expandedSize,PanelWorkArea()):new Point(Left,Top);
            File.WriteAllLines(P.Combine(data,"panel-position.txt"),new[]{
                position.X.ToString("R",CultureInfo.InvariantCulture),position.Y.ToString("R",CultureInfo.InvariantCulture)});
        }catch{}
    }
    void Place() {
        var area=SystemParameters.WorkArea;Left=area.Right-Width-20;Top=area.Top+76;
        try{
            string[] pos=File.ReadAllLines(P.Combine(data,"panel-position.txt"));
            double x=double.Parse(pos[0],CultureInfo.InvariantCulture),y=double.Parse(pos[1],CultureInfo.InvariantCulture);
            // The panel may have grown since the position was saved. Clamp its full
            // bounds once the HWND and the restored monitor's scale are available.
            if(x>=SystemParameters.VirtualScreenLeft && x<SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth &&
              y>=SystemParameters.VirtualScreenTop && y<SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight){
                Left=x; Top=y;
            }
        }catch{}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ScreenPoint { public int X,Y; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out ScreenPoint point);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(ScreenPoint point,uint flags);
    IntPtr PanelMoveMessage(IntPtr hwnd,int msg,IntPtr wParam,IntPtr lParam,ref bool handled){
        const int WM_MOVING=0x0216,WM_DISPLAYCHANGE=0x007e,WM_SETTINGCHANGE=0x001a,SPI_SETWORKAREA=0x002f;
        if(msg==WM_DISPLAYCHANGE || (msg==WM_SETTINGCHANGE && wParam==SPI_SETWORKAREA)){
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(KeepPanelOnScreen));
        }
        if(msg!=WM_MOVING || lParam==IntPtr.Zero)return IntPtr.Zero;
        // Correct Windows' proposed rectangle during DragMove. Follow the pointer
        // across monitors even when the panel is still entirely on the old one.
        var monitor=GetCursorPos(out var point)?MonitorFromPoint(point,2):MonitorFromWindow(hwnd,2);
        var info=new ScreenInfo{Size=Marshal.SizeOf<ScreenInfo>()};
        if(!GetMonitorInfo(monitor,ref info))return IntPtr.Zero;
        var move=Marshal.PtrToStructure<ScreenRect>(lParam);
        var work=info.Work;
        var rect=SettingsPlacement.Within(
            new Rect(move.Left,move.Top,move.Right-move.Left,move.Bottom-move.Top),
            new Rect(work.Left,work.Top,work.Right-work.Left,work.Bottom-work.Top));
        move.Left=(int)rect.Left;move.Top=(int)rect.Top;
        move.Right=(int)rect.Right;move.Bottom=(int)rect.Bottom;
        Marshal.StructureToPtr(move,lParam,false);
        handled=true;
        return new IntPtr(1);
    }
    void KeepPanelOnScreen(){
        if(!IsLoaded || swappingBar || resizeDrag!=null || WindowState!=WindowState.Normal)return;
        var area=PanelWorkArea();
        var bounds=PanelBounds(area);
        if(MaxWidth!=bounds.Width || MaxHeight!=bounds.Height)ApplyPanelSize(area);
        var rect=SettingsPlacement.Within(new Rect(Left,Top,Width,ActualHeight),area);
        if(!isMini && !movingPanel && tabOrigin is Point origin)
            rect.Location=anchor.Panel(origin,rect.Size,area);
        if(Left!=rect.Left)Left=rect.Left;
        if(Top!=rect.Top)Top=rect.Top;
        PositionSettings();
    }
    void UpdatePin(){
        pinIcon.Stroke=Paint(Topmost?Accent:Muted);
        pinIcon.Fill=Topmost?Paint(palette.Soft):Brushes.Transparent;
        System.Windows.Automation.AutomationProperties.SetName(pin,Topmost?"Unpin window":"Keep on top");
    }
    sealed class ResizeDrag {
        public Border Grip;
        public Point Pointer;
        public Rect Start,Area;
        public int X,Y;
        public double PreferredHeight;
    }
    ResizeDrag resizeDrag;
    Point PointerPosition(){
        var source=PresentationSource.FromVisual(this);
        return source.CompositionTarget.TransformFromDevice.Transform(PointToScreen(Mouse.GetPosition(this)));
    }
    void FitPanelContent(Rect area){
        if(isMini)return;
        area=PanelBounds(area);
        MinWidth=Math.Min(SettingsPlacement.PanelMinWidth,area.Width);
        MaxWidth=area.Width;
        bool screenChanged=MaxHeight!=area.Height;
        MaxHeight=area.Height;
        if(!IsLoaded || scroll==null || !scroll.IsLoaded)return;
        // The extent includes all unfolded rows, even when the viewport currently clips them.
        double chrome=ActualHeight-scroll.ActualHeight;
        double minimum=Math.Min(area.Height,Math.Ceiling(chrome+scroll.ExtentHeight));
        if(MinHeight==minimum && !screenChanged)return;
        MinHeight=minimum;
        var d=resizeDrag;
        double preferred=d!=null && d.PreferredHeight>0?d.PreferredHeight:opt.PreferredHeight;
        if(preferred>0){
            Height=Math.Min(area.Height,Math.Max(preferred,minimum));
            if(d!=null && d.Y<0)Top=Math.Max(area.Top,d.Start.Bottom-Height);
            else if(d!=null && Top+Height>area.Bottom)Top=area.Bottom-Height;
        }
    }
    void ApplyPanelSize(Rect area){
        if(isMini){
            MinWidth=MinHeight=0;
            MaxWidth=area.Width;MaxHeight=area.Height;
            SizeToContent=SizeToContent.Manual;
            Width=Math.Min(SettingsPlacement.TabWidth,area.Width);
            Height=Math.Min(SettingsPlacement.TabHeight,area.Height);
            return;
        }
        FitPanelContent(area);
        Width=Math.Min(Math.Max(MinWidth,opt.Pixels),MaxWidth);
        bool manual=opt.PreferredHeight>0;
        SizeToContent=manual?SizeToContent.Manual:SizeToContent.Height;
        Height=manual?Math.Min(Math.Max(MinHeight,opt.PreferredHeight),MaxHeight):double.NaN;
    }
    void ResizeTo(Point pointer){
        var d=resizeDrag;
        if(d==null)return;
        var delta=pointer-d.Pointer;
        var r=SettingsPlacement.Resize(d.Start,d.Area,d.X,d.Y,delta,Math.Max(MinHeight,SettingsPlacement.PanelMinHeight));
        if(d.X!=0){
            Width=r.Width;
            if(d.X<0)Left=r.Left;
        }
        if(d.Y!=0 && (delta.Y!=0 || d.PreferredHeight>0)){
            // Persist the drag target, never the temporary height required by the current rows.
            d.PreferredHeight=SettingsPlacement.Resize(d.Start,d.Area,d.X,d.Y,delta).Height;
            SizeToContent=SizeToContent.Manual;
            Height=r.Height;
            Top=r.Top;
        }
    }
    void EndResize(bool commit){
        var d=resizeDrag;
        if(d==null)return;
        resizeDrag=null;
        if(d.Grip.IsMouseCaptured)d.Grip.ReleaseMouseCapture();
        if(!commit){
            Left=d.Start.Left;Top=d.Start.Top;
            ApplyPanelSize(d.Area);
        }else{
            ResetAnchor();
            if(d.X!=0 && Width!=d.Start.Width)opt.CustomWidth=(int)Math.Round(Width);
            if(d.PreferredHeight>0)opt.RememberHeight((int)Math.Round(d.PreferredHeight));
            SavePreferences();Save();
        }
        PositionSettings();
    }
    Border ResizeGrip(int x,int y){
        bool corner=x!=0 && y!=0;
        var grip=new Border{
            Width=x==0?double.NaN:corner?15:6,Height=y==0?double.NaN:corner?15:6,
            HorizontalAlignment=x<0?HorizontalAlignment.Left:x>0?HorizontalAlignment.Right:HorizontalAlignment.Stretch,
            VerticalAlignment=y<0?VerticalAlignment.Top:y>0?VerticalAlignment.Bottom:VerticalAlignment.Stretch,
            Cursor=x==0?Cursors.SizeNS:y==0?Cursors.SizeWE:x==y?Cursors.SizeNWSE:Cursors.SizeNESW,
            // A nonzero alpha also catches the very tips of the rounded corners on Windows.
            Background=Paint("#01000000")
        };
        grip.MouseLeftButtonDown+=(s,e)=>{
            e.Handled=true;
            if(e.ClickCount==2){
                ResetAnchor();
                opt.Width=1;opt.CustomWidth=opt.CustomHeight=opt.HiddenTitlesHeight=0;
                Change();Save();return;
            }
            if(grip.CaptureMouse()){
                var area=PanelWorkArea();
                resizeDrag=new ResizeDrag{Grip=grip,X=x,Y=y,Pointer=PointerPosition(),
                    Start=new Rect(Left,Top,ActualWidth,ActualHeight),Area=area};
                MaxWidth=area.Width;MaxHeight=area.Height;
            }
        };
        grip.MouseMove+=(s,e)=>{if(grip.IsMouseCaptured)ResizeTo(PointerPosition());};
        grip.MouseLeftButtonUp+=(s,e)=>{
            if(!grip.IsMouseCaptured)return;
            e.Handled=true;ResizeTo(PointerPosition());EndResize(true);
        };
        grip.LostMouseCapture+=(s,e)=>{if(resizeDrag!=null && resizeDrag.Grip==grip)EndResize(false);};
        return grip;
    }
    Grid ResizeFrame(){
        var frame=new Grid{Margin=new Thickness(-1)};
        container.Margin=new Thickness(1);
        frame.Children.Add(container);
        foreach(int side in new[]{-1,1}){
            frame.Children.Add(ResizeGrip(side,0));
            frame.Children.Add(ResizeGrip(0,side));
        }
        foreach(int x in new[]{-1,1})
            foreach(int y in new[]{-1,1})frame.Children.Add(ResizeGrip(x,y));
        return frame;
    }
    public PanelWindow() {
        reader=new MonitorData(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),false);
        opt=PanelOptions.Load(data,reader.DetectAgent());
        ResizeMode=ResizeMode.NoResize;WindowStyle=WindowStyle.None;
        ApplyPanelSize(SystemParameters.WorkArea);
        AllowsTransparency=true; Background=Brushes.Transparent;Topmost=opt.OnTop;ShowActivated=false;
        panelGlass=new Glass(this);
        WindowStartupLocation=WindowStartupLocation.Manual;UseLayoutRounding=true;
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        Place();
        try{
           using(var ico=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath)){
               Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
           }
        }catch{}
        BuildView();
        SourceInitialized+=(s,e)=>HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(PanelMoveMessage);
        LocationChanged+=(s,e)=>{
            var area=PanelWorkArea();
            var bounds=PanelBounds(area);
            if(!swappingBar && resizeDrag==null && (bounds.Height!=MaxHeight || bounds.Width!=MaxWidth))ApplyPanelSize(area);
            PositionSettings();
        };
        SizeChanged+=(s,e)=>{if(resizeDrag==null)KeepPanelOnScreen();else PositionSettings();};
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1000)};
        timer.Tick+=(s,e)=>Tick();
        Loaded+=(s,e)=>{KeepPanelOnScreen();Tick();timer.Start();};
        PreviewKeyDown+=SettingsEscape;
        Closed+=(s,e)=>{timer.Stop();Save();};
    }
    void SavePreferences(){
        if(!opt.Save(data))MessageBox.Show(this,"Couldn't save the panel preferences. They will apply until you close the panel.","Agent Monitor");
    }
    void Change(){
        widgetFolds.Reset();
        SavePreferences();
        BuildView();
    }
    void BuildView(){
        palette=new AccentPalette(opt.AccentColor,Light);
        var a=PanelWorkArea();
        double offset=scroll==null?0:scroll.VerticalOffset;
        double before=Width;
        list=new StackPanel();last=null;
        scroll=new ScrollViewer{Content=list,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(0,0,0,5)};
        // Finish scrolling layout before changing window bounds so the viewport updates too.
        scroll.Loaded+=(s,e)=>{if(s==scroll)FitPanelContent(PanelWorkArea());};
        scroll.ScrollChanged+=(s,e)=>{
            if(s==scroll && e.ExtentHeightChange!=0)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(s==scroll)FitPanelContent(PanelWorkArea());}));
        };
        ApplyPanelSize(a);
        if(Left+before/2>a.Left+a.Width/2)Left+=before-Width;
        if(Left>=a.Left && Left<a.Right)Left=Math.Min(Left,a.Right-Width);
        Topmost=opt.OnTop;
        container=new DockPanel();
        Title="Agent Monitor — "+(opt.Agent==2?"Both":opt.Agent==1?"Codex":"Claude");
        head=new DockPanel{LastChildFill=true,Background=Brushes.Transparent};
        head.MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed)MovePanel();};
        var close=PanelButton(Symbol("M0,0 L10,10 M0,10 L10,0",Muted,1.45),"Close panel",()=>Close());
        Right(head,close);
        pinIcon=Symbol("M4,0 L13,0 13,2 11.5,2 11.5,7 14,9.5 14,10 3,10 3,9.5 5.5,7 5.5,2 4,2 Z M8.5,10 L8.5,15",Accent,1.28);
        pinIcon.RenderTransformOrigin=new Point(.5,.5);pinIcon.RenderTransform=new RotateTransform(30);pinIcon.Margin=new Thickness(-2,0,0,0);
        pin=PanelButton(pinIcon,"Unpin window",()=>{opt.OnTop=!opt.OnTop;Change();});UpdatePin();Right(head,pin);
        var gear=Text("\uE713",15,Muted,false);
        gear.FontFamily=new FontFamily("Segoe MDL2 Assets");gear.HorizontalAlignment=HorizontalAlignment.Center;
        settingsButton=PanelButton(gear,"Settings",ToggleSettings);
        UpdateSettingsButton();
        Right(head,settingsButton);
        var title=Text(opt.Heading,15,Fg,true);
        System.Windows.Automation.AutomationProperties.SetHelpText(title,"Drag here to move the panel");
        head.Children.Add(title);DockPanel.SetDock(head,Dock.Top);container.Children.Add(head);
        headerRule=Divider();container.Children.Add(headerRule);
        container.Children.Add(scroll);
        Content=new Border{CornerRadius=new CornerRadius(16),BorderBrush=Paint(Outline),BorderThickness=new Thickness(1),Background=Paint(Backdrop),Child=PanelBody()};
        panelGlass.Refresh();
        Render();
        if(offset>0)scroll.ScrollToVerticalOffset(offset);
        RefreshSettings();
    }
    [STAThread] public static void Main(){
#if PANEL_INSTALLER
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        string source = Environment.ProcessPath;
        if (string.IsNullOrEmpty(home) || string.IsNullOrEmpty(appData) || string.IsNullOrEmpty(source)) {
            MessageBox.Show("Windows couldn't find your profile or the installer.", "Agent Monitor Setup");
            return;
        }
        string local = P.Combine(appData, "AgentMonitor");
        if (!Install.IsInstalled(source, local)) {
            // The installed copy must be able to take the panel mutex before setup exits.
            using var setup = new Mutex(true, @"Local\AgentMonitor_Panel_Setup_v1", out bool first);
            if (first) new Application().Run(new InstallWindow(home, local, desktop, source));
            return;
        }
#endif
        using(var mutex=new Mutex(true,Install.PanelMutex,out bool fresh)){
            if(!fresh)return;
            new Application().Run(new PanelWindow());
        }
    }
}
