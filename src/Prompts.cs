using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Obj=System.Collections.Generic.Dictionary<string,object>;

internal partial class MonitorData {
    // Desktop clients sometimes offer suggested replies to a plain final
    // message. Only infer an ask from its closing sentence, never tool output,
    // reasoning or a question answered earlier in the same message.
    static readonly Regex DirectQuestion=new Regex(
        @"^(?:(?:should|shall|may|can|could|would|do|will|did|are|is|have|has|does|wouldn't|shouldn't)\s+(?:i|we|you|your|that|this|it|there)\b|"+
        @"(?:which|what|when|where|how|who)\b|(?:want|prefer|need|ready|okay|ok|happy)\b|"+
        @"(?:continue|proceed|go ahead|carry on|try again|sound good|looks? good|any changes|anything else)\b)",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static string QuestionPreview(string text){
        if(String.IsNullOrWhiteSpace(text))return "";
        string line=text.TrimEnd();
        line=line.Substring(line.LastIndexOf('\n')+1).Trim();
        if(line.Length>2000 || line.StartsWith('>') || line.StartsWith('\u0060') || line.StartsWith('#'))return "";
        line=line.Trim('*','_',' ');
        if(line.Length<2 || (!line.EndsWith('?') && !line.EndsWith('？')))return "";
        int start=line.LastIndexOfAny(new[]{'.','!','?'},line.Length-2);
        if(start>=0 && Char.IsWhiteSpace(line[start+1]))line=line.Substring(start+1).TrimStart(' ','*','_');
        if(line.StartsWith("- "))line=line.Substring(2).TrimStart();
        return DirectQuestion.IsMatch(line)?Clean(line):"";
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
            foreach(var block in blocks)
                if(Text(block,"type")=="tool_result")tail.prompts.Remove(Text(block,"tool_use_id"));
            if(Text(e,"isMeta")=="True" || Text(e,"promptSource")=="system" ||
                Text(Child(e,"origin"),"kind")=="task_notification")return;
            var input=(raw as string??Text(blocks.FirstOrDefault(b=>Text(b,"type")=="text"),"text")).TrimStart();
            if(input.Length==0 || input.StartsWith("<task-notification>") || input.StartsWith("<system-reminder>"))return;
            if(Text(e,"promptSource")=="human" || input.StartsWith("[Request interrupted by user") ||
               (!input.StartsWith('<') && !blocks.Any(b=>Text(b,"type")=="tool_result")))tail.prompts.Clear();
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
            tail.prompts[id]=new Row{at=at,state=name=="AskUserQuestion"?"question":"plan",preview=Clean(Text(q,"question"))};
        }
        if(Text(msg,"stop_reason") is "end_turn" or "stop_sequence"){
            string text=raw as string??Text(blocks.LastOrDefault(b=>Text(b,"type")=="text"),"text");
            string prompt=QuestionPreview(text);
            if(prompt!="")tail.prompts[""]=new Row{at=at,state="question",preview=prompt};
        }
        while(tail.prompts.Count>32)tail.prompts.Remove(tail.prompts.MinBy(x=>x.Value.at).Key);
    }
    static void ApplyClaudePrompt(Row row,Tail tail,double prompted){
        var ask=tail.prompts.Where(x=>x.Value.at>=prompted)
            .OrderByDescending(x=>x.Key!="").ThenByDescending(x=>x.Value.at).FirstOrDefault().Value;
        if(ask==null || (row.blocked && row.at>ask.at && row.state!=ask.state))return;
        if(row.state=="interrupted" && row.at>ask.at)return;
        row.at=ask.at;
        row.state=ask.state;
        row.preview=ask.preview;
        row.detail="";
    }
}
