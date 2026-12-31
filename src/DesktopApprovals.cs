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

    void DesktopReviews(Dictionary<string,Row> rows,double now) {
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
        foreach(var review in reviews.Values.Where(x=>x.thread!="").OrderBy(x=>x.at)){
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
