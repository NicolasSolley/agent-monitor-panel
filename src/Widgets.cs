using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using Obj=System.Collections.Generic.Dictionary<string,object>;

internal class PanelOptions {
    public static readonly string[] Names={"Sessions","Waiting on you","Status counts","Usage limits","Usage history","Token usage","Recent activity"};
    public static readonly string[] Hints={"Live status and session titles","Questions, approvals and errors","Working, needs you and done","Percent used and reset times","Limit history or recent token activity","Latest reported input and output","Last five status changes while open"};
    public int Agent=0, Theme=0, Width=1, Style=0, Rows=1, Limits=1;
    public bool DesktopMeters=true;
    public bool FrostedGlass=false,SquareCorners=false,HideWindowBorders=false;
    public bool HideWidgetTitles=false;
    public bool CollapseBetweenUpdates=false;
    public bool ShowActivityAge=false;
    // Zero keeps the original width or lets the panel follow its content height.
    public int CustomWidth, CustomHeight, HiddenTitlesHeight;
    // Hiding the title rows should not leave space for them. Fit content until
    // the user explicitly resizes this layout, keeping the other height intact.
    public int PreferredHeight => HideWidgetTitles ? HiddenTitlesHeight : CustomHeight;
    public void RememberHeight(int height) {
        if(HideWidgetTitles)HiddenTitlesHeight=height;
        else CustomHeight=height;
    }
    public bool HideEmptyWaiting=false;
    public string AccentColor="";
    public bool CustomAccent=false;
    public static readonly string[] AccentValues={"","#2463CB","#7446C9","#087C65","#A66808","#BA365F"};
    static readonly string[] OldAccents={"","#65AAFF","#A68AFF","#50C9A7","#E8B64B","#F47FA0"};
    public bool OnTop=true, Titles=true, Details=true, Finished=true, Preview=false, Sounds=false;
    // Only the provider, session ID and completion timestamp belong in preferences.
    public Dictionary<string,double> Dismissed=new Dictionary<string,double>();
    // Store only an opaque per-question identifier and its timestamp. Replace
    // this dictionary on write so an in-flight background poll has a stable view.
    public Dictionary<string,double> HiddenQuestions=new();
    const int MaxDismissals=256;
    const double TimestampTolerance=0.0005; // Half a millisecond for rounded Unix timestamps.
    public List<int> Order=new List<int>{0}, Folded=new List<int>(), AutoCollapse=new List<int>{1};
    public string Heading { get {return "Agent Monitor";} }
    public int Pixels { get {return CustomWidth>0?CustomWidth:Width==2?420:326;} }
    public int Cap { get {return new[]{3,6,12,999}[Rows];} }
    public bool Has(int n){return Order.Contains(n);}
    static string SessionKey(Row row){return row.agent+":"+row.id;}
    static bool ValidKey(string key){return Regex.IsMatch(key,@"\A(?:claude|codex):[a-zA-Z0-9_-]{1,128}\z");}
    static bool ValidTime(double at){return at>0&&double.IsFinite(at);}
    static bool ValidQuestionKey(string key)=>key is {Length:64} && key.All(Char.IsAsciiHexDigit);
    public bool DismissQuestion(Row row){
        if(row==null || !row.canDismissQuestion || !ValidQuestionKey(row.questionKey) ||
           !ValidTime(row.at) || HiddenQuestions.ContainsKey(row.questionKey))return false;
        var hidden=RecentQuestions(HiddenQuestions,MaxDismissals-1);
        hidden[row.questionKey]=row.at;
        HiddenQuestions=hidden;
        return true;
    }
    static Dictionary<string,double> RecentQuestions(Dictionary<string,double> saved,int limit){
        double cutoff=MonitorData.Now-86400;
        return (saved??new()).Where(p=>ValidQuestionKey(p.Key)&&ValidTime(p.Value)&&p.Value>cutoff)
            .OrderByDescending(p=>p.Value).Take(limit).ToDictionary(p=>p.Key,p=>p.Value);
    }
    public bool DismissDone(Row row){
        if(row==null||row.state!="yourTurn"||!ValidTime(row.at))return false;
        string key=SessionKey(row);
        if(!ValidKey(key))return false;
        if(Dismissed.TryGetValue(key,out var previous)){
            if(row.at<=previous+TimestampTolerance)return false;
        }else if(Dismissed.Count>=MaxDismissals){
            Dismissed.Remove(Dismissed.MinBy(pair=>pair.Value).Key);
        }
        Dismissed[key]=row.at;
        return true;
    }
    public bool ShowRow(Row row){
        if(row==null)return false;
        if(row.state!="yourTurn")return true;
        if(!Finished)return false;
        return !ValidTime(row.at)||!Dismissed.TryGetValue(SessionKey(row),out var at)||
               Math.Abs(row.at-at)>TimestampTolerance;
    }
    // Observe live state only. An older event cannot undo a later dismissal.
    public void Observe(Row row){
        if(row==null||Dismissed.Count==0||!ValidTime(row.at))return;
        string key=SessionKey(row);
        if(!Dismissed.TryGetValue(key,out var at)||row.at<at-TimestampTolerance)return;
        if(row.state=="working"||row.blocked||row.state=="interrupted"||
           (row.state=="yourTurn"&&row.at>at+TimestampTolerance))Dismissed.Remove(key);
    }
    public bool MoveWidget(int widget,int toIndex){
        int from=Order.IndexOf(widget);
        if(from<0 || toIndex<0 || toIndex>=Order.Count || from==toIndex)return false;
        Order.RemoveAt(from);
        Order.Insert(toIndex,widget);
        return true;
    }
    public static bool CanAutoCollapse(int n){return n==0||n==1;}
    public bool Automatic(int n){
        return CanAutoCollapse(n)&&(AutoCollapse.Contains(n)||(n==1&&(HideEmptyWaiting||!Has(1))));
    }
    static int Range(int n,int max){return n>=0&&n<=max?n:0;}
    void Check() {
        AccentColor=Regex.IsMatch(AccentColor??"", @"\A#[0-9a-fA-F]{6}\z")?AccentColor.ToUpperInvariant():"";
        int preset=Array.IndexOf(OldAccents,AccentColor);
        if(!CustomAccent && preset>0)AccentColor=AccentValues[preset];
        if(AccentColor=="")CustomAccent=false;
        Agent=Range(Agent,2);Theme=Range(Theme,1);
        // Keep saved Regular (1) and Wide (2) values. Map legacy Narrow (0) to Regular.
        Width=Width==2?2:1;
        if(CustomWidth<0)CustomWidth=0;
        if(CustomHeight<0)CustomHeight=0;
        if(HiddenTitlesHeight<0)HiddenTitlesHeight=0;
        Rows=Range(Rows,3);Style=Range(Style,2);
        Dismissed=(Dismissed??new Dictionary<string,double>()).Where(p=>ValidKey(p.Key)&&ValidTime(p.Value))
            .OrderByDescending(p=>p.Value).Take(MaxDismissals).ToDictionary(p=>p.Key,p=>p.Value);
        HiddenQuestions=RecentQuestions(HiddenQuestions,MaxDismissals);
        Limits=Limits==2?2:1; // Old Bars preferences now use adaptive Detailed gauges.
        Order=(Order??new List<int>()).Where(x=>x>=0&&x<Names.Length).Distinct().ToList();
        if(Order.Count==0)Order.Add(0);
        // Ignore stale saved folds for formerly automatic widgets before migrating their settings.
        var savedAuto=AutoCollapse??new List<int>{1};
        Folded=(Folded??new List<int>()).Where(x=>Has(x)&&!savedAuto.Contains(x)).Distinct().ToList();
        AutoCollapse=savedAuto.Where(CanAutoCollapse).Distinct().ToList();
    }
    public static PanelOptions Load(string root,int fallbackAgent=0){
        try {
            var file=new FileInfo(Path.Combine(root,"panel-settings.json"));
            if(!file.Exists||file.Length>2_097_152)return new PanelOptions{Agent=fallbackAgent};
            using var doc=JsonDocument.Parse(File.ReadAllText(file.FullName),new JsonDocumentOptions{MaxDepth=PanelJson.Fields.MaxDepth});
            var s=doc.RootElement.Deserialize<PanelOptions>(PanelJson.Fields);
            if(s==null)return new PanelOptions{Agent=fallbackAgent};
            if(!doc.RootElement.TryGetProperty("Agent",out _)||s.Agent<0||s.Agent>2)s.Agent=fallbackAgent;
            s.Check();return s;
        }catch{return new PanelOptions{Agent=fallbackAgent};}
    }
    public bool Save(string root){
        try{
            Directory.CreateDirectory(root);
            string path=Path.Combine(root,"panel-settings.json"),tmp=path+".tmp";
            File.WriteAllText(tmp,JsonSerializer.Serialize(this,PanelJson.Fields));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
            return true;
        } catch {return false;}
    }
}
internal enum TabStatus { Idle, Working, Done, NeedsYou }
// This is independent of the fold state of individual widgets. Only status
// transitions matter here, never the redraws for timers, tool logs or meters.
internal sealed class PanelFold {
    public const long ShowMilliseconds=10000;
    Dictionary<(string agent,string id),(string state,double at,string questionKey)> previous=new(),next=new();
    int agent=-1;
    bool automatic,manualOpen,manualClosed;
    long showUntil;
    public TabStatus Status {get;private set;}
    public bool NeedsAttention=>Status==TabStatus.NeedsYou;

    public void SetManual(bool collapse){
        manualOpen=!collapse;
        manualClosed=collapse;
    }
    public bool ShouldCollapse(PanelOptions options,IEnumerable<Row> rows,long now){
        bool baseline=agent!=options.Agent || automatic!=options.CollapseBetweenUpdates;
        if(baseline){
            agent=options.Agent;
            automatic=options.CollapseBetweenUpdates;
            manualOpen=manualClosed=false;
            showUntil=0;
        }
        bool changed=false,attention=false,working=false,allDone=true;
        next.Clear();
        foreach(var row in rows){
            if(!options.ShowRow(row))continue;
            bool pending=row.blocked || row.state=="unavailable";
            attention|=pending;
            working|=row.state=="working";
            allDone&=row.state=="yourTurn";
            var key=(row.agent,row.id);
            // Consecutive questions and short turns can share a state across polls.
            var status=(row.state,pending || row.state=="yourTurn"?row.at:0,row.questionKey);
            if(!baseline && (!previous.TryGetValue(key,out var old) || old!=status))changed=true;
            next[key]=status;
        }
        // A request takes priority even when another agent is working. Never
        // report completion for an empty list or a paused session.
        Status=attention?TabStatus.NeedsYou:working?TabStatus.Working:
            next.Count>0 && allDone?TabStatus.Done:TabStatus.Idle;
        (previous,next)=(next,previous);
        if(changed){
            manualClosed=false;
            showUntil=now+ShowMilliseconds;
        }
        return manualClosed || (automatic && !manualOpen && !NeedsAttention && now>=showUntil);
    }
}
internal enum WidgetView { Hidden, Collapsed, Expanded, ContentOnly }
internal sealed class WidgetFolds {
    // Header clicks on automatic widgets last only until their content changes.
    readonly Dictionary<int,bool> temporary=new Dictionary<int,bool>();
    readonly Dictionary<int,HashSet<string>> requests=new Dictionary<int,HashSet<string>>();
    public void Reset(){
        temporary.Clear();
        requests.Clear();
    }
    public WidgetView View(int n,PanelOptions options,SessionLists lists){
        if(options.HideWidgetTitles){
            // There is no expand button in this layout. Keep the saved folds for
            // when titles return and omit empty automatic sections entirely.
            if(options.Automatic(n) && (n==0?lists.Sessions:lists.Waiting).Count==0)return WidgetView.Hidden;
            return WidgetView.ContentOnly;
        }
        bool folded=IsFolded(n,options,lists);
        if(n==1 && options.HideEmptyWaiting && lists.Waiting.Count==0)return WidgetView.Hidden;
        if(folded)return WidgetView.Collapsed;
        if(n==0 && options.Order.Count==1 && lists.Waiting.Count==0 && !options.Automatic(n))
            return WidgetView.ContentOnly;
        return WidgetView.Expanded;
    }
    public bool IsFolded(int n,PanelOptions options,SessionLists lists){
        // A saved manual fold should never conceal a new request. Keep a click
        // to fold the current set effective until a different request arrives.
        if(!options.Automatic(n) && (n!=1 || lists.Waiting.Count==0)){
            if(n==1){requests.Remove(n);temporary.Remove(n);}
            return options.Folded.Contains(n);
        }
        bool empty=(n==0?lists.Sessions:lists.Waiting).Count==0;
        var current=new HashSet<string>(lists.Waiting.Select(r=>String.Join("\n",r.agent,r.id,r.state,r.questionKey,r.at.ToString("R",CultureInfo.InvariantCulture))));
        HashSet<string> previous;
        if(requests.TryGetValue(n,out previous)&&!current.IsSubsetOf(previous))temporary.Remove(n);
        requests[n]=current;
        bool folded;
        if(!temporary.TryGetValue(n,out folded))return empty;
        // Once the default matches the override, resume automatic behavior.
        if(folded==empty)temporary.Remove(n);
        return folded;
    }
    public void Toggle(int n,PanelOptions options,bool currentlyFolded){
        if(options.Automatic(n) || n==1 && requests.TryGetValue(1,out var pending) && pending.Count>0)
            temporary[n]=!currentlyFolded;
        else if(currentlyFolded)options.Folded.Remove(n);
        else if(!options.Folded.Contains(n))options.Folded.Add(n);
    }
}
// Widget badges and their lists use the same filtered rows.
internal sealed class SessionLists {
    public readonly List<Row> Sessions=new List<Row>();
    public readonly List<Row> Waiting=new List<Row>();
    public SessionLists(PanelOptions options,IEnumerable<Row> rows){
        foreach(var row in rows){
            if(!options.ShowRow(row))continue;
            if(row.blocked)Waiting.Add(row);
            else Sessions.Add(row);
        }
        // Only order the Sessions widget. Waiting keeps its request priority
        // and Recent activity still follows event times.
        Sessions.Sort((a,b)=>{
            int finished=(a.state=="yourTurn").CompareTo(b.state=="yourTurn");
            if(finished!=0)return finished;
            int agent=String.CompareOrdinal(a.agent,b.agent);
            return agent!=0?agent:String.CompareOrdinal(a.id,b.id);
        });
    }
    public IEnumerable<int> DisplayOrder(PanelOptions options){
        // Bring requests into view without rewriting the user's saved order.
        if(Waiting.Count>0)
            return new[]{1}.Concat(options.Order.Where(n=>n!=1));
        return options.Order;
    }
}
internal class Sample {
    public double at,input,output;
    public string model="";
}
internal class Meter {
    public double percent,minutes,reset,at;
    public string Label {get{return minutes==300?"5 hours":minutes==10080?"Week":minutes>=1440?(minutes/1440).ToString("0.#")+" days":minutes>=60?(minutes/60).ToString("0.#")+" hours":minutes+" min";}}
    public double DisplayPercent {get{return Math.Round(percent,MidpointRounding.AwayFromZero);}}
    public string Color(bool light) {
        if(DisplayPercent>=90)return light?"#C42A3F":"#FF6F77";
        if(DisplayPercent>=50)return light?"#C18B00":"#FBD052";
        return light?"#1867CD":"#59AAFF";
    }
}
internal class Account {
    public string name;
    public Sample tokens;
    public List<Sample> recent=new List<Sample>();
    public List<Meter> limits=new List<Meter>();
    public bool fiveHourSeen;
    public List<(string label,Meter reading)> VisibleLimits(double now) {
        var visible=limits.Where(m=>m.reset>now).OrderBy(m=>m.minutes)
            .Select(m=>(label:m.minutes==300?"5h":m.Label,reading:m)).ToList();
        if(name=="Claude" && fiveHourSeen && !visible.Any(w=>w.reading.minutes==300))
            visible.Insert(0,("5h",null));
        return visible;
    }
    public Dictionary<int,List<Meter>> series=new Dictionary<int,List<Meter>>();
    public void Add(double pct,double mins,double reset,double at,bool historical=false) {
        if(at<=0||!double.IsFinite(pct)||pct<0||pct>100||mins<=0||mins>530000||reset<=at||at>MonitorData.Now+90)return;
        Meter m=new Meter{percent=pct,minutes=mins,reset=reset,at=at};
        var prior=limits.FirstOrDefault(x=>x.minutes==mins);
        if(!historical && reset>MonitorData.Now && (prior==null||prior.at<at)){if(prior!=null)limits.Remove(prior);limits.Add(m);}
        if(at<MonitorData.Now-86400)return;
        int k=(int)mins;
        if(!series.ContainsKey(k))series[k]=new List<Meter>();
        series[k].Add(m);
    }
}
internal class Board {
    public List<Row> rows=new List<Row>();
    public List<Account> accounts=new List<Account>();
}
internal partial class MonitorData {
    readonly string codex;
    Sample claudeSample;
    readonly Dictionary<string,Sample> samples=new Dictionary<string,Sample>();
    static Sample ClaudeTokens(Obj usage,Obj msg,double time) {
        return new Sample{at=time,input=Num(usage,"input_tokens")+Num(usage,"cache_read_input_tokens")+Num(usage,"cache_creation_input_tokens"),output=Num(usage,"output_tokens"),model=Clean(Text(msg,"model"))};
    }
    static Obj Child(Obj o,string k){object v;return o!=null&&o.TryGetValue(k,out v)?v as Obj:null;}
    static double Seconds(string stamp){
        DateTimeOffset when;
        return DateTimeOffset.TryParse(stamp,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out when)?(when.UtcDateTime-epoch).TotalSeconds:0;
    }
    public static bool IsThread(string id){return Regex.IsMatch(id??"",@"\A[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}\z");}
    static IEnumerable<string> TailLines(string file,int max){
        try {
            using(var f=Open(file)){
                bool cut=f.Length>max;
                if(cut)f.Seek(-max,SeekOrigin.End);
                byte[] b=new byte[Math.Min((long)max,f.Length)];
                int read=0,n;
                while(read<b.Length && (n=f.Read(b,read,b.Length-read))>0)read+=n;
                return Encoding.UTF8.GetString(b,0,read).Split('\n').Skip(cut?1:0);
            }
        }catch{return new string[0];}
    }
    class Run {
        public Row activity;
        public readonly ReviewHistory reviews=new();
        public readonly List<CodexPrompt> prompts=new List<CodexPrompt>();
        public Row Current(IReadOnlyDictionary<string,double> hidden=null){
            // Keep the source queue intact. Hiding one question must expose
            // the next live request or the real state of this same session.
            Row blocking=null,question=null,inferred=null;
            foreach(var p in prompts){
                if(p.row.canDismissQuestion && hidden?.ContainsKey(p.row.questionKey)==true)continue;
                if(p.row.state=="approval")return p.row;
                if(p.prose)inferred??=p.row;
                else if(p.deferred)question??=p.row;
                else blocking??=p.row;
            }
            return blocking??question??inferred??activity;
        }
        public bool background;
        public long length,write,offset;
        public Sample tokens;
        public List<Meter> meters=new List<Meter>();
    }
    Dictionary<string,Run> runs=new Dictionary<string,Run>();
    // File modification times can stay frozen for the lifetime of an open rollout.
    // Cache a small header/tail probe so a restart can also find a long-running chat.
    sealed record Rollout(long length,long write,bool background,double activity);
    readonly Dictionary<string,Rollout> rollouts=new();
    Rollout InspectRollout(string path,double now){
        var fi=new FileInfo(path);
        long length=fi.Length,write=fi.LastWriteTimeUtc.Ticks;
        if(rollouts.TryGetValue(path,out var old)&&old.length==length&&old.write==write)return old;
        using var stream=Open(path);
        byte[] bytes=new byte[8192];
        bool background;
        if(old!=null&&old.length>=4096&&length>old.length)background=old.background;
        else {
            int n=stream.ReadAtLeast(bytes.AsSpan(0,4096),4096,false);
            string first=Encoding.UTF8.GetString(bytes,0,n).Split('\n')[0];
            background=first.Contains("\"session_meta\"") && Regex.IsMatch(first,"\"source\"\\s*:\\s*\\{\\s*\"subagent\"");
        }
        stream.Position=Math.Max(0,length-bytes.Length);
        int size=stream.ReadAtLeast(bytes,bytes.Length,false);
        double activity=(fi.LastWriteTimeUtc-epoch).TotalSeconds;
        // Only trust timestamps on complete top-level records, never a string in tool output.
        foreach(string line in Encoding.UTF8.GetString(bytes,0,size).Split('\n').Skip(length>bytes.Length?1:0).Reverse()){
            if(line.Length<20)continue;
            double at=Seconds(Text(PanelJson.Decode(line),"timestamp"));
            if(at>0&&at<=now+90){activity=at;break;}
        }
        return rollouts[path]=new Rollout(length,write,background,activity);
    }
    string[] recentFiles=new string[0];
    Dictionary<string,string> titles=new Dictionary<string,string>();
    double scanned;
    void Discover(double now) {
        if(codex==null||now-scanned<8)return;
        scanned=now;
        var paths=new List<string>();
        var days=new HashSet<string>();
        for(int i=0;i<9;i++){
            days.Add(DateTime.Now.AddDays(-i).ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
            days.Add(DateTime.UtcNow.AddDays(-i).ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
        }
        foreach(var d in days)paths.AddRange(Files(Path.Combine(codex,"sessions",d),"rollout-*.jsonl"));
        foreach(var path in rollouts.Keys.Except(paths).ToArray())rollouts.Remove(path);
        foreach(var path in paths){
            try { InspectRollout(path,now); }catch(IOException){}catch(UnauthorizedAccessException){}
        }
        // Workers report the same plan limits, but must not crowd out visible sessions.
        recentFiles=rollouts.GroupBy(x=>x.Value.background)
            .SelectMany(group=>group.OrderByDescending(x=>x.Value.activity).Take(32).Select(x=>x.Key))
            .Concat(runs.Where(x=>rollouts.ContainsKey(x.Key) && x.Value.Current() is Row r && now-r.at<(r.blocked?86400:21600)).Select(x=>x.Key))
            .Distinct().ToArray();
        foreach(var path in runs.Keys.Except(recentFiles).ToArray())runs.Remove(path);
        titles.Clear();
        foreach(string line in TailLines(Path.Combine(codex,"session_index.jsonl"),512000)){
            var o=PanelJson.Decode(line);string id=Text(o,"id");
            if(IsThread(id))titles[id]=Clean(Text(o,"thread_name"));
        }
    }
    Run LoadRun(string path,string id) {
        var fi=new FileInfo(path);Run old;
        runs.TryGetValue(path,out old);
        if(old!=null&&old.write==fi.LastWriteTimeUtc.Ticks&&old.length==fi.Length)return old;
        // A newly created file can still be empty on the first scan.
        bool background=rollouts[path].length<4096?InspectRollout(path,Now).background:rollouts[path].background;
        var run=old!=null && fi.Length>old.length && old.background==background?old:new Run{background=background};
        foreach(var e in CodexEvents(path,run,fi.Length)) {
            double at=Seconds(Text(e,"timestamp"));if(at<1)continue;
            var p=Child(e,"payload");string kind=Text(p,"type");
            if(run.background && (Text(e,"type")!="event_msg" || kind!="token_count"))continue;
            if(Text(e,"type")=="response_item"){
                CodexResponse(run,id,p,kind,at);
                continue;
            }
            if(kind=="token_count"){
                var counts=Child(Child(p,"info"),"last_token_usage");
                if(!run.background&&counts!=null&&Num(counts,"output_tokens")>0)
                    run.tokens=new Sample{at=at,input=Num(counts,"input_tokens"),output=Num(counts,"output_tokens")};
                var rates=Child(p,"rate_limits");
                if(rates==null || (Text(rates,"limit_id")!="" && Text(rates,"limit_id")!="codex"))continue;
                foreach(string key in new[]{"primary","secondary"}) {
                    var w=Child(rates,key);
                    if(w!=null && double.TryParse(Text(w,"used_percent"),NumberStyles.Float,CultureInfo.InvariantCulture,out double percent))
                        run.meters.Add(new Meter{at=at,percent=percent,minutes=Num(w,"window_minutes"),reset=Num(w,"resets_at")});
                }
                if(run.meters.Count>1024)run.meters.RemoveRange(0,128);
            }else CodexEvent(run,id,p,kind,at);
        }
        run.length=fi.Length;run.write=fi.LastWriteTimeUtc.Ticks;
        runs[path]=run;return run;
    }
    void Codex(Board b,Account account,double now,IReadOnlyDictionary<string,double> hiddenQuestions) {
        var byId=new Dictionary<string,Row>();
        var foreground=new Dictionary<string,ReviewHistory>();
        Discover(now);
        foreach(var path in recentFiles) {
            string file=Path.GetFileNameWithoutExtension(path);
            if(file.Length<36)continue;
            string id=file.Substring(file.Length-36);
            if(!IsThread(id))continue;
            Run r;
            try {r=LoadRun(path,id);}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
            foreach(var m in r.meters)account.Add(m.percent,m.minutes,m.reset,m.at);
            if(r.background)continue;
            foreground[id]=r.reviews;
            if(r.tokens!=null && (account.tokens==null || r.tokens.at>account.tokens.at))account.tokens=r.tokens;
            r.prompts.RemoveAll(x=>now-x.row.at>=86400);
            var row=r.Current(hiddenQuestions);
            if(row!=null && now-row.at<(row.blocked?86400:row.state=="working"?14400:21600)){
                row.title=titles.ContainsKey(id)?titles[id]:"Codex session";
                byId[id]=row;
            }
        }
        if(DefaultCodexHome)foreach(string file in Files(dirs[0],"codex-*.json")){
            var o=Read(file);string id=Text(o,"sessionId");
            if(Text(o,"agent")!="codex"||!Valid(id))continue;
            var (state,preview)=HookStatus(o);
            var r=new Row{id=id,agent="codex",state=state,preview=preview,at=Num(o,"updated"),title=Clean(Text(o,"title"))};
            if(now-r.at>(r.blocked?86400:21600)) continue;
            if(r.state=="approval" && foreground.TryGetValue(id,out var history) && history.PastTurn(r.at))continue;
            if(r.title=="")r.title=titles.ContainsKey(id)?titles[id]:Project(o);
            Row existing;
            if(byId.TryGetValue(id,out existing)){
                if(r.at<existing.at)continue;
                // A generic hook may describe a different tool in this same turn.
                if((existing.state is "question" or "approval" or "input") && r.state!="error" &&
                    (FallbackState(Text(o,"state")) is "working" or "yourTurn" or "idle"))continue;
            }
            byId[id]=r;
        }
        DesktopReviews(byId,foreground,now);
        b.rows.AddRange(byId.Values);
    }
    public Board Fetch(int selected,IReadOnlyDictionary<string,double> hiddenQuestions=null) {
        var b=new Board();var now=Now;
        if(selected!=1){
            b.rows.AddRange(Poll());
            if(samples.Count>512 || samples.Values.Any(s=>now-s.at>86400)){
                foreach(string k in samples.OrderByDescending(x=>x.Value.at).Where((x,i)=>i>=512||now-x.Value.at>86400).Select(x=>x.Key).ToList())samples.Remove(k);
            }
            if(claudeSample!=null && now-claudeSample.at>86400)claudeSample=null;
            b.accounts.Add(new Account{name="Claude",tokens=claudeSample,recent=samples.Values.OrderByDescending(x=>x.at).Take(32).Reverse().ToList()});
        }
        if(selected!=0){
            var acc=new Account{name="Codex"};
            Codex(b,acc,now,hiddenQuestions);b.accounts.Add(acc);
        }
        var root=Path.Combine(local,"AgentMonitor");
        var snapshot=Read(Path.Combine(root,"snapshot.json"));
        var history=Read(Path.Combine(root,"history.json"));
        foreach(var a in b.accounts){
            string agent=a.name.ToLowerInvariant();
            // The shared snapshot carries no config-directory identity.
            if(agent=="claude"?!DefaultClaudeHome:!DefaultCodexHome)continue;
            var usage=Child(snapshot,agent);
            foreach(string k in new[]{"fiveHour","week"}){
                var w=Child(usage,k);
                if(w!=null && Text(w,"percent")!="")a.Add(Num(w,"percent"),k=="fiveHour"?300:10080,Num(w,"resetsAt"),Num(usage,"fetchedAt"));
            }
            object v;
            if(history!=null&&history.TryGetValue(agent,out v)&&v is object[]){
                foreach(var triple in ((object[])v).OfType<object[]>()){
                    if(triple.Length==3)try{
                        var t=Convert.ToDouble(triple[0]);
                        if(t>=now-86400&&t<=now+1 && triple[1]!=null)
                           a.Add(Convert.ToDouble(triple[1]),300,t+0.001,t,true);
                    }catch{}
                }
            }
            a.limits=a.limits.OrderBy(x=>x.minutes).ToList();
        }
        b.rows=b.rows.OrderBy(r=>r.rank).ThenByDescending(r=>r.at).ToList();
        return b;
    }
}
