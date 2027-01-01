using System;
using System.IO;
using System.Linq;
using System.Globalization;
using Json=System.Text.Json.JsonSerializer;

internal static class CodexPromptsSmoke {
    public static void Check(string root){
        var home=Path.Combine(root,"Codex prompts");
        var local=Path.Combine(home,"local");
        var id=Guid.NewGuid().ToString();
        var start=DateTime.UtcNow.AddMinutes(-2);
        var log=Path.Combine(home,".codex","sessions",start.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture),"rollout-"+id+".jsonl");
        var hook=Path.Combine(local,"AgentMonitor","sessions","codex-test.json");
        Directory.CreateDirectory(Path.GetDirectoryName(log));
        Directory.CreateDirectory(Path.GetDirectoryName(hook));
        var monitor=new MonitorData(home,local,true);
        int n=0;
        string Record(object payload,string type="event_msg")=>
            Json.Serialize(new{type,timestamp=start.AddSeconds(++n).ToString("o"),payload})+"\n";
        void Emit(object payload,string type="event_msg")=>File.AppendAllText(log,Record(payload,type));
        void Hook(string state,string detail="")=>File.WriteAllText(hook,Json.Serialize(new{
            agent="codex",sessionId=id,state,detail,updated=new DateTimeOffset(start.AddSeconds(++n)).ToUnixTimeSeconds()
        }));
        void Expect(string state,string label,string preview=""){
            var row=monitor.Fetch(1).rows.Single();
            if(row.state!=state||row.preview!=preview)
                throw new InvalidOperationException(label+" returned "+row.state+" "+row.preview);
            Console.WriteLine("PASS  Codex "+label);
        }
        void Ask(string call,string title)=>Emit(new{
            type="function_call",call_id=call,name="request_user_input_async",
            arguments=Json.Serialize(new{questions=new[]{new{title,options=new[]{"Yes","No"}}}})
        },"response_item");
        void Output(string call)=>Emit(new{type="function_call_output",call_id=call,output="Question delivered"},"response_item");
        string Reply(string call)=>"<send_user_message_question_reply>"+Json.Serialize(new[]{
            new{questionItemId=Json.Serialize(new object[]{"request_user_input_async",call,0}),answer="Yes"}
        })+"</send_user_message_question_reply>";
        object[] Content(string text)=>new object[]{new{type="input_text",text}};
        void User(string text)=>Emit(new{type="message",role="user",content=Content(text)},"response_item");

        Emit(new{type="task_started"});
        Ask("ask_1","Use the blue theme?");
        Output("ask_1");
        Emit(new{type="exec_command_end",call_id="another"});
        Emit(new{type="item_completed",item=new{type="CommandExecution"}});
        Hook("working");
        Expect("question","async delivery, other tools and a working hook preserve the question","Use the blue theme?");
        Emit(new{type="task_complete",last_agent_message="The build finished."});
        Hook("done");
        monitor=new MonitorData(home,local,true);
        Expect("question","restart and unrelated completion do not answer an async question","Use the blue theme?");
        Ask("ask_12","Create the package?");
        User(Reply("ask_12"));
        Emit(new{type="item_completed",item=new{type="UserMessage",content=Content(Reply("ask_12"))}});
        Expect("question","reply and repeated UserMessage resolve only the exact call","Use the blue theme?");
        User(Reply("ask_1"));
        Expect("working","matching structured reply clears the pending request");
        Emit(new{type="function_call",name="request_permissions",call_id="permit",arguments="{\"reason\":\"Save the file\"}"},"response_item");
        Output("another");
        Emit(new{type="patch_apply_end",call_id="another"});
        Hook("done");
        Expect("approval","unrelated tool output cannot clear an approval","Save the file");
        Output("permit");
        Expect("working","matching permission output resumes work");
        Emit(new{type="exec_approval_request",call_id="exec"});
        Emit(new{type="exec_command_end",call_id="other"});
        Expect("approval","command approvals survive mismatched completions");
        Emit(new{type="exec_command_begin",call_id="exec"});
        Expect("working","approved command start resolves the matching prompt");
        Emit(new{type="function_call",name="request_user_input",call_id="sync",arguments=Json.Serialize(new{
            questions=new[]{new{question="Pick a size"}}
        })},"response_item");
        Expect("question","sync question text is read from arguments","Pick a size");
        Output("sync");
        Expect("working","synchronous answer resumes work");
        Emit(new{type="request_user_input"});
        Emit(new{type="task_complete"});
        Expect("yourTurn","explicit turn end resolves a synchronous request");
        Emit(new{type="task_complete",last_agent_message="Build passed. Should I run the tests?"});
        Expect("question","a final direct question needs attention","Should I run the tests?");
        Emit(new{type="task_started"});
        Emit(new{type="item_completed",item=new{type="UserMessage",content=Array.Empty<object>()}});
        Emit(new{type="exec_command_end",call_id="background"});
        Emit(new{type="task_complete",last_agent_message="Export finished."});
        Expect("question","unrelated task starts and completions preserve a direct question","Should I run the tests?");
        Emit(new{type="user_message",message="Yes please"});
        Emit(new{type="message",role="assistant",phase="commentary",content=Content("Should I run the tests?")},"response_item");
        Expect("working","normal input clears the question and commentary cannot recreate it");
        Emit(new{type="message",role="assistant",phase="final_answer",content=Content("Which size do you want?")},"response_item");
        Emit(new{type="task_complete"});
        Expect("question","final assistant content survives an empty completion","Which size do you want?");
        User("Small");
        const string review="Does the revised layout work for you?";
        Emit(new{type="agent_message",phase="final_answer",message="The preview is ready. **"+review+"**"});
        Emit(new{type="exec_command_begin",call_id="watcher"});
        Expect("question","a review question stays visible while a command runs",review);
        Emit(new{type="exec_approval_request",call_id="confirm"});
        Hook("done","Please confirm before I publish.");
        Expect("approval","an explicit approval outranks an inferred question");
        Emit(new{type="exec_approval_response",call_id="confirm"});
        Expect("question","resolving one request restores the other",review);
        User("Yes");
        Expect("working","answering a review question returns to the active task");
        Emit(new{type="task_complete",last_agent_message=review});
        Ask("repeat",review);
        Output("repeat");
        User("Also check the profile page");
        Expect("question","a steering message does not resolve a pending tool request",review);
        User(Reply("repeat"));
        Expect("working","a matching reply clears both copies of the same question");
        Ask("ask_3","Can I proceed?");
        Emit(new{type="turn_aborted"});
        Expect("interrupted","cancellation clears outstanding prompts");
        var split=Record(new{type="request_user_input",question="Continue?"});
        File.AppendAllText(log,split[..^8]);
        Expect("interrupted","partial JSONL records cannot change the current state");
        File.AppendAllText(log,split[^8..]);
        Expect("question","next append completes a split question","Continue?");
        File.AppendAllText(log,new string('x',2*1024*1024+16)+"\n");
        Emit(new{type="exec_command_end",call_id="other"});
        Expect("question","large tool results do not discard in-memory requests","Continue?");
        User("Yes");
        Expect("working","ordinary user input clears unresolved requests");
        File.WriteAllText(log,Record(new{type="task_complete",last_agent_message="Done."}));
        Expect("yourTurn","a replaced transcript resets old state");
        Hook("done","The report is ready. Please confirm before I publish.");
        Expect("input","a final hook can report a request without a question mark","Please confirm before I publish.");
        Hook("Needs approval");
        Expect("approval","a spaced approval status is recognized");
        CheckQuestionDismissals(root);
    }

    static void CheckQuestionDismissals(string root){
        var home=Path.Combine(root,"Codex skipped questions");
        var local=Path.Combine(home,"local");
        var start=DateTime.UtcNow.AddMinutes(-3);
        var folder=Directory.CreateDirectory(Path.Combine(home,".codex","sessions",
            start.ToString("yyyy/MM/dd",CultureInfo.InvariantCulture))).FullName;
        string id=Guid.NewGuid().ToString(),other=Guid.NewGuid().ToString();
        string log=Path.Combine(folder,"rollout-"+id+".jsonl");
        var monitor=new MonitorData(home,local,true);
        var options=new PanelOptions();
        int n=0;
        void Emit(object payload,string type="event_msg")=>File.AppendAllText(log,Json.Serialize(new{
            type,timestamp=start.AddSeconds(++n).ToString("o"),payload
        })+"\n");
        void Ask(string call,params string[] titles){
            Emit(new{type="function_call",call_id=call,name="request_user_input_async",
                arguments=Json.Serialize(new{questions=titles.Select(title=>new{title})})},"response_item");
            Emit(new{type="function_call_output",call_id=call,output=Json.Serialize(new{accepted=true})},"response_item");
        }
        void Reply(string call,int index){
            string text="<send_user_message_question_reply>"+Json.Serialize(new[]{
                new{questionItemId=Json.Serialize(new object[]{"request_user_input_async",call,index}),answer="OK"}
            })+"</send_user_message_question_reply>";
            Emit(new{type="message",role="user",content=new[]{new{type="input_text",text}}},"response_item");
        }
        Row Current(string session)=>monitor.Fetch(1,options.HiddenQuestions).rows.Single(r=>r.id==session);
        void Verify(bool ok,string label){
            if(!ok)throw new InvalidOperationException(label);
            Console.WriteLine("PASS  Codex "+label);
        }
        Row Pending(string title){
            var row=Current(id);
            Verify(row.state=="question" && row.preview==title && !string.IsNullOrEmpty(row.questionKey),
                "dismissible question is visible: "+title);
            return row;
        }

        const string call="call_private_42",first="Keep the private draft?";
        Emit(new{type="task_started"});
        Ask(call,first);
        Emit(new{type="user_message",message="Also update the test suite"});
        Emit(new{type="exec_command_end",call_id="other_tool"});
        Emit(new{type="task_complete",last_agent_message="Tests passed."});
        // Same call, question index, text and time, but a different session.
        File.Copy(log,Path.Combine(folder,"rollout-"+other+".jsonl"));
        var question=Pending(first);
        Verify(options.DismissQuestion(question) && !options.DismissQuestion(question) &&
            options.HiddenQuestions.Count==1,"dismiss a skipped item only once");
        Verify(Current(id).state=="yourTurn","dismissal after completion restores Done");
        Verify(Current(other).state=="question" && Current(other).questionKey!=question.questionKey,
            "an identical request in another session stays open");
        Verify(options.Save(local),"save the local question dismissal");
        var saved=File.ReadAllText(Path.Combine(local,"panel-settings.json"));
        Verify(!saved.Contains(call) && !saved.Contains(first),"persist neither the raw call ID nor the question text");
        options=PanelOptions.Load(local);
        monitor=new MonitorData(home,local,true);
        Verify(Current(id).state=="yourTurn" && Current(other).state=="question",
            "restart respects the local dismissal and keeps the other session visible");
        Verify(monitor.Fetch(1).rows.Single(r=>r.id==id).preview==first,
            "a local dismissal does not answer the original Codex question");

        Emit(new{type="task_started"});
        Ask("later",first);
        var later=Pending(first);
        Ask("next","Add another test?");
        Verify(later.questionKey!=question.questionKey && options.DismissQuestion(later),
            "a later call with the same text is independently dismissible");
        var next=Pending("Add another test?");
        Emit(new{type="exec_approval_request",call_id="command"});
        Verify(Current(id).state=="approval","an approval takes priority over an earlier optional question");
        Verify(options.DismissQuestion(next),"dismiss a question without discarding a concurrent approval");
        var approval=Current(id);
        Verify(approval.state=="approval" && string.IsNullOrEmpty(approval.questionKey) &&
            !options.DismissQuestion(approval),"an approval cannot be dismissed as a skipped question");
        Emit(new{type="exec_approval_response",call_id="command"});
        Verify(Current(id).state=="working","after approval the hidden questions stay hidden");
        Emit(new{type="request_user_input",call_id="sync",question="Pick a size"});
        var sync=Current(id);
        Verify(sync.state=="question" && string.IsNullOrEmpty(sync.questionKey) &&
            !options.DismissQuestion(sync),"synchronous questions cannot be dismissed");
        Emit(new{type="request_user_input_response",call_id="sync"});

        Ask("batch","First choice?","Second choice?");
        var one=Pending("First choice?");
        Verify(options.DismissQuestion(one),"dismiss one item in a multi-question call");
        var two=Pending("Second choice?");
        Verify(one.questionKey!=two.questionKey && options.DismissQuestion(two) && Current(id).state=="working",
            "dismiss the second item separately and restore the running session");
        Ask("answers","Which version?","Which language?");
        Reply("answers",0);
        Reply("answers",0);
        Pending("Which language?");
        int hidden=options.HiddenQuestions.Count;
        Reply("answers",1);
        Verify(Current(id).state=="working" && options.HiddenQuestions.Count==hidden,
            "real replies resolve only their own index and need no local dismissals");
        monitor=new MonitorData(home,local,true);
        Verify(Current(id).state=="working","replaying the rollout keeps answered and hidden items resolved");
        Ask("optional","Show a preview?");
        Emit(new{type="request_user_input",call_id="blocking",question="Which path?"});
        Verify(Current(id).preview=="Which path?" && !Current(id).canDismissQuestion,
            "a blocking question takes priority over a dismissible one");
        Emit(new{type="request_user_input_response",call_id="blocking"});
        Pending("Show a preview?");
        Emit(new{type="exec_approval_request",call_id="protect"});
        Ask("large",Enumerable.Range(0,32).Select(i=>"Choice "+i+"?").ToArray());
        Verify(Current(id).state=="approval","a large batch cannot push out an approval");
    }
}
