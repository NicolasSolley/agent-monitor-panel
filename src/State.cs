// Local session events and status detection. See LICENSE for the MIT notice.
using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Obj = System.Collections.Generic.Dictionary<string,object>;

internal sealed class Row {
    public string id="",host="",title="",state="idle",detail="",agent="claude",preview="";
    // Present only for individually dismissible async questions in Codex.
    public string questionKey="";
    public bool canDismissQuestion=>agent=="codex" && state=="question" && questionKey.Length>0;
    public string source { get { return agent=="codex"?"Codex":"Claude"; } }
    public double at;
    public bool stopSummary;
    public int pid;
    public bool blocked { get { return state=="approval" || state=="question" || state=="plan" || state=="input" || state=="error"; } }
    public int rank { get { return blocked?0:state=="working"?1:state=="yourTurn"?2:3; } }
    public string label { get {
        switch(state) {
            case "approval":return "Needs approval";
            case "question":return "Question for you";
            case "plan":return "Review plan";
            case "input":return "Needs your input";
            case "working":return "Working";
            case "yourTurn":return "Done";
            case "error":return "Stopped with an error";
            case "interrupted":return "Paused";
            case "unavailable":return "Status unavailable";
            default:return "Standing by";
        }
    } }
    public string color {get{return state=="error"?"#FF918A":blocked?"#FFBE72":state=="working"?"#89C4FF":state=="yourTurn"?"#7EDBB5":"#A7ABB6";}}
    public string key {get{return String.Join("\n",agent,id,host,title,state,detail,preview,questionKey,at.ToString(CultureInfo.InvariantCulture));}}
}

internal partial class MonitorData {
    static readonly DateTime epoch = new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
    public static double Now {get{return (DateTime.UtcNow-epoch).TotalSeconds;}}
    readonly string claude, local;
    internal string CodexHooksFile { get { return codex==null?null:Path.Combine(codex,"hooks.json"); } }
    internal bool DefaultCodexHome { get; private set; }
    internal bool DefaultClaudeHome { get; private set; }
    internal bool InvalidClaudePath { get { return claude==null; } }
    internal bool InvalidCodexPath { get { return codex==null; } }
    readonly string[] dirs;
    readonly bool fixture;
    readonly Dictionary<string, Tail> cache = new Dictionary<string, Tail>();
    class Tail {
        public string path;
        public long len,stamp,jobOffset;
        public Row data;
        public readonly Dictionary<string,Row> prompts=new Dictionary<string,Row>();
        public double searched,lastJobNotice;
        public bool manuallyStopped,hasCurrentEvent;
        public readonly Dictionary<string,double> jobs=new Dictionary<string,double>();
    }
    // Resolve each provider in the caller's Windows profile. An unsupported
    // override must never turn into a lookup relative to the checkout.
    static string ConfigDirectory(string home,string standardName,string custom) {
        if(String.IsNullOrWhiteSpace(custom))return Path.Combine(home,standardName);
        try{
            var path=custom.Trim().Replace('/','\\');
            if(path.StartsWith(@"~\"))path=Path.Combine(home,path.Substring(2));
            if(path.StartsWith(@"%USERPROFILE%\",StringComparison.OrdinalIgnoreCase))
                path=Path.Combine(home,path.Substring(@"%USERPROFILE%\".Length));
            if(!Regex.IsMatch(path,@"^[A-Za-z]:\\"))return null;
            string full=Path.GetFullPath(path);
            return full.Length>3?full.TrimEnd('\\'):full;
        }catch(ArgumentException){}catch(NotSupportedException){}catch(IOException){}
        return null;
    }
    public MonitorData(string home,string localDir,bool testing)
        :this(home,localDir,testing,
              testing?null:Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),
              testing?null:Environment.GetEnvironmentVariable("CODEX_HOME")) {}
    public MonitorData(string home,string localDir,bool testing,string claudeConfigDirectory,string codexHome) {
        local=localDir; fixture=testing;
        codex=ConfigDirectory(home,".codex",codexHome);
        claude=ConfigDirectory(home,".claude",claudeConfigDirectory);
        DefaultCodexHome=String.Equals(codex,Path.Combine(home,".codex"),StringComparison.OrdinalIgnoreCase);
        DefaultClaudeHome=String.Equals(claude,Path.Combine(home,".claude"),StringComparison.OrdinalIgnoreCase);
        var list = new List<string>{Path.Combine(local,"AgentMonitor","sessions")};
        if(!testing) {
            try{foreach(var p in Directory.GetDirectories(Path.Combine(local,"Packages"),"Claude_*"))
               list.Add(Path.Combine(p,"LocalCache","Local","AgentMonitor","sessions"));}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        dirs=list.ToArray();
    }
    public int DetectAgent() {
        bool hasClaude=Directory.Exists(claude)||DefaultClaudeHome&&dirs.Any(d=>Files(d,"claude-*.json").Length>0);
        bool hasCodex=Directory.Exists(codex)||DefaultCodexHome&&Files(dirs[0],"codex-*.json").Length>0;
        // Both also lets a new user start either provider after opening the panel.
        return hasClaude==hasCodex?2:hasClaude?0:1;
    }
    static string Text(Obj o,string field) {
        object x;
        return o!=null && o.TryGetValue(field,out x) && x!=null ? Convert.ToString(x,CultureInfo.InvariantCulture) : "";
    }
    static double Num(Obj o,string k) {
        double n;
        return Double.TryParse(Text(o,k),NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!Double.IsInfinity(n)&&!Double.IsNaN(n)?n:0;
    }
    static string Clean(string s) {
        s=Regex.Replace(s??"", @"[\p{Cc}\p{Cf}\s]+"," ").Trim();
        return s.Length>90?s.Substring(0,88)+"…":s;
    }
    static bool Valid(string s){return Regex.IsMatch(s??"", @"\A[a-zA-Z0-9_-]{1,128}\z");}
    public static bool IsLocalId(string s) {return Regex.IsMatch(s??"", @"\Alocal_[a-zA-Z0-9-]{1,64}\z");}
    static string[] Files(string folder,string pattern){
        try{return Directory.GetFiles(folder,pattern);}catch(IOException){}catch(UnauthorizedAccessException){}return new string[0];
    }
    static FileStream Open(string path) {
        return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);
    }
    static Obj Read(string file) {
        try {
            using(var f=Open(file)){
                if(f.Length>1048576) return null;
                using(var s=new StreamReader(f,Encoding.UTF8))return PanelJson.Decode(s.ReadToEnd());
            }
        }catch(Exception){return null;}
    }
    static bool Alive(int pid) {
        if(pid<1)return false;
        try {using(var p=Process.GetProcessById(pid))return !p.HasExited;}
        catch(ArgumentException){return false;}catch(Exception){return true;}
    }
    static string Project(Obj o) {
        try{return Clean(Path.GetFileName(Text(o,"cwd").TrimEnd('\\','/')));}catch{return "";}
    }
    static string FallbackState(string s) {
        switch(s.ToLowerInvariant().Replace("_","").Replace("-","").Replace(" ","")) {
          case "working":case "busy":case "running": case "active":return "working";
          case "question":case "askuserquestion":case "requestuserinput":return "question";
          case "plan":case "planreview":case "exitplanmode":return "plan";
          case "input":case "waiting":case "waitingforinput":case "needsinput":case "waitingforuser":case "awaitinginput":
          case "waitingforuserinput":case "awaitinguserinput":case "needsuserinput":case "blocked":case "requiresaction":
          case "requiresuserinput":case "userinputrequired":case "elicitationdialog":case "elicitationurldialog":return "input";
          case "approval":case "needsapproval":case "waitingforapproval":case "awaitingapproval":
          case "waitingforpermission":case "permission":case "permissionprompt":case "awaitingpermission":
          case "needsuserapproval":case "requiresapproval":case "approvalrequired":return "approval";
          case "completed":case "done":case "finished":case "yourturn":return "yourTurn";
          case "error":case "failed":return "error";
          case "interrupted":case "paused":return "interrupted";
          default:return "idle";
        }
    }
    static (string state,string preview) HookStatus(Obj o){
        string state=FallbackState(Text(o,"state")),detail=Text(o,"detail");
        if(state=="yourTurn"){
            if(detail.StartsWith("Stopped with an error"))return ("error","");
            var request=FinalRequest(detail);
            if(request.state!="")return request;
        }
        return (state,state is "question" or "yourTurn"?Clean(detail):"");
    }
    static string Action(string tool) {
        switch(tool) {
           case "Bash": case "PowerShell":return "Running a command";
           case "Read":return "Reading a file";
           case "Glob":case "Grep":return "Searching files";
           case "Edit":case "MultiEdit":case "NotebookEdit":return "Editing a file";
           case "Write":return "Writing a file";
           case "WebFetch":case "WebSearch":return "Checking the web";
           case "Agent":case "Task":return "Running a subtask";
           default:return tool.StartsWith("mcp__")?"Using a connected tool":"Using a tool";
        }
    }
    // Task IDs are scoped to one session. Only structured tool results and
    // queued completion notices change the set, never text in an assistant reply.
    static bool JobNotice(Obj e,Tail tail) {
        if(Text(e,"type")!="queue-operation" || Text(e,"operation")!="enqueue")return false;
        string notice=Text(e,"content").TrimStart();
        if(!notice.StartsWith("<task-notification>",StringComparison.Ordinal))return false;
        var m=Regex.Match(notice,@"<task-id>([a-zA-Z0-9_-]{1,128})</task-id>");
        if(!m.Success)return false;
        string job=m.Groups[1].Value;
        var terminal=Regex.Match(notice,@"<status>(completed|failed|killed|stopped|cancelled|canceled|terminated)</status>");
        // Monitor expiry is an event without a status. Ordinary watch output
        // also has an event field and must leave the monitor running.
        if(!terminal.Success && !(tail.jobs.ContainsKey(job) &&
            notice.Contains("<event>[Monitor expired after ",StringComparison.Ordinal)))return false;
        double at=Seconds(Text(e,"timestamp"));
        if(at<=0 || tail.jobs.TryGetValue(job,out var launch) && launch>at)return false;
        tail.jobs.Remove(job);
        if(at>=tail.lastJobNotice){
            tail.lastJobNotice=at;
            tail.manuallyStopped=Text(e,"stoppedTaskId")==job &&
                terminal.Groups[1].Value is "killed" or "stopped" or "cancelled" or "canceled" or "terminated";
        }
        return true;
    }
    // When Claude calls TaskStop itself, the successful tool result may be
    // the only termination record. Retire that worker without ending Claude's
    // foreground turn or waiting for a separate queue notification.
    static void TrackTaskStop(Tail tail,Obj e,Obj result) {
        string job=Text(result,"task_id");
        if(!tail.jobs.TryGetValue(job,out var launch) || Text(result,"task_type")=="" ||
            Seconds(Text(e,"timestamp"))<launch)return;
        var message=Child(e,"message");
        if(message?.GetValueOrDefault("content") is not object[] blocks || blocks is not [Obj block] ||
           Text(block,"type")!="tool_result" || Text(block,"tool_use_id")=="" || Text(block,"is_error")=="True")return;
        string receipt=Text(result,"message"),expected="Successfully stopped task: "+job;
        if(receipt==expected || receipt.StartsWith(expected+" (",StringComparison.Ordinal))
            tail.jobs.Remove(job);
    }
    static void TrackUpdates(FileStream f,string id,Tail t) {
        long end=f.Length;
        if(end<t.len) {
            t.jobs.Clear();t.prompts.Clear();
            t.jobOffset=0;
            t.lastJobNotice=0;t.manuallyStopped=false;
        }
        // Recover recent launches on startup without loading a multi-GB project.
        // Subsequent polls read just the append, even after launches leave the tail.
        long start=Math.Max(t.jobOffset,end-16*1024*1024L);
        if(end<=start)return;
        f.Position=start;
        byte[] data=new byte[(int)(end-start)];
        int size=0,n;
        while(size<data.Length && (n=f.Read(data,size,data.Length-size))>0)size+=n;
        int lineStart=0;
        bool cut=start!=t.jobOffset;
        for(int i=0;i<size;i++) {
            if(data[i]!=10)continue;
            int length=i-lineStart;
            int pos=lineStart;
            lineStart=i+1;
            if(cut){cut=false;continue;}
            if(length<20 || length>1048576)continue;
            string line=Encoding.UTF8.GetString(data,pos,length);
            if(!line.Contains("\"backgroundTaskId\"") && !line.Contains("async_launched") && !line.Contains("\"taskId\"") &&
               !line.Contains("\"queue-operation\"") && !line.Contains("\"end_turn\"") &&
               !(t.jobs.Count>0 && line.Contains("\"task_id\"")) &&
               !line.Contains("\"stop_sequence\"") && !line.Contains("\"AskUserQuestion\"") &&
               !line.Contains("\"ExitPlanMode\"") && !(t.prompts.Count>0 && line.Contains("\"user\"")))continue;
            var e=PanelJson.Decode(line);
            if(Text(e,"sessionId")!=id || Text(e,"isSidechain")=="True")continue;
            TrackClaudePrompt(t,e);
            if(JobNotice(e,t))continue;
            if(Text(e,"type")!="user")continue;
            var result=Child(e,"toolUseResult");
            if(result?.ContainsKey("task_id")==true)TrackTaskStop(t,e,result);
            string job=Text(result,"backgroundTaskId");
            if(job=="" && Text(result,"status")=="async_launched")job=Text(result,"agentId");
            // Desktop's Monitor tool returns a different shape from a shell job.
            if(job=="" && result?.GetValueOrDefault("persistent") is bool && result.ContainsKey("timeoutMs"))
                job=Text(result,"taskId");
            double at=Seconds(Text(e,"timestamp"));
            if(Valid(job) && at>0)t.jobs[job]=at;
        }
        // JSONL writes may be split across polls. Retry the unfinished line.
        t.jobOffset=start+lineStart;
    }
    // Read a bounded suffix only on change. No transcript text or commands are persisted.
    Row LastEvent(FileStream f,string id,out Sample sample) {
        sample=null;
        int count=(int)Math.Min(768*1024L,f.Length);
        if(count<1)return null;
        f.Seek(-count,SeekOrigin.End);
        bool cut=f.Position>0;
        byte[] buf=new byte[count];
        int size=0,n;
        while(size<count && (n=f.Read(buf,size,count-size))>0)size+=n;
        string[] lines=Encoding.UTF8.GetString(buf,0,size).Split('\n');
        Row latest=null;
        for(int i=lines.Length-1;i>=(cut?1:0);i--) {
            string line=lines[i]; if(line.Length<10)continue;
            if(latest!=null && !line.Contains("\"usage\"")) continue;
            try {
                var e=PanelJson.Decode(line);
                if(e==null || Text(e,"sessionId")!=id || Text(e,"isSidechain")=="True") continue;
                DateTimeOffset dt;
                if(!DateTimeOffset.TryParse(Text(e,"timestamp"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out dt))continue;
                var r = new Row{id=id, at=(dt.UtcDateTime-epoch).TotalSeconds, state="working"};
                string type=Text(e,"type"),sub=Text(e,"subtype");
                object raw;
                var msg=e.TryGetValue("message",out raw)?raw as Obj:null;
                var usage=Child(msg,"usage");
                if(type=="assistant" && sample==null && usage!=null && Num(usage,"output_tokens")>0) {
                    sample=ClaudeTokens(usage,msg,r.at);
                }
                if(type=="assistant" && usage!=null && Num(usage,"output_tokens")>0){
                    string key=id+"-"+(Text(msg,"id")!=""?Text(msg,"id"):Text(e,"timestamp"));
                    Sample prev;
                    if(!samples.TryGetValue(key,out prev)||prev.at<r.at)samples[key]=ClaudeTokens(usage,msg,r.at);
                }
                if(latest!=null)continue;
                if(type=="system" && (sub=="stop_hook_summary"||sub=="turn_duration"||sub=="turn_completed")){
                    r.stopSummary=sub=="stop_hook_summary";
                    if(Text(e,"preventedContinuation")!="True")r.state="yourTurn";
                    latest=r;continue;
                }
                if(type=="system" && sub=="api_error"){r.state="error";latest=r;continue;}
                // A background notification is not a foreground answer.
                if(type=="queue-operation")continue;
                if(type=="user") {
                    if(Text(msg,"content").StartsWith("[Request interrupted by user"))r.state="interrupted";
                    latest=r;continue;
                }
                if(type=="call-started"||type=="api-request"){latest=r;continue;}
                if(type!="assistant" || msg==null)continue;
                if(Text(e,"isApiErrorMessage")=="True"){r.state="error";latest=r;continue;}
                string stop=Text(msg,"stop_reason");
                if(stop=="max_tokens"){r.state="interrupted";latest=r;continue;}
                if(stop=="end_turn"||stop=="stop_sequence"){r.state="yourTurn";latest=r;continue;}
                var content=msg.TryGetValue("content",out raw)?raw as object[]:null;
                if(content!=null)foreach(var b in content.OfType<Obj>()){
                    if(Text(b,"type")!="tool_use")continue;
                    var name=Text(b,"name");
                    if(name=="AskUserQuestion")r.state="question";
                    else if(name=="ExitPlanMode")r.state="plan";
                    else r.detail=Action(name);
                    if(r.blocked)break;
                }
                latest=r;
            }catch(Exception){continue;}
        }
        return latest;
    }
    Row Transcript(string id,double now) {
        Tail t;
        if(!cache.TryGetValue(id,out t))cache[id]=t=new Tail();
        try {
            if(t.path==null || !File.Exists(t.path)){
                if(now-t.searched<8)return null;
                t.searched=now;t.data=null;t.len=0;t.path=null;t.jobs.Clear();t.prompts.Clear();t.jobOffset=0;t.lastJobNotice=0;t.manuallyStopped=false;
                string root=Path.Combine(claude,"projects");
                foreach(var dir in Directory.GetDirectories(root)) {
                    string path=Path.Combine(dir,id+".jsonl");
                    if(File.Exists(path)){ t.path=path;break; }
                }
                if(t.path==null)return null;
            }
            var info=new FileInfo(t.path);
            if(t.len!=info.Length || t.stamp!=info.LastWriteTimeUtc.Ticks) {
                using(var file=Open(t.path)) {
                    TrackUpdates(file,id,t);
                    Sample sample;
                    var found=LastEvent(file,id,out sample);
                    // A large append can push the last identifiable event out
                    // of view. A cached answer alone cannot prove inactivity.
                    t.hasCurrentEvent=found!=null;
                    if(sample!=null && (claudeSample==null || sample.at>claudeSample.at))claudeSample=sample;
                    if(found!=null || info.Length<t.len)t.data=found;
                }
                t.len=info.Length;t.stamp=info.LastWriteTimeUtc.Ticks;
            }
            return t.data;
        }catch(IOException){}catch(UnauthorizedAccessException){}
        return null;
    }
    const double ClaudeIdleSeconds=5*60;
    public List<Row> Poll()=>Poll(Now);
    internal List<Row> Poll(double now) {
        var live=new Dictionary<string,Row>();
        var hooks=new Dictionary<string,Row>();
        if(DefaultClaudeHome)foreach(string dir in dirs) foreach(string file in Files(dir,"claude-*.json")) {
            var o=Read(file); string id=Text(o,"sessionId");
            if(Text(o,"agent")!="claude"||!Valid(id))continue;
            var (state,preview)=HookStatus(o);
            var r=new Row {id=id,state=state,preview=preview,host=Text(o,"hostSessionId"),title=Clean(Text(o,"title")),pid=(int)Num(o,"pid"),at=Num(o,"updated")};
            if(r.title=="")r.title=Project(o);
            if(!hooks.ContainsKey(id)||hooks[id].at<r.at)hooks[id]=r;
        }
        if(claude!=null)foreach(string file in Files(Path.Combine(claude,"sessions"),"*.json")) {
            var o=Read(file); string id=Text(o,"sessionId");
            if(!Valid(id)||Text(o,"entrypoint")!="claude-desktop" || Text(o,"kind")=="subagent")continue;
            int pid=(int)Num(o,"pid");
            if(!fixture && !Alive(pid))continue;
            var name=Clean(Text(o,"name"));
            double prompted=Num(o,"promptedAt")/1000,statusAt=Num(o,"statusUpdatedAt")/1000;
            string status=Text(o,"status");
            var r=new Row {id=id,pid=pid,host=Text(o,"hostSessionId"),title=name!=""?name:Project(o),
                at=Math.Max(statusAt,prompted),state=FallbackState(status)};
            if(prompted>statusAt && !r.blocked)r.state="working";
            Row h;
            var last=Transcript(id,now);
            if(last!=null && last.at>=prompted && (last.at>=r.at || r.state=="idle" && (last.state=="yourTurn" || last.at>=r.at-1) ||
                    last.blocked && r.state=="working" && last.at>=r.at-1)) {
                r.at=last.at;r.state=last.state;r.detail=last.detail;
            }
            if(hooks.TryGetValue(id,out h)) {
                if(r.host=="")r.host=h.host;
                if(r.title=="")r.title=h.title;
                // Claude writes stop_hook_summary just AFTER the Stop hook. The
                // hook knows whether background work remains. The summary does not.
                bool sameStop=last!=null && last.stopSummary && last.state=="yourTurn" &&
                    r.state=="yourTurn" && h.at>=last.at-1.5 && h.at<=last.at;
                if(h.at>=r.at || (sameStop && (h.state=="working" || h.state=="yourTurn" || h.state=="error")) ||
                   (h.blocked && h.at>=prompted && (last==null||last.at<=h.at) && h.at>=r.at-1.5 && r.state!="yourTurn") ||
                   (h.state=="yourTurn" && r.state=="idle" && h.at>=prompted)) {
                    r.state=h.state;r.at=Math.Max(r.at,h.at);r.preview=h.preview;
                    if(h.state!="working")r.detail="";
                }
            }
            var tail=cache[id];
            ApplyClaudePrompt(r,tail,prompted);
            int active=tail.jobs.Values.Count(at=>now-at<86400);
            bool finishedByStop=false;
            if(tail.lastJobNotice>r.at && !r.blocked && r.state!="interrupted") {
                // Normal completions wake Claude for a follow-up. A manual stop
                // can leave the previous Working hook in place with no new turn.
                finishedByStop=tail.manuallyStopped && active==0 && (r.state=="yourTurn" ||
                    last?.state=="yourTurn" && last.at>=prompted && last.at>=r.at);
                r.state=finishedByStop?"yourTurn":"working";
                r.at=tail.lastJobNotice;r.preview="";r.detail="";
            }
            if(active>0 && !r.blocked && r.state!="interrupted") {
                r.state="working";r.preview="";
                r.detail=active+(active==1?" background task running":" background tasks running");
            }
            // The Stop hook can stay Working, or a completed worker can queue
            // a follow-up that never starts. Require a finished turn AND an
            // explicit idle report. Silence alone cannot end a tool or monitor.
            if(r.state=="working" && tail.jobs.Count==0 && tail.hasCurrentEvent && last?.state=="yourTurn" &&
               last.at>=prompted && status.Equals("idle",StringComparison.OrdinalIgnoreCase) &&
               statusAt>0 && statusAt>=prompted && statusAt>=last.at-1.5 &&
               (h?.state!="working" || h.at<=last.at) &&
               now-Math.Max(statusAt,r.at)>=ClaudeIdleSeconds) {
                r.state="yourTurn";r.detail="";r.preview="";
            }
            // Don't fire a completion sound between an end_turn and the Stop
            // hook or metadata for the continuation of the same job.
            if(r.state=="yourTurn" && now-r.at<1.5 && !finishedByStop) {
                r.state="working";r.preview="";r.detail="";
            }
            live[id]=r;
        }
        foreach(var h in hooks.Values) {
            if(live.ContainsKey(h.id))continue;
            if(now-h.at>(h.blocked?86400:21600))continue;
            if(!fixture && h.pid>0 && !Alive(h.pid) && h.state!="yourTurn" && h.state!="error")continue;
            if(!IsLocalId(h.host) && !fixture && h.pid<=0)continue;
            if(claude!=null && !h.blocked){
                Transcript(h.id,now);
                ApplyClaudePrompt(h,cache[h.id],0);
            }
            live[h.id]=h;
        }
        foreach(var id in cache.Keys.ToArray())if(!live.ContainsKey(id))cache.Remove(id);
        return live.Values.OrderBy(r=>r.rank).ThenByDescending(r=>r.at).ToList();
    }
}
