using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

partial class PanelWindow {
    readonly Glass panelGlass;
    Glass settingsGlass;

    sealed class Glass {
        readonly PanelWindow panel;
        readonly Window window;
        GlassSurface surface;
        bool ready;
        public bool Available=>surface!=null;

        public Glass(PanelWindow panel,Window side=null){
            this.panel=panel;
            window=side??panel;
            if(!OperatingSystem.IsWindowsVersionAtLeast(10,0,22000))return;
            window.SourceInitialized+=(s,e)=>{
                ready=true;
                HwndSource.FromHwnd(new WindowInteropHelper(window).Handle).AddHook(OnMessage);
                Refresh();
            };
            window.Loaded+=(s,e)=>Refresh();
            window.Closed+=(s,e)=>{ready=false;Release();};
        }
        IntPtr OnMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam,ref bool handled){
            // React to system transparency and high-contrast changes.
            if(panel.opt.FrostedGlass && (message==0x001A || message==0x031A))
                window.Dispatcher.BeginInvoke(new Action(Refresh));
            return IntPtr.Zero;
        }
        static bool Enabled(){
            if(SystemParameters.HighContrast)return false;
            try{
                return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                                         "EnableTransparency",1) is 1;
            }catch(Exception){return false;}
        }
        void Release(){
            var old=surface;surface=null;
            old?.Dispose();
        }
        void Fallback(){
            Release();
            if(ready && window.Content is Border frame)PaintFrame(frame);
        }
        public void Refresh(){
            if(window.Content is not Border frame)return;
            if(ready && panel.opt.FrostedGlass && Enabled()){
                try{
                    surface??=new GlassSurface(window,Fallback);
                    surface.Apply(panel.opt.SquareCorners?0:16);
                }catch(Exception){Release();}
            }else Release();
            PaintFrame(frame);
        }
        void PaintFrame(Border frame){
            bool light=panel.Light;
            frame.CornerRadius=new CornerRadius(panel.opt.SquareCorners?0:16);
            // Preserve the content inset and fill the outermost pixels with the
            // background instead of leaving a transparent seam over the blur.
            frame.BorderThickness=new Thickness(panel.opt.HideWindowBorders?0:1);
            frame.Padding=new Thickness(panel.opt.HideWindowBorders?1:0);
            frame.BorderBrush=panel.opt.HideWindowBorders?Brushes.Transparent:
                Paint(!Available?panel.Outline:light?"#C0FFFFFF":"#62FFFFFF");
            if(!Available){frame.Background=Paint(panel.Backdrop);return;}
            frame.Background=light
                ? new LinearGradientBrush(Color.FromArgb(224,251,252,255),Color.FromArgb(213,230,236,244),90)
                : new LinearGradientBrush(Color.FromArgb(202,23,24,31),Color.FromArgb(210,20,21,27),90);
        }
    }
}
