using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal partial class MonitorData {
    // Some approvals (including Computer Use) live only in the Windows app.
    // The main window logs the request and another process logs the reply.
    // Only retain routing information, never the response or tool arguments.
    const string DesktopPrefix="codex-desktop-";
    static readonly Regex DesktopEvent=new Regex(
        @"\A(?<time>\d{4}-\d\d-\d\dT[\d:.]+Z) info (?:\[electron-message-handler\] \[windows-review-request\] reveal requested conversationId=(?<thread>[a-fA-F0-9-]{36}) hostId=local method=(?<method>[\w/]+) requestId=(?<key>[\w-]+)|\[host-app-server-manager\] Sending server response id=(?<key>[\w-]+) method=(?<method>[\w/]+))(?=\s|$)",
        RegexOptions.CultureInvariant);
    sealed record Review(string thread, double at, int pid, string state);
    readonly Dictionary<(string app,string method,string key),Review> reviews=new();
    readonly Dictionary<string,long> desktopOffsets=new(StringComparer.OrdinalIgnoreCase);
    double nextDesktopScan;

    // Electron may omit the response line. A blocking desktop prompt cannot
    // outlive its foreground turn, even if ordinary activity later changes.
    sealed class ReviewHistory {
        double startedAt,endedAt;
        string path;
        long gap;
        public void Gap(string file,long offset){path=file;gap=offset;calls.Clear();}
        public bool PastTurn(double at){
            if(gap>0 && at>endedAt && at>=startedAt){
                try {RecoverBoundary();gap=0;}
                catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return at<=endedAt || at<startedAt;
        }
        public void TurnBoundary(double at,bool started){
            if(started)startedAt=Math.Max(startedAt,at);
            else endedAt=Math.Max(endedAt,at);
            gap=0;
            calls.Clear();
        }

        // A screenshot-heavy turn can push the last boundary outside the 2 MiB
        // tail. Only backfill for an outstanding request, once per skipped range.
        void RecoverBoundary(){
            using var stream=Open(path);
            long end=Math.Min(stream.Length,gap+180000),limit=Math.Max(0,gap-64L*1024*1024);
            byte[] block=new byte[512*1024];
            while(end>limit){
                long start=Math.Max(limit,end-block.Length);
                stream.Position=start;
                int n=stream.ReadAtLeast(block,(int)(end-start),false);
                var page=block.AsSpan(0,n);
                int stop=page.LastIndexOf((byte)'\n');
                while(stop>0){
                    int first=page[..stop].LastIndexOf((byte)'\n')+1;
                    if(first==0&&start>0)break;
                    var line=page[first..stop];
                    if(line.Length<=180000 && line.IndexOf("\"event_msg\""u8)>=0 &&
                       (line.IndexOf("\"task_"u8)>=0 || line.IndexOf("\"turn_"u8)>=0)){
                        var e=CodexRecord(line);
                        var type=Text(Child(e,"payload"),"type");
                        double t=Seconds(Text(e,"timestamp"));
                        if(t>0 && Text(e,"type")=="event_msg"){
                            if(type is "task_started" or "turn_started"){startedAt=Math.Max(startedAt,t);return;}
                            if(type is "task_complete" or "turn_complete" or "turn_aborted" or "task_aborted" or "turn_cancelled" or "turn_canceled"){
                                endedAt=Math.Max(endedAt,t);return;
                            }
                        }
                    }
                    stop=first-1;
                }
                // Re-read a split record on the previous page. Skip over long blobs.
                end=start+Math.Clamp(stop+1,0,180000);
                if(start==limit)break;
            }
        }

        // Desktop IDs and rollout call IDs are different. Only use a returned
        // Computer Use call when it was the sole MCP call at prompt time.
        sealed record Call(string id,double start,bool computerUse,double end=0);
        readonly List<Call> calls=new();
        public void Begin(string id,double at,bool computerUse){
            if(calls.Count==64)calls.RemoveAt(0);
            calls.Add(new Call(id,at,computerUse));
        }
        public void Returned(string id,double at){
            if(id=="" || calls.Count==0)return;
            int i=calls.FindLastIndex(c=>c.id==id && c.end==0);
            if(i>=0)calls[i]=calls[i] with {end=at};
        }
        public bool ComputerUseReturned(double at){
            Call match=null;
            foreach(var call in calls){
                if(call.start>at || call.end!=0 && call.end<at)continue;
                if(match!=null)return false;
                match=call;
            }
            return match is {computerUse:true,end:>0} && at-match.start<=2;
        }
    }

    IEnumerable<string> DesktopLogRoots() {
        yield return Path.Combine(local,"Codex","Logs");
        string[] packages;
        try { packages=Directory.GetDirectories(Path.Combine(local,"Packages"),"OpenAI.Codex_*"); }
        catch(IOException){yield break;}
        catch(UnauthorizedAccessException){yield break;}
        foreach(var package in packages)
            yield return Path.Combine(package,"LocalCache","Local","Codex","Logs");
    }

    void ReviewLine(ReadOnlySpan<byte> line,string app,int pid,double now) {
        if(line.Length<70)return;
        var prefix=line[..Math.Min(480,line.Length)];
        if(prefix.IndexOf("[windows-review-request]"u8)<0 && prefix.IndexOf("Sending server response id="u8)<0)return;
        int stop=prefix.IndexOf(" response="u8);
        if(stop>=0)prefix=prefix[..stop];
        var match=DesktopEvent.Match(Encoding.UTF8.GetString(prefix));
        if(!match.Success)return;
        var method=match.Groups["method"].Value;
        var state=method switch {
            "mcpServer/elicitation/request" or "item/commandExecution/requestApproval" or
            "item/fileChange/requestApproval" or "item/permissions/requestApproval" => "approval",
            "item/tool/requestUserInput" => "question",
            _ => null
        };
        if(state==null)return;
        var thread=match.Groups["thread"].Value;
        if(thread!=""&&!IsThread(thread))return;
        double at=Seconds(match.Groups["time"].Value);
        if(at<now-21600||at>now+30)return;
        var key=(app,method,match.Groups["key"].Value);
        // Keep the response marker too so replay order across files doesn't matter.
        if(reviews.TryGetValue(key,out var previous) &&
           (previous.at>at || previous.at==at && previous.thread==""))return;
        reviews[key]=new Review(thread,at,pid,state);
    }

    void ReadReviewLog(string path,double now) {
        var parts=Path.GetFileName(path)[DesktopPrefix.Length..].Split('-',7);
        if(parts.Length<7 || !int.TryParse(parts[5],out var pid))return;
        var app=String.Join("-",parts,0,5);
        if(!Guid.TryParseExact(app,"D",out _))return;
        // A live Electron log can have a stale directory length until its writer closes.
        using var stream=Open(path);
        long end=stream.Length,offset=desktopOffsets[path];
        if(end==offset)return;
        if(offset>end)offset=0;
        long start=Math.Max(offset,end-1024*1024);
        stream.Position=start;
        byte[] bytes=new byte[end-start];
        int count=stream.ReadAtLeast(bytes,bytes.Length,false);
        bool cut=start>offset;
        int pos=0;
        for(;pos<count;){
            int next=Array.IndexOf(bytes,(byte)'\n',pos,count-pos);
            if(next<0)break;
            if(!cut)ReviewLine(bytes.AsSpan(pos,next-pos),app,pid,now);
            cut=false;
            pos=next+1;
        }
        desktopOffsets[path]=start+pos;
    }

    void DesktopReviews(Dictionary<string,Row> rows,Dictionary<string,ReviewHistory> foreground,double now) {
        if(!DefaultCodexHome)return;
        if(now>=nextDesktopScan){
            nextDesktopScan=now+8;
            var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nowUtc=DateTime.UtcNow;
            foreach(string root in DesktopLogRoots()){
                foreach(var day in new[]{nowUtc,nowUtc.AddHours(-6),nowUtc.ToLocalTime(),nowUtc.ToLocalTime().AddHours(-6)}
                    .Select(x=>x.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture)).Distinct()){
                    foreach(var f in Files(Path.Combine(root,day),DesktopPrefix+"*-t0-*.log"))files.Add(f);
                }
            }
            foreach(var p in desktopOffsets.Keys.Where(x=>!files.Contains(x)).ToArray())desktopOffsets.Remove(p);
            foreach(string path in files)desktopOffsets.TryAdd(path,0);
        }
        foreach(string file in desktopOffsets.Keys.ToArray()){
            try {ReadReviewLog(file,now);}
            catch(IOException){}catch(UnauthorizedAccessException){}
        }
        foreach(var key in reviews.Where(kv=>kv.Value.at<now-21600).Select(kv=>kv.Key).ToArray())reviews.Remove(key);
        foreach(var (key,review) in reviews.Where(x=>x.Value.thread!="").OrderBy(x=>x.Value.at).ToArray()){
            if(foreground.TryGetValue(review.thread,out var history) &&
               (history.PastTurn(review.at) || key.method=="mcpServer/elicitation/request" && history.ComputerUseReturned(review.at))){
                // Keep the marker so rereading an old log cannot resurrect it.
                reviews[key]=review with {thread=""};
                continue;
            }
            if(!fixture&&!Alive(review.pid))continue;
            if(!rows.TryGetValue(review.thread,out var source) && !titles.ContainsKey(review.thread))continue;
            if(source!=null && (source.state=="approval" || source.state=="interrupted" && source.at>=review.at))continue;
            // Overlay the request only for this poll. The underlying session can keep working.
            var pending=CodexRow(review.thread,review.state,review.at);
            pending.title=source?.title??titles[review.thread];
            rows[review.thread]=pending;
        }
    }
}
