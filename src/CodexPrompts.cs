using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using Obj=System.Collections.Generic.Dictionary<string,object>;

internal partial class MonitorData {
    // A turn can continue producing unrelated tool results while an async question is open.
    // Keep only small, outstanding requests in memory, separately from the latest activity.
    sealed class CodexPrompt {
        public string call="",turn="";
        public int index;
        public bool deferred,prose;
        public Row row;
    }

    static IEnumerable<Obj> CodexEvents(string path,Run run,long end){
        // Read each append once. Retain an incomplete last record for the next poll.
        if(run.offset>=end)yield break;
        using var stream=Open(path);
        long start=Math.Max(run.offset,end-2*1024*1024);
        bool cut=start>run.offset;
        if(cut&&!run.background)run.reviews.Gap(path,start);
        stream.Position=start;
        byte[] data=new byte[end-start];
        int count=stream.ReadAtLeast(data,data.Length,false);
        for(int pos=0;pos<count;){
            int next=Array.IndexOf(data,(byte)'\n',pos,count-pos);
            int size=(next<0?count:next)-pos;
            Obj e=null;
            if(!cut && size>=20){
                if(size>180000){
                    if(!run.background)e=LargeToolResult(data.AsMemory(pos,size));
                }else if(!run.background || data.AsSpan(pos,size).IndexOf("\"token_count\""u8)>=0)
                    e=CodexRecord(data.AsSpan(pos,size));
            }
            if(next<0&&e==null)break;
            cut=false;
            pos=next<0?count:next+1;
            run.offset=start+pos;
            if(e!=null)yield return e;
        }
    }
    // A Computer Use result can include a large screenshot. Validate the
    // envelope without turning the image or other tool output into strings.
    static Obj LargeToolResult(ReadOnlyMemory<byte> line){
        if(line.Span[..512].IndexOf("\"function_call_output\""u8)<0)return null;
        try{
            using var doc=System.Text.Json.JsonDocument.Parse(line);
            var root=doc.RootElement;
            if(root.GetProperty("type").GetString()!="response_item")return null;
            var p=root.GetProperty("payload");
            if(p.GetProperty("type").GetString()!="function_call_output")return null;
            var call=p.GetProperty("call_id").GetString();
            if(call is not {Length:>0 and <=256})return null;
            return new Obj{{"type","response_item"},{"timestamp",root.GetProperty("timestamp").GetString()},
                {"payload",new Obj{{"type","function_call_output"},{"call_id",call}}}};
        }catch(Exception ex) when(ex is System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException){return null;}
    }
    static Obj CodexRecord(ReadOnlySpan<byte> bytes){
        if(bytes.IndexOf("\"event_msg\""u8)<0 && (bytes.IndexOf("\"response_item\""u8)<0 ||
            (bytes.IndexOf("\"message\""u8)<0 && bytes.IndexOf("\"function_call_output\""u8)<0 &&
             bytes.IndexOf("\"request_user_input\""u8)<0 && bytes.IndexOf("\"request_user_input_async\""u8)<0 &&
             bytes.IndexOf("\"request_permissions\""u8)<0 && bytes.IndexOf("\"mcp__"u8)<0)))return null;
        var e=PanelJson.Decode(Encoding.UTF8.GetString(bytes));
        return Text(e,"type") is "event_msg" or "response_item"?e:null;
    }

    static Row CodexRow(string id,string state,double at,string preview=""){
        return new Row{agent="codex",id=id,state=state,at=at,preview=preview};
    }
    static string CallId(Obj p){
        foreach(var field in new[]{"call_id","request_id","approval_id","id"}){
            string key=Text(p,field);
            if(key.Length>0&&key.Length<=256)return key;
        }
        return "";
    }
    static void AskCodex(Run run,string id,Obj p,string kind,double at){
        string state=kind switch{
            "request_user_input" or "request_user_input_async" or "elicitation_request"=>"question",
            "exec_approval_request" or "apply_patch_approval_request" or "request_permissions"=>"approval",
            _=>null
        };
        if(state==null)return;
        var args=Child(p,"arguments")??PanelJson.Decode(Text(p,"arguments"))??p;
        string key=CallId(p);
        bool deferred=kind=="request_user_input_async";
        var items=args.GetValueOrDefault("questions") as object[];
        int count=deferred && key!="" && items is {Length:>0}?Math.Min(items.Length,32):1;
        for(int index=0;index<count;index++){
            var item=items is {Length:>0}?items[index] as Obj:null;
            string preview=Text(item,"title");
            if(preview=="")preview=Text(item,"question");
            if(preview=="")preview=Text(args,state=="approval"?"reason":"question");
            preview=Clean(preview);
            var prior=run.prompts.Find(x=>!x.prose && x.call==key && x.index==index && x.row.state==state);
            if(prior!=null){
                if(prior.row.preview=="")prior.row.preview=preview;
                if(!deferred || prior.deferred)continue;
                prior.deferred=true;
            }else{
                // A tool can restate a prose request. Keep one copy.
                if(preview!="")run.prompts.RemoveAll(x=>x.prose && x.row.preview==preview);
                if(run.prompts.Count>=32){
                    // A large question set cannot evict a pending approval.
                    int oldest=run.prompts.FindIndex(x=>x.row.state!="approval");
                    if(oldest<0 && state!="approval")break;
                    run.prompts.RemoveAt(Math.Max(0,oldest));
                }
                prior=new CodexPrompt{call=key,index=index,turn=Text(p,"turn_id"),deferred=deferred,
                    row=CodexRow(id,state,at,preview)};
                run.prompts.Add(prior);
                run.activity=CodexRow(id,"working",at);
            }
            if(deferred && key!=""){
                // Skip can be local to Desktop. Scope a panel-only dismissal
                // to this question, never to the wording or the whole session.
                string token=FormattableString.Invariant($"{id}\n{key}\n{index}\n{prior.row.at:R}");
                prior.row.questionKey=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            }
        }
    }
    static string CodexText(Obj p){
        if(p!=null&&p.TryGetValue("content",out var content)&&content is object[] parts)
            return String.Join("\n",parts.OfType<Obj>().Select(x=>Text(x,"text")));
        string message=Text(p,"message");
        return message!=""?message:Text(p,"text");
    }
    static object[] JsonArray(string text){
        if(PanelJson.Decode("{\"a\":"+text+"}") is Obj o&&o.TryGetValue("a",out var value)&&value is object[] a)return a;
        return Array.Empty<object>();
    }
    static void CodexInput(Run run,string id,string message,double at){
        const string open="<send_user_message_question_reply>",close="</send_user_message_question_reply>";
        message=message.Trim();
        if(message.StartsWith(open,StringComparison.Ordinal)){
            if(!message.EndsWith(close,StringComparison.Ordinal))return;
            int removed=0;
            foreach(var reply in JsonArray(message[open.Length..^close.Length]).OfType<Obj>()){
                // questionItemId encodes the tool, its exact call ID, and a question index.
                var fields=JsonArray(Text(reply,"questionItemId"));
                if(fields.Length<2 || fields[1] is not string call || call=="")continue;
                if(fields.Length>=3 && fields[2] is int index)
                    removed+=run.prompts.RemoveAll(x=>x.call==call&&x.index==index&&x.row.state=="question");
                else if(fields.Length==2)
                    removed+=run.prompts.RemoveAll(x=>x.call==call&&x.row.state=="question");
            }
            if(removed==0)return;
        }else{
            // Codex also uses user-role messages to deliver environment and subagent context.
            if(message.StartsWith("<",StringComparison.Ordinal))return;
            // A steering message isn't an answer to a tool with its own request ID.
            run.prompts.RemoveAll(x=>x.prose || x.call=="");
        }
        run.activity=CodexRow(id,"working",at);
    }
    static void CodexFinal(Run run,string id,string message,double at){
        var request=FinalRequest(message);
        if(request.state=="" || run.prompts.Any(x=>x.row.preview==request.preview))return;
        run.prompts.RemoveAll(x=>x.prose);
        if(run.prompts.Count<32)run.prompts.Add(new CodexPrompt{prose=true,deferred=true,
            row=CodexRow(id,request.state,at,request.preview)});
    }
    static void CodexResponse(Run run,string id,Obj p,string kind,double at){
        if(kind=="function_call"){
            string name=Text(p,"name"),ns=Text(p,"namespace");
            if(ns.StartsWith("mcp__",StringComparison.Ordinal) || name.StartsWith("mcp__",StringComparison.Ordinal))
                run.reviews.Begin(CallId(p),at,ns=="mcp__cua_repl" || name.StartsWith("mcp__cua_repl__",StringComparison.Ordinal));
            AskCodex(run,id,p,name,at);
        }
        else if(kind=="function_call_output"){
            // An async output acknowledges delivery, not a decision from the user.
            string key=CallId(p);
            run.reviews.Returned(key,at);
            if(key!=""&&run.prompts.RemoveAll(x=>!x.deferred&&x.call==key)>0)
                run.activity=CodexRow(id,"working",at);
        }else if(kind=="message"){
            if(Text(p,"role")=="user"){
                string message=CodexText(p);
                if(!String.IsNullOrWhiteSpace(message))CodexInput(run,id,message,at);
            }
            else if(Text(p,"role")=="assistant"&&Text(p,"phase")=="final_answer")
                CodexFinal(run,id,CodexText(p),at);
        }
    }
    static void CodexEvent(Run run,string id,Obj p,string kind,double at){
        string call=CallId(p),turn=Text(p,"turn_id");
        switch(kind){
            case "user_message":
                CodexInput(run,id,CodexText(p),at);break;
            case "agent_message":
                if(Text(p,"phase")=="final_answer")CodexFinal(run,id,CodexText(p),at);
                break;
            case "item_completed":case "raw_response_completed":
                var item=Child(p,"item");
                if(Text(item,"type")=="UserMessage"){
                    string message=CodexText(item);
                    if(!String.IsNullOrWhiteSpace(message))CodexInput(run,id,message,at);
                    break;
                }
                if(Text(item,"type")=="AgentMessage" && Text(item,"phase")=="final_answer"){
                    CodexFinal(run,id,CodexText(item),at);
                    break;
                }
                // A long turn's start can already be outside the bounded read.
                if(run.activity==null || run.activity.state=="working" ||
                    run.activity.state=="yourTurn"&&at-run.activity.at>4)run.activity=CodexRow(id,"working",at);
                break;
            case "exec_command_begin":case "exec_command_end":case "patch_apply_begin":case "patch_apply_end":
            case "request_permissions_response":case "request_user_input_response":case "user_input_response":
            case "exec_approval_response":case "apply_patch_approval_response":case "elicitation_response":
            case "request_canceled":case "request_cancelled":
                if(call!="")run.prompts.RemoveAll(x=>x.call==call);
                run.activity=CodexRow(id,"working",at);
                break;
            case "task_started":case "turn_started":
                run.reviews.TurnBoundary(at,started:true);
                run.activity=CodexRow(id,"working",at);break;
            case "task_complete":case "turn_complete":
                run.reviews.TurnBoundary(at,started:false);
                run.prompts.RemoveAll(x=>!x.deferred && (turn==""||x.turn==""||x.turn==turn));
                run.activity=CodexRow(id,"yourTurn",at);
                CodexFinal(run,id,Text(p,"last_agent_message"),at);
                break;
            case "turn_aborted":case "task_aborted":case "turn_cancelled":case "turn_canceled":
                run.reviews.TurnBoundary(at,started:false);
                run.prompts.RemoveAll(x=>turn==""||x.turn==""||x.turn==turn);
                run.activity=CodexRow(id,"interrupted",at);break;
            case "error":
                run.activity=CodexRow(id,"error",at);break;
            default:AskCodex(run,id,p,kind,at);break;
        }
    }
}
