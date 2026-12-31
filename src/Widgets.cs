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
    // Zero keeps the original width or lets the panel follow its content height.
    public int CustomWidth, CustomHeight;
    public bool HideEmptyWaiting=false;
    public string AccentColor="";
    public bool CustomAccent=false;
    public static readonly string[] AccentValues={"","#2463CB","#7446C9","#087C65","#A66808","#BA365F"};
    static readonly string[] OldAccents={"","#65AAFF","#A68AFF","#50C9A7","#E8B64B","#F47FA0"};
    public bool OnTop=true, Titles=true, Details=true, Finished=true, Preview=false, Sounds=false;
    // Only the provider, session ID and completion timestamp belong in preferences.
    public Dictionary<string,double> Dismissed=new Dictionary<string,double>();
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
        Rows=Range(Rows,3);Style=Range(Style,2);
        Dismissed=(Dismissed??new Dictionary<string,double>()).Where(p=>ValidKey(p.Key)&&ValidTime(p.Value))
            .OrderByDescending(p=>p.Value).Take(MaxDismissals).ToDictionary(p=>p.Key,p=>p.Value);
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
internal sealed class WidgetFolds {
    // Header clicks on automatic widgets last only until their content changes.
    readonly Dictionary<int,bool> temporary=new Dictionary<int,bool>();
    readonly Dictionary<int,HashSet<string>> requests=new Dictionary<int,HashSet<string>>();
    public void Reset(){
        temporary.Clear();
        requests.Clear();
    }
    public bool IsFolded(int n,PanelOptions options,SessionLists lists){
        if(!options.Automatic(n))return options.Folded.Contains(n);
        bool empty=(n==0?lists.Sessions:lists.Waiting).Count==0;
        var current=new HashSet<string>(lists.Waiting.Select(r=>String.Join("\n",r.agent,r.id,r.state,r.at.ToString("R",CultureInfo.InvariantCulture))));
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
        if(options.Automatic(n))temporary[n]=!currentlyFolded;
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
    }
    public IEnumerable<int> DisplayOrder(PanelOptions options){
        // Bring requests into view without rewriting the user's saved order.
        if(Waiting.Count>0 && (options.Has(0)||options.Has(1)))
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
    public Dictionary<int,List<Meter>> series=new Dictionary<int,List<Meter>>();
    public void Add(double pct,double mins,double reset,double at,bool historical=false) {
        if(at<=0||pct<0||pct>100||mins<=0||mins>530000||reset<=at||at>MonitorData.Now+90)return;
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
        public Row current;
        public bool background;
        public long length,write;
        public Sample tokens;
        public List<Meter> meters=new List<Meter>();
    }
    Dictionary<string,Run> runs=new Dictionary<string,Run>();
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
        // Windows can keep the last-write time unchanged while Codex holds the file open.
        recentFiles=paths.OrderByDescending(File.GetLastWriteTimeUtc).Take(32)
            .Concat(runs.Where(x=>!x.Value.background && x.Value.current!=null && now-x.Value.current.at<21600).Select(x=>x.Key))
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
        if(old!=null&&(old.background||old.write==fi.LastWriteTimeUtc.Ticks&&old.length==fi.Length))return old;
        var run=new Run {length=fi.Length,write=fi.LastWriteTimeUtc.Ticks};
        if(old==null||old.length<4096||fi.Length<old.length){
            using(var stream=Open(path)){
                var bytes=new byte[4096];
                string first=Encoding.UTF8.GetString(bytes,0,stream.Read(bytes,0,bytes.Length)).Split('\n')[0];
                if(first.Contains("\"session_meta\"") && Regex.IsMatch(first,"\"source\"\\s*:\\s*\\{\\s*\"subagent\"")){
                    run.background=true;runs[path]=run;return run;
                }
            }
        }
        if(old!=null&&fi.Length>=old.length){run.current=old.current;run.tokens=old.tokens;}
        double progress=0;
        foreach(string line in TailLines(path,768*1024)) {
            if(line.Length>180000 || !line.Contains("\"event_msg\""))continue;
            var e=PanelJson.Decode(line);
            if(Text(e,"type")!="event_msg")continue;
            double at=Seconds(Text(e,"timestamp"));if(at<1)continue;
            var p=Child(e,"payload");string kind=Text(p,"type");
            if(kind=="item_completed" || kind=="raw_response_completed")progress=at;
            if(kind=="token_count"){
                var counts=Child(Child(p,"info"),"last_token_usage");
                if(counts!=null&&Num(counts,"output_tokens")>0)
                    run.tokens=new Sample{at=at,input=Num(counts,"input_tokens"),output=Num(counts,"output_tokens")};
                var rates=Child(p,"rate_limits");
                if(rates==null || (Text(rates,"limit_id")!="" && Text(rates,"limit_id")!="codex"))continue;
                foreach(string key in new[]{"primary","secondary"}) {
                    var w=Child(rates,key);
                    if(w!=null&&Text(w,"used_percent")!="")run.meters.Add(new Meter{at=at,percent=Num(w,"used_percent"),minutes=Num(w,"window_minutes"),reset=Num(w,"resets_at")});
                }
                continue;
            }
            string state=null;
            switch(kind) {
                case "task_started":case "turn_started":case "user_message":case "exec_command_end":case "patch_apply_end":state="working";break;
                case "task_complete":case "turn_complete":state="yourTurn";break;
                case "turn_aborted":state="interrupted";break;
                case "exec_approval_request":case "apply_patch_approval_request":case "request_permissions":state="approval";break;
                case "request_user_input":case "elicitation_request":state="question";break;
                case "error":state="error";break;
            }
            if(state!=null)run.current=new Row{agent="codex",id=id,state=state,at=at};
        }
        // A long-running turn's start can already be outside the bounded read.
        // Never replace a permission prompt or infer completion from inactivity.
        if(progress>0 && (run.current==null || (progress>run.current.at && (run.current.state=="working" || run.current.state=="yourTurn" && progress-run.current.at>4))))
            run.current=new Row{agent="codex",id=id,at=progress,state="working"};
        runs[path]=run;return run;
    }
    void Codex(Board b,Account account,double now) {
        var byId=new Dictionary<string,Row>();
        Discover(now);
        foreach(var path in recentFiles) {
            string file=Path.GetFileNameWithoutExtension(path);
            if(file.Length<36)continue;
            string id=file.Substring(file.Length-36);
            if(!IsThread(id))continue;
            Run r;
            try {r=LoadRun(path,id);}catch(IOException){continue;}catch(UnauthorizedAccessException){continue;}
            foreach(var m in r.meters)account.Add(m.percent,m.minutes,m.reset,m.at);
            if(r.tokens!=null && (account.tokens==null || r.tokens.at>account.tokens.at))account.tokens=r.tokens;
            if(r.background)continue;
            if(r.current!=null && now-r.current.at<(r.current.blocked?86400:r.current.state=="working"?14400:21600)){
                var row=r.current;row.title=titles.ContainsKey(id)?titles[id]:"Codex session";
                byId[id]=row;
            }
        }
        if(DefaultCodexHome)foreach(string file in Files(dirs[0],"codex-*.json")){
            var o=Read(file);string id=Text(o,"sessionId");
            if(Text(o,"agent")!="codex"||!Valid(id))continue;
            var r=new Row{id=id,agent="codex",state=HookState(o),at=Num(o,"updated"),title=Clean(Text(o,"title"))};
            if(now-r.at>(r.blocked?86400:21600)) continue;
            if(r.title=="")r.title=titles.ContainsKey(id)?titles[id]:Project(o);
            if(r.state=="yourTurn"||r.state=="question")r.preview=Clean(Text(o,"detail"));
            Row existing;
            if(!byId.TryGetValue(id,out existing)||r.at>=existing.at)byId[id]=r;
        }
        b.rows.AddRange(byId.Values);
    }
    public Board Fetch(int selected) {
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
            Codex(b,acc,now);b.accounts.Add(acc);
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
