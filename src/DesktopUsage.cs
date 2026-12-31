using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Text.Json;
using System.Windows.Automation;

// Read Claude Desktop's own accessibility controls. A minimized window can
// expose the other meter via its usage dropdown. Never send mouse or key input.
internal sealed class DesktopUsage {
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static bool InBackground(IntPtr hwnd)=>IsIconic(hwnd) && GetForegroundWindow()!=hwnd;
    internal sealed class RefreshGate {
        long instance;
        double next;
        bool minimized;
        public bool Due(long key,bool inBackground,bool missing,double now,bool canOpen=true){
            if(instance!=key){instance=key;minimized=false;next=0;}
            bool settled=inBackground && minimized;
            minimized=inBackground;
            if(!missing){next=now+60;return false;}
            if(!canOpen || !settled || now<next)return false;
            next=now+60;
            return true;
        }
    }
    readonly RefreshGate refresh=new RefreshGate();
    static readonly CultureInfo English=CultureInfo.GetCultureInfo("en-US");
    static readonly DateTime Epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    readonly List<Meter> readings=new List<Meter>();
    readonly List<Meter> history=new List<Meter>();
    double nextCheck, lastFiveHour;
    long instance;
    Task<Reading> pending;
    sealed class Reading {
        public long instance;
        public List<Meter> values=new List<Meter>();
    }
    // The usage button can still open both gauges while its own reset time is stale.
    internal static bool IsUsageButton(string label) =>
        !String.IsNullOrEmpty(label) && label.Length<=210 &&
        Regex.IsMatch(label,@"^Usage:\s*(5[-‑ ]hour limit|Weekly\s*[·•]\s*all models):", RegexOptions.IgnoreCase);

    internal static Meter ParseButton(string label,DateTime nowLocal){
        if(String.IsNullOrEmpty(label) || label.Length>210)return null;
        var match=Regex.Match(label,@"^Usage:\s*([^:]+):\s*(\d{1,3}(?:\.\d+)?)%\s*,\s*(Resets\s+.+)$",RegexOptions.IgnoreCase);
        double value;
        if(!match.Success || !Double.TryParse(match.Groups[2].Value,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value))return null;
        return ParseMeter(match.Groups[1].Value,value,match.Groups[3].Value,nowLocal);
    }
    internal static Meter ParseMeter(string label,double percent,string resetText,DateTime nowLocal){
        if(String.IsNullOrWhiteSpace(label)||String.IsNullOrWhiteSpace(resetText)||Double.IsNaN(percent)||percent<0||percent>100)return null;
        int minutes;
        if(Regex.IsMatch(label,@"^5[-‑ ]hour limit$",RegexOptions.IgnoreCase))minutes=300;
        else if(Regex.IsMatch(label,@"^Weekly\s*[·•]\s*all models$",RegexOptions.IgnoreCase))minutes=10080;
        else return null;
        var reset=Regex.Match(resetText,@"^Resets\s+(?:(Sun|Mon|Tue|Wed|Thu|Fri|Sat)\s+)?(?:at\s+)?(\d{1,2}:\d{2}(?:\s*[AP]M)?)$",RegexOptions.IgnoreCase);
        if(!reset.Success)return null;
        DateTime clock;
        if(!DateTime.TryParseExact(Regex.Replace(reset.Groups[2].Value,@"\s",""),new[]{"h:mmtt","hh:mmtt","H:mm","HH:mm"},English,DateTimeStyles.NoCurrentDateDefault,out clock))return null;
        var day=reset.Groups[1].Value;
        DateTime target=nowLocal.Date+clock.TimeOfDay;
        if(day.Length>0){
            int i=Array.FindIndex(English.DateTimeFormat.AbbreviatedDayNames,x=>String.Equals(day,x,StringComparison.OrdinalIgnoreCase));
            if(i<0)return null;
            target=target.AddDays((i-(int)nowLocal.DayOfWeek+7)%7);
            if(target<=nowLocal)target=target.AddDays(7);
        }else if(target<=nowLocal)target=target.AddDays(1);
        var at=(nowLocal.ToUniversalTime()-Epoch).TotalSeconds;
        var end=(target.ToUniversalTime()-Epoch).TotalSeconds;
        if(end<=at||end-at>minutes*60+60)return null;
        return new Meter{at=at,reset=end,percent=percent,minutes=minutes};
    }
    static Condition IsType(ControlType type){
        return new PropertyCondition(AutomationElement.ControlTypeProperty,type);
    }
    static Condition Named(string name){
        return new PropertyCondition(AutomationElement.NameProperty,name);
    }
    static void ReadMeters(AutomationElement usage,Reading result){
        var now=DateTime.Now;
        if(usage!=null){
            string reset="";
            foreach(AutomationElement e in usage.FindAll(TreeScope.Descendants,Condition.TrueCondition)){
                var label=e.Current.Name??"";
                if(label.StartsWith("Resets ",StringComparison.OrdinalIgnoreCase)){reset=label;continue;}
                if(ParseMeter(label,0,reset,now)==null)continue;
                object pattern;
                double percent;
                if(e.TryGetCurrentPattern(RangeValuePattern.Pattern,out pattern)){
                    var range=((RangeValuePattern)pattern).Current;
                    if(range.Maximum<=range.Minimum)continue;
                    percent=100*(range.Value-range.Minimum)/(range.Maximum-range.Minimum);
                }else if(e.TryGetCurrentPattern(ValuePattern.Pattern,out pattern)){
                    if(!double.TryParse(((ValuePattern)pattern).Current.Value.TrimEnd('%'),NumberStyles.Number,CultureInfo.InvariantCulture,out percent))continue;
                }else continue;
                var m=ParseMeter(label,percent,reset,now);
                if(m!=null){
                    result.values.RemoveAll(previous=>previous.minutes==m.minutes);
                    result.values.Add(m);
                }
                reset="";
            }
        }
    }
    static void RefreshMinimized(IntPtr handle,AutomationElement window,AutomationElement button,Reading result){
        if(!InBackground(handle) || !button.Current.IsEnabled ||
           !button.TryGetCurrentPattern(ExpandCollapsePattern.Pattern,out var pattern))return;
        var menu=(ExpandCollapsePattern)pattern;
        if(menu.Current.ExpandCollapseState!=ExpandCollapseState.Collapsed ||
           window.FindFirst(TreeScope.Descendants,Named("Usage limits"))!=null || !InBackground(handle))return;
        menu.Expand();
        try{
            // The minimized accessibility tree can update late. Only this
            // worker waits. Session and approval checks continue independently.
            for(int i=0;i<8 && InBackground(handle);i++){
                Thread.Sleep(150);
                var usage=window.FindFirst(TreeScope.Descendants,Named("Usage limits"));
                if(usage==null)continue;
                ReadMeters(usage,result);
                if(result.values.Count==2)break;
            }
        }finally{
            // Never touch a menu after the user has restored the window.
            if(menu.Current.ExpandCollapseState==ExpandCollapseState.Expanded &&
               InBackground(handle))menu.Collapse();
        }
    }
    Reading ReadWindow(IntPtr handle,long key){
        var result=new Reading{instance=key};
        var window=AutomationElement.FromHandle(handle);
        var usage=window.FindFirst(TreeScope.Descendants,Named("Usage limits"));
        ReadMeters(usage,result);
        AutomationElement candidate=null;
        int matches=0;
        if(result.values.Count<2){
            var now=DateTime.Now;
            var sidebars=window.FindAll(TreeScope.Descendants,Named("Sidebar"));
            foreach(AutomationElement sidebar in sidebars){
                foreach(AutomationElement button in sidebar.FindAll(TreeScope.Descendants,IsType(ControlType.Button))){
                    string label=button.Current.Name;
                    if(!IsUsageButton(label))continue;
                    candidate=button;
                    matches++;
                    var m=ParseButton(label,now);
                    if(m!=null && !result.values.Any(x=>x.minutes==m.minutes))result.values.Add(m);
                }
            }
        }
        if(refresh.Due(key,InBackground(handle),result.values.Count<2,MonitorData.Now,
                       usage==null && matches==1 && candidate.Current.IsEnabled)){
            try{RefreshMinimized(handle,window,candidate,result);}
            catch(ElementNotAvailableException){}
            catch(InvalidOperationException){}
            catch(COMException){}
        }
        return result;
    }
    Reading ReadDesktop(){
        var result=new Reading();
        try {
            using(var current=Process.GetCurrentProcess()){
                foreach(var process in Process.GetProcessesByName("Claude"))using(process)try{
                    if(process.SessionId!=current.SessionId)continue;
                    var handle=process.MainWindowHandle;
                    if(handle==IntPtr.Zero)continue;
                    long key=process.StartTime.ToUniversalTime().Ticks;
                    result.instance=key;
                    var found=ReadWindow(handle,key);
                    if(found.values.Count>0)return found;
                }catch(Exception){}
            }
        }catch(Exception){}
        return result;
    }
    // Store only the two measurements, reset and observation times, and the
    // app start timestamp. Never reuse measurements across desktop restarts.
    internal sealed class Stored {
        public long instance;
        public Meter[] meters;
        public double lastFiveHour;
    }
    internal static List<Meter> Load(string root,long key,double now) => Load(root,key,now,out _);
    internal static List<Meter> Load(string root,long key,double now,out double lastFiveHour) {
        lastFiveHour=0;
        var answer=new List<Meter>();
        try {
            var file=new FileInfo(Path.Combine(root,"panel-usage.json"));
            if(key<=0||!file.Exists||file.Length>8192)return answer;
            var previous=JsonSerializer.Deserialize<Stored>(File.ReadAllText(file.FullName),PanelJson.Fields);
            if(previous==null||key!=previous.instance||previous.meters==null)return answer;
            if(previous.lastFiveHour>0 && previous.lastFiveHour<=now+5 && previous.lastFiveHour>=now-86400)
                lastFiveHour=previous.lastFiveHour;
            foreach(var m in previous.meters){
                if(m==null||!double.IsFinite(m.reset)||!double.IsFinite(m.at)||!double.IsFinite(m.percent)||
                   m.reset<=m.at||m.at>now+5||m.at<now-86400||m.percent<0||m.percent>100||
                   (m.minutes!=300&&m.minutes!=10080)||m.reset-m.at>m.minutes*60+60)continue;
                if(m.minutes==300)lastFiveHour=Math.Max(lastFiveHour,m.at);
                if(m.reset>now && !answer.Any(x=>x.minutes==m.minutes))answer.Add(m);
            }
        }catch(Exception){}
        return answer;
    }
    internal static void Save(string root,long key,List<Meter> values,double lastFiveHour=0){
        try{
            Directory.CreateDirectory(root);
            string file=Path.Combine(root,"panel-usage.json"),temp=file+".tmp";
            var data=new Stored{instance=key,meters=values.ToArray(),lastFiveHour=lastFiveHour};
            File.WriteAllText(temp,JsonSerializer.Serialize(data,PanelJson.Fields));
            if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
        }catch(Exception){}
    }
    // An unresponsive desktop must never delay session/approval tracking.
    public void Merge(Board board,string root){
        var account=board.accounts.FirstOrDefault(x=>x.name=="Claude");
        if(account==null)return;
        double now=MonitorData.Now;
        if(pending!=null && pending.IsCompleted){
            var found=pending.Status==TaskStatus.RanToCompletion?pending.Result:null;
            pending=null;
            if(found!=null && found.instance!=0){
                if(instance!=found.instance){
                    instance=found.instance;readings.Clear();history.Clear();readings.AddRange(Load(root,instance,now,out lastFiveHour));
                }
                bool save=false;
                foreach(var value in found.values){
                    if(value.reset<=now)continue;
                    if(value.minutes==300)lastFiveHour=value.at;
                    var old=readings.FirstOrDefault(x=>x.minutes==value.minutes);
                    if(old!=null && old.percent==value.percent && old.reset==value.reset && value.at-old.at<60)continue;
                    if(old!=null && (old.percent!=value.percent || old.reset!=value.reset ||
                        !history.Any(x=>x.minutes==value.minutes && old.at-x.at<300)))history.Add(old);
                    readings.RemoveAll(x=>x.minutes==value.minutes);
                    readings.Add(value);save=true;
                }
                if(save)Save(root,instance,readings.Where(m=>m.reset>now).ToList(),lastFiveHour);
            }
        }
        if(pending==null && now>=nextCheck){
            nextCheck=now+3;
            pending=Task.Run(()=>ReadDesktop());
        }
        readings.RemoveAll(m=>m.reset<=now||m.at<now-86400);
        history.RemoveAll(m=>m.at<now-86400);
        if(history.Count>720)history.RemoveRange(0,history.Count-720);
        // Preserve the slot across resets without reusing expired usage or assuming 0%.
        account.fiveHourSeen=lastFiveHour>0 && lastFiveHour>=now-86400;
        foreach(var m in history)account.Add(m.percent,m.minutes,m.reset,m.at,true);
        foreach(var m in readings)account.Add(m.percent,m.minutes,m.reset,m.at);
        account.limits=account.limits.OrderBy(m=>m.minutes).ToList();
    }
}
