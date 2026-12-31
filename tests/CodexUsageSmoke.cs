using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Json=System.Text.Json.JsonSerializer;

internal static class CodexUsageSmoke {
    public static void Check(string root){
        var start=DateTime.UtcNow.AddMinutes(-3);
        var now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var folder=Path.Combine(root,".codex","sessions",start.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        string Log(string id)=>Path.Combine(folder,"rollout-"+id+".jsonl");
        string Record(int second,object payload,string type="event_msg")=>
            Json.Serialize(new{type,timestamp=start.AddSeconds(second).ToString("o"),payload})+"\n";
        string Rate(int second,object percent,int minutes=10080,string limit="codex",bool expired=false,int tokens=999){
            var window=new{used_percent=percent,window_minutes=minutes,resets_at=expired?now-10:now+minutes*30};
            return Record(second,new{
                type="token_count",info=new{last_token_usage=new{output_tokens=tokens,input_tokens=2}},
                rate_limits=new{limit_id=limit,primary=minutes==300?window:null,secondary=minutes==10080?window:null}
            });
        }
        void Append(string path,string text){
            // On Windows the timestamp can stay unchanged until an open log closes.
            var stamp=File.GetLastWriteTimeUtc(path);
            File.AppendAllText(path,text);
            File.SetLastWriteTimeUtc(path,stamp);
        }

        var id=Guid.NewGuid().ToString();
        var parent=Log(id);
        File.WriteAllText(parent,Record(0,new{id,source="cli"},"session_meta")+
            Record(1,new{type="task_started"})+Rate(2,16,tokens:7));
        File.SetLastWriteTimeUtc(parent,start.AddHours(-2));
        string worker="";
        for(int i=0;i<36;i++){
            var child=Guid.NewGuid().ToString();
            worker=Log(child);
            File.WriteAllText(worker,Record(3,new{id=child,source=new{subagent=new{thread_spawn=new{parent_thread_id=id}}}},"session_meta")+
                Record(4,new{type="task_started"}));
            File.SetLastWriteTimeUtc(worker,start.AddSeconds(i));
        }
        Append(worker,Rate(5,16));
        MonitorData Reader()=>new MonitorData(root,Path.Combine(root,"local"),true);
        var monitor=Reader();
        void Expect(int week,int tokens,string label,int? fiveHours=null){
            var board=monitor.Fetch(1);
            var a=board.accounts.Single();
            if(board.rows.Count!=1||board.rows[0].id!=id||board.rows[0].state!="working"||
               a.tokens?.output!=tokens||a.limits.Count!=(fiveHours.HasValue?2:1)||
               !a.limits.Any(m=>m.minutes==10080&&m.percent==week)||
               (fiveHours.HasValue&&!a.limits.Any(m=>m.minutes==300&&m.percent==fiveHours.Value)))
                throw new InvalidOperationException("Codex usage: "+label);
            Console.WriteLine("PASS  Codex "+label);
        }
        Expect(16,7,"parent remains visible behind more than 32 newer worker logs");
        Append(worker,Rate(6,20));
        Expect(20,7,"worker refreshes the plan without adding sessions or changing parent tokens");
        Append(parent,Rate(7,21,tokens:11));
        Expect(21,11,"parent update wins despite an unchanged old file timestamp");
        Append(worker,Rate(8,42,300)+Rate(9,90,limit:"other")+Rate(10,99,expired:true)+
            Rate(11,101)+Rate(12,"invalid")+Rate(5,19));
        Expect(21,11,"windows stay independent and invalid, unrelated or older samples are ignored",42);
        Append(worker,Rate(13,18));
        Expect(18,11,"a newer correction can lower reported usage",42);
        monitor=Reader();
        Expect(18,11,"usage and foreground session survive a fresh read",42);
    }
}
