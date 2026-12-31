using System;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.System;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

// The compositor paints a live, clipped blur into a non-activating surface directly
// behind the WPF window. Attaching it to WPF itself would cover the text.
internal sealed class GlassSurface : IDisposable {
    [StructLayout(LayoutKind.Sequential)]
    struct QueueOptions { public int size,thread,apartment; }
    [DllImport("CoreMessaging.dll")]
    static extern int CreateDispatcherQueueController(QueueOptions options,out IntPtr queue);
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWindowEx(uint flags,string cls,string title,uint style,int x,int y,int w,int h,IntPtr parent,IntPtr menu,IntPtr module,IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out RECT rect);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd,uint command);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd,int index);
    [StructLayout(LayoutKind.Sequential)] struct RECT {public int l,t,r,b;}
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int CreateTarget(IntPtr self,IntPtr hwnd,int topmost,out IntPtr target);

    [ThreadStatic] static DispatcherQueueController controller;
    readonly Window window;
    IntPtr hwnd,front;
    readonly Action failed;
    HwndSource source;
    Compositor compositor;
    DesktopWindowTarget target;
    SpriteVisual visual;
    CompositionRoundedRectangleGeometry geometry;
    CompositionGeometricClip clip;
    CompositionBackdropBrush brush;
    int radius;
    const uint NextWindow=2;
    readonly DispatcherTimer watch=new DispatcherTimer(DispatcherPriority.Background){
        Interval=TimeSpan.FromMilliseconds(120)
    };
    IntPtr foreground,behind,neighbor;
    bool suspended;
    int settle;

    public GlassSurface(Window window,Action failed){this.window=window;this.failed=failed;}
    static DesktopWindowTarget Attach(Compositor compositor,IntPtr hwnd){
        // Query ICompositorDesktopInterop on the actual WinRT object, not a managed CCW.
        var iid=new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807");
        var native=((IWinRTObject)compositor).NativeObject;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native.ThisPtr,in iid,out var interop));
        try{
            var slot=Marshal.ReadIntPtr(Marshal.ReadIntPtr(interop),3*IntPtr.Size);
            var create=Marshal.GetDelegateForFunctionPointer<CreateTarget>(slot);
            Marshal.ThrowExceptionForHR(create(interop,hwnd,0,out var ptr));
            try{return MarshalInspectable<DesktopWindowTarget>.FromAbi(ptr);}
            finally{Marshal.Release(ptr);}
        }finally{Marshal.Release(interop);}
    }
    public void Apply(int radius){
        this.radius=radius;
        if(target!=null){Fit();return;}
        front=new WindowInteropHelper(window).Handle;
        if(front==IntPtr.Zero)throw new InvalidOperationException("Show the WPF window first.");
        const uint NoActivate=0x08000000,NoRedirectionBitmap=0x00200000,ToolWindow=0x80,Transparent=0x20;
        uint style=NoActivate|NoRedirectionBitmap|ToolWindow|Transparent;
        if((GetWindowLong(front,-20)&8)!=0)style|=8;
        hwnd=CreateWindowEx(style,"STATIC","",0x80000000,0,0,0,0,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);
        if(hwnd==IntPtr.Zero)throw new System.ComponentModel.Win32Exception();
        if(DispatcherQueue.GetForCurrentThread()==null){
            var options=new QueueOptions{size=Marshal.SizeOf<QueueOptions>(),thread=2,apartment=2};
            Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(options,out var p));
            try{controller=MarshalInspectable<DispatcherQueueController>.FromAbi(p);}
            finally{Marshal.Release(p);}
        }
        const int UseHostBackdropBrush=17;
        int yes=1;
        Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd,UseHostBackdropBrush,ref yes,sizeof(int)));
        compositor=new Compositor();
        target=Attach(compositor,hwnd);
        visual=compositor.CreateSpriteVisual();
        brush=compositor.CreateHostBackdropBrush();
        geometry=compositor.CreateRoundedRectangleGeometry();
        clip=compositor.CreateGeometricClip(geometry);
        visual.Clip=clip;
        visual.Brush=brush;
        target.Root=visual;
        source=HwndSource.FromHwnd(front);
        source.AddHook(Sync);
        Fit();
        RememberWindows();
        watch.Tick+=CheckBackdrop;
        watch.Start();
    }
    IntPtr VisibleBackdrop(){
        // Minimize All can leave HWNDs in their old order. Skip those windows
        // even when the foreground handle and the immediate neighbor stay put.
        GetWindowRect(front,out var bounds);
        var next=GetWindow(hwnd,NextWindow);
        for(int i=0;next!=IntPtr.Zero && i<64;i++){
            if(IsWindowVisible(next)&&!IsIconic(next)&&GetWindowRect(next,out var rect)&&
                rect.l<bounds.r&&rect.r>bounds.l&&rect.t<bounds.b&&rect.b>bounds.t)break;
            next=GetWindow(next,NextWindow);
        }
        return next;
    }
    void RememberWindows(){
        foreground=GetForegroundWindow();
        behind=VisibleBackdrop();
        neighbor=GetWindow(front,NextWindow);
    }
    // Show Desktop can change the windows behind a stationary pin without
    // sending it a position message. Check handles and bounds, never window contents.
    void CheckBackdrop(object sender,EventArgs args){
        if(hwnd==IntPtr.Zero || syncing)return;
        if(!IsWindowVisible(front)||IsIconic(front)){
            if(!suspended)Fit();
            return;
        }
        bool detached=!IsWindowVisible(hwnd)||IsIconic(hwnd)||
            (GetWindowLong(front,-20)&8)!=(GetWindowLong(hwnd,-20)&8);
        bool changed=suspended||detached||foreground!=GetForegroundWindow()||
            behind!=VisibleBackdrop()||neighbor!=GetWindow(front,NextWindow);
        // Refresh again after the shell's transition has settled. With a static
        // desktop there is no drawing, repositioning or brush allocation.
        if(changed)settle=2;
        else if(settle==0||--settle!=0)return;
        try{
            if(suspended||detached||GetWindow(front,NextWindow)!=hwnd)Fit();
            RememberWindows();
            var next=compositor.CreateHostBackdropBrush();
            var old=brush;
            visual.Brush=next;
            brush=next;
            old.Dispose();
        }catch(COMException){watch.Stop();window.Dispatcher.BeginInvoke(failed);}
    }
    IntPtr Sync(IntPtr h,int message,IntPtr wp,IntPtr lp,ref bool handled){
        const int WindowPosChanged=0x47,DpiChanged=0x2E0;
        if(message==WindowPosChanged || message==DpiChanged){
            try{Fit();}
            catch(COMException){window.Dispatcher.BeginInvoke(failed);}
        }
        return IntPtr.Zero;
    }
    bool syncing;
    // WM_WINDOWPOSCHANGED handles moves, resizing, pin changes and minimizing.
    // The desktop compositor updates the blur independently of session polling.
    void Fit(){
        if(syncing||hwnd==IntPtr.Zero)return;
        syncing=true;
        try{
            if(!IsWindowVisible(front)||IsIconic(front)||!GetWindowRect(front,out var rect)){
                suspended=true;
                SetWindowPos(hwnd,IntPtr.Zero,0,0,0,0,0x97);
                return;
            }
            if(suspended){suspended=false;settle=1;}
            if(IsIconic(hwnd))ShowWindow(hwnd,4); // SW_SHOWNOACTIVATE
            var dpi=VisualTreeHelper.GetDpi(window);
            var scale=new Vector2((float)dpi.DpiScaleX,(float)dpi.DpiScaleY);
            var size=new Vector2(rect.r-rect.l,rect.b-rect.t);
            geometry.CornerRadius=radius*scale;
            geometry.Size=size;
            visual.Size=size;
            const uint noActivate=0x10,noOwnerZOrder=0x200,showWindow=0x40;
            if((GetWindowLong(front,-20)&8)!=(GetWindowLong(hwnd,-20)&8))
                SetWindowPos(hwnd,(GetWindowLong(front,-20)&8)!=0?(IntPtr)(-1):(IntPtr)(-2),0,0,0,0,noActivate|noOwnerZOrder|3);
            SetWindowPos(hwnd,front,rect.l,rect.t,(int)size.X,(int)size.Y,noActivate|noOwnerZOrder|showWindow);
        }finally{syncing=false;}
    }
    public void Dispose(){
        if(hwnd==IntPtr.Zero)return;
        watch.Stop();
        watch.Tick-=CheckBackdrop;
        if(source!=null && !source.IsDisposed)source.RemoveHook(Sync);
        try{
            if(target!=null)target.Root=null;
            visual?.Dispose();clip?.Dispose();geometry?.Dispose();brush?.Dispose();
            target?.Dispose();compositor?.Dispose();
        }catch(COMException){}finally{
            DestroyWindow(hwnd);
            hwnd=IntPtr.Zero;
        }
    }
}
