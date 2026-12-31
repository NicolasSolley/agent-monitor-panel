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
    }
}
