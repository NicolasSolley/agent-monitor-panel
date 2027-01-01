using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using Forms=System.Windows.Forms;

// Control colors belong to the user's theme. Status, provider and usage colors
// remain independent so a change to the accent never changes their meaning.
internal sealed class AccentPalette {
    public const string LightBackground="#E5E9EF";
    public const string DarkBackground="#1B1F29";
    public static LinearGradientBrush GlassBackground(bool light){
        if(light)return new LinearGradientBrush(Color.FromArgb(224,251,252,255),Color.FromArgb(213,230,236,244),90);
        // Use the solid theme's RGB at both ends. Only the opacity varies over the live blur.
        var top=(Color)ColorConverter.ConvertFromString(DarkBackground);
        var bottom=top;
        top.A=202;
        bottom.A=210;
        return new LinearGradientBrush(top,bottom,90);
    }
    public readonly string Ink,Soft,OnSoft,Edge,Fill,OnFill,Hover;
    public readonly bool Outline;
    static string Hex(Color c){return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
    static Color Mix(Color a,Color b,double amount){
        return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*amount),
                             (byte)Math.Round(a.G+(b.G-a.G)*amount),
                             (byte)Math.Round(a.B+(b.B-a.B)*amount));
    }
    static double Linear(byte component){
        double v=component/255.0;
        return v<=.04045?v/12.92:Math.Pow((v+.055)/1.055,2.4);
    }
    static double Luminance(Color c){
        return .2126*Linear(c.R)+.7152*Linear(c.G)+.0722*Linear(c.B);
    }
    static double Contrast(Color a,Color b){
        double x=Luminance(a)+.05,y=Luminance(b)+.05;
        return Math.Max(x,y)/Math.Min(x,y);
    }
    public static string Foreground(Color c){
        return Luminance(c)>.179?"#000000":"#FFFFFF";
    }
    public static string Neutral(bool light){return light?"#383841":"#586070";}
    public AccentPalette(string choice,bool light){
        var ink=light?Colors.Black:Colors.White;
        var surface=light?(Color)ColorConverter.ConvertFromString(LightBackground):Color.FromRgb(48,48,53);
        bool neutral=String.IsNullOrEmpty(choice);
        var raw=(Color)ColorConverter.ConvertFromString(neutral?Neutral(light):choice);
        // Use the selected color for solid controls. Adjust only the tints and
        // text against their backgrounds when a custom color lacks contrast.
        Outline=Contrast(surface,raw)<1.6;
        var soft=Mix(Color.FromRgb(13,17,25),raw,light?.76:.36);
        var accent=raw;
        for(int step=1;step<=20 && Contrast(accent,surface)<4.5;step++)
            accent=Mix(raw,ink,step/20.0);
        // Keep selected labels white. A very pale custom accent in the light
        // theme may need a deeper selection tint for the text to stay legible.
        while(Contrast(Colors.White,soft)<4.5)soft=Mix(soft,Colors.Black,.05);
        Soft=Hex(soft);
        OnSoft="#FFFFFF";
        Edge=light?Soft:Hex(Mix(soft,accent,.32));
        Ink=Hex(accent);
        Fill=Hex(raw);
        OnFill=Foreground(raw);
        Hover=Hex(Mix(raw,OnFill=="#FFFFFF"?Colors.Black:Colors.White,.14));
    }
}

partial class PanelWindow {
    AccentPalette palette;
    static readonly string[] AccentNames={"Neutral","Blue","Violet","Mint","Gold","Rose"};
    static readonly string[] AccentValues=PanelOptions.AccentValues;
    sealed class PickerOwner:Forms.IWin32Window {
        public IntPtr Handle {get;private set;}
        public PickerOwner(Window window){Handle=new WindowInteropHelper(window).Handle;}
    }
    void OutlineControl(Border control){
        if(!palette.Outline)return;
        control.BorderBrush=Paint(Muted);
        control.BorderThickness=new Thickness(1);
    }
    void PickCustomColor(){
        using(var picker=new Forms.ColorDialog()){
            picker.FullOpen=true;
            picker.AnyColor=true;
            picker.Color=System.Drawing.ColorTranslator.FromHtml(palette.Fill);
            if(picker.ShowDialog(new PickerOwner(settingsWindow??this))!=Forms.DialogResult.OK)return;
            var c=picker.Color;
            opt.AccentColor=String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);
            opt.CustomAccent=true;
        }
        Change();
    }
    FrameworkElement AccentPicker(){
        var choices=new UniformGrid{Rows=1,Columns=AccentValues.Length+1};
        for(int i=0;i<=AccentValues.Length;i++){
            bool custom=i==AccentValues.Length;
            string value=custom?opt.AccentColor:AccentValues[i];
            bool customSelected=opt.CustomAccent||!AccentValues.Contains(opt.AccentColor);
            bool selected=custom?customSelected:!customSelected&&value==opt.AccentColor;
            string label=custom?"Custom accent color":AccentNames[i]+" accent";
            string hex=value.Length>0?value:AccentPalette.Neutral(Light);
            var swatch=new Grid{Width=26,Height=26};
            if(selected)swatch.Children.Add(new Ellipse{Stroke=Paint(Fg),StrokeThickness=1.3});
            var dot=new Ellipse{Width=19,Height=19,Fill=Paint(hex)};
            if(selected && palette.Outline){dot.Stroke=Paint(Muted);dot.StrokeThickness=1;}
            swatch.Children.Add(dot);
            if(custom && !selected){
                var rainbow=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
                string[] colors={"#C56628","#C53769","#7642BD","#286EC2","#0B9378"};
                for(int n=0;n<colors.Length;n++)
                    rainbow.GradientStops.Add(new GradientStop(((SolidColorBrush)Paint(colors[n])).Color,n/4.0));
                dot.Fill=rainbow;
                swatch.Children.Add(Symbol("M0,4 L8,4 M4,0 L4,8","#FFFFFF",1.6));
            }else if(selected){
                swatch.Children.Add(Symbol("M0,4 L3,7 9,0",AccentPalette.Foreground(((SolidColorBrush)dot.Fill).Color),1.65));
            }
            var button=Btn(swatch,label,()=>{if(custom)PickCustomColor();else{opt.AccentColor=value;opt.CustomAccent=false;Change();}});
            button.Width=Double.NaN;button.Height=30;
            Explain(button,custom?"Open the color picker to choose a custom accent. Current color "+palette.Fill+".":
                i==0?"Use a neutral accent for the controls and pin.":"Use "+AccentNames[i].ToLowerInvariant()+" for the controls and pin.");
            choices.Children.Add(button);
        }
        return choices;
    }
}
