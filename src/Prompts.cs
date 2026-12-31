using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Obj=System.Collections.Generic.Dictionary<string,object>;

internal partial class MonitorData {
    // Suggested replies may be plain prose in the transcript. Check only the
    // closing request of a final answer, independently of its opening words.
    const RegexOptions English=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex RequestForInput=new Regex(
        @"^(?:please\s+(?:confirm|approve|choose|pick|decide)\b|"+
        @"(?:please\s+)?(?:reply with|let me know (?:which|whether)|(?:choose|pick|select) (?:one|an option)|confirm (?:whether|before))\b|"+
        @"(?:i|we)\s+need\s+(?:your (?:approval|confirmation|input|decision|permission|feedback|go-ahead)|you to (?:approve|confirm|choose|pick|select|decide))\b|"+
        @"(?:(?:i['’]m|we['’]re|i am|we are)\s+)?waiting (?:on|for) your (?:approval|confirmation|input|decision|permission|go-ahead)\b|"+
        @"(?:i|we)(?:['’]ll| will) wait for your (?:approval|confirmation|input|decision|permission|go-ahead)\b)",English);
    static readonly Regex ListItem=new Regex(@"^(?:[-*•]|\d{1,2}[.)]|[a-z][.)])\s+",English);
    static readonly Regex ChoiceCue=new Regex(@"\b(?:which|choose|pick|prefer|select|option|one|want|rather|or)\b",English);
    static readonly Regex NonRequest=new Regex(
        @"^(?:[>#\u0060""“'‘]|https?://|(?:example|sample|log|output|diagnostic output|quoted text)\s*:)",English);
    static readonly Regex Fence=new Regex(@"^ {0,3}(?:\u0060{3,}|~{3,})",RegexOptions.Multiline);

    static (string state,string preview) FinalRequest(string text){
        if(String.IsNullOrWhiteSpace(text))return ("","");
        // Allow a short list of choices below a question. Never search back
        // through explanatory paragraphs for questions already answered.
        var rest=text.AsSpan().TrimEnd();
        for(int choices=0;choices<=8 && !rest.IsEmpty;choices++){
            int cut=rest.LastIndexOf('\n')+1;
            var last=rest[cut..].Trim();
            if(last.Length>4096 || last.IsEmpty)break;
            string line=last.ToString();
            var item=ListItem.Match(line);
            line=line[item.Length..].Trim('*','_',' ');
            if(NonRequest.IsMatch(line))break;
            for(int i=line.Length-2;i>=0;i--){
                if((line[i] is '.' or '!' or '?' or '？' or '؟') && Char.IsWhiteSpace(line[i+1])){
                    line=line[(i+1)..].TrimStart(' ','\t','*','_');
                    break;
                }
            }
            bool question=line.Length>1 && (line[^1] is '?' or '？' or '؟' or '❓');
            if((question || RequestForInput.IsMatch(line)) && line.Any(Char.IsLetter) && !NonRequest.IsMatch(line) &&
               (choices==0 || choices>=2 && ChoiceCue.IsMatch(line))){
                if(Fence.Count(text.AsSpan(0,cut))%2!=0)break;
                return (question?"question":"input",Clean(line));
            }
            if(!item.Success || last.Length>240)break;
            rest=rest[..cut].TrimEnd();
        }
        return ("","");
    }

    // The most recent event and an unanswered request are independent. Claude
    // can run tools, send task notifications and finish another reply while
    // the desktop still offers a choice. Keep only small in-memory previews.
    static void TrackClaudePrompt(Tail tail,Obj e){
        string type=Text(e,"type");
        if(type!="assistant" && type!="user")return;
        var msg=Child(e,"message");
        if(msg==null || !msg.TryGetValue("content",out var raw))return;
        var blocks=(raw as object[])?.OfType<Obj>()??Enumerable.Empty<Obj>();
        if(type=="user"){
            if(tail.prompts.Count==0)return;
            foreach(var block in blocks){
                string id=Text(block,"tool_use_id");
                if(id!="" && Text(block,"type")=="tool_result")tail.prompts.Remove(id);
            }
            if(Text(e,"isMeta")=="True" || Text(e,"promptSource")=="system" ||
                Text(Child(e,"origin"),"kind") is "task_notification" or "task-notification")return;
            var input=(raw as string??Text(blocks.FirstOrDefault(b=>Text(b,"type")=="text"),"text")).TrimStart();
            if(input.Length==0 || input.StartsWith("<task-notification>") || input.StartsWith("<system-reminder>"))return;
            if(input.StartsWith("[Request interrupted by user"))tail.prompts.Clear();
            else if(Text(e,"promptSource")=="human" ||
               (!input.StartsWith('<') && !blocks.Any(b=>Text(b,"type")=="tool_result")))tail.prompts.Remove("");
            return;
        }
        double at=Seconds(Text(e,"timestamp"));
        if(at<=0 || Text(e,"isApiErrorMessage")=="True")return;
        foreach(var block in blocks){
            if(Text(block,"type")!="tool_use")continue;
            string name=Text(block,"name"),id=Text(block,"id");
            if((name!="AskUserQuestion" && name!="ExitPlanMode") || !Valid(id))continue;
            var input=Child(block,"input");
            var q=(input?.GetValueOrDefault("questions") as object[])?.OfType<Obj>().FirstOrDefault();
            string preview=Clean(Text(q,"question"));
            if(preview!="" && tail.prompts.GetValueOrDefault("")?.preview==preview)tail.prompts.Remove("");
            tail.prompts[id]=new Row{at=at,state=name=="AskUserQuestion"?"question":"plan",preview=preview};
        }
        if(Text(msg,"stop_reason") is "end_turn" or "stop_sequence"){
            string text=raw as string??Text(blocks.LastOrDefault(b=>Text(b,"type")=="text"),"text");
            var request=FinalRequest(text);
            if(request.state!="" && !tail.prompts.Any(p=>p.Key!="" && p.Value.preview==request.preview))
                tail.prompts[""]=new Row{at=at,state=request.state,preview=request.preview};
        }
        while(tail.prompts.Count>32)tail.prompts.Remove(tail.prompts.MinBy(x=>x.Value.at).Key);
    }
    static void ApplyClaudePrompt(Row row,Tail tail,double prompted){
        var (key,ask)=tail.prompts.Where(x=>x.Value.at>=prompted)
            .OrderByDescending(x=>x.Key!="").ThenByDescending(x=>x.Value.at).FirstOrDefault();
        if(ask==null || (row.blocked && (row.at>ask.at || key=="") && row.state!=ask.state))return;
        if(row.state=="interrupted" && row.at>ask.at)return;
        row.at=ask.at;
        row.state=ask.state;
        row.preview=ask.preview;
        row.detail="";
    }
}
