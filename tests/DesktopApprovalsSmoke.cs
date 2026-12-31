using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Json = System.Text.Json.JsonSerializer;

internal static class DesktopApprovalsSmoke {
    const string Method = "mcpServer/elicitation/request";

    public static void Check(string root) {
        foreach (bool packaged in new[] { true, false })
            CheckLogs(Path.Combine(root, packaged ? "packaged" : "direct"), packaged);
    }

    static void CheckLogs(string home, bool packaged) {
        string local = Path.Combine(home, "local");
        string app = packaged ? Path.Combine(local, "Packages", "OpenAI.Codex_TEST", "LocalCache", "Local") : local;
        var start = DateTime.UtcNow.AddMinutes(-3);
        string day = start.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        string logs = Directory.CreateDirectory(Path.Combine(app, "Codex", "Logs", day)).FullName;
        string thread = Guid.NewGuid().ToString();
        string other = Guid.NewGuid().ToString();
        string instance = Guid.NewGuid().ToString();
        string requests = Path.Combine(logs, $"codex-desktop-{instance}-123-t0-i1-000041-0.log");
        string responses = Path.Combine(logs, $"codex-desktop-{instance}-456-t0-i1-000224-0.log");
        string unrelated = Path.Combine(logs, $"codex-desktop-{Guid.NewGuid()}-456-t0-i1-000224-0.log");
        int tick = 0;
        DateTime Next() => start.AddSeconds(++tick);
        string Rollout(string folder, string id) {
            string dir = Directory.CreateDirectory(Path.Combine(folder, "sessions", day)).FullName;
            string path = Path.Combine(dir, "rollout-" + id + ".jsonl");
            Emit(path, new { type = "task_started" });
            return path;
        }
        void Emit(string path, object payload) => File.AppendAllText(path, Json.Serialize(new {
            type = "event_msg", timestamp = Next().ToString("o"), payload
        }) + "\n");
        void Log(string file, string line) => File.AppendAllText(file,
            Next().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + " info " + line + "\n");
        string Reveal(string id, int number, string host = "local") =>
            $"[electron-message-handler] [windows-review-request] reveal requested conversationId={id} " +
            $"hostId={host} method={Method} requestId={number} wasMinimized=false";
        string Reply(int number, string method = Method) =>
            $"[host-app-server-manager] Sending server response id={number} method={method} " +
            "response={\"action\":\"accept\",\"content\":{}}";
        string standard = Path.Combine(home, ".codex");
        string rollout = Rollout(standard, thread);
        foreach (string file in new[] { requests, responses, unrelated }) File.WriteAllText(file, "");
        MonitorData Open() => new MonitorData(home, local, true);
        var monitor = Open();
        void Expect(string state, string scenario, string otherState = null) {
            var rows = monitor.Fetch(1).rows;
            if (rows.Count != (otherState == null ? 1 : 2) ||
                !rows.Any(r => r.id == thread && r.agent == "codex" && r.state == state) ||
                (otherState != null && !rows.Any(r => r.id == other && r.agent == "codex" && r.state == otherState)))
                throw new InvalidOperationException(scenario + " returned " +
                    string.Join(", ", rows.Select(r => r.id + " " + r.state)));
            var view=new SessionLists(new PanelOptions(),rows);
            if(state=="approval" && (view.Waiting.Count(r=>r.id==thread)!=1 ||
                view.Sessions.Any(r=>r.id==thread) || view.DisplayOrder(new PanelOptions()).First()!=1))
                throw new InvalidOperationException("The pending approval must appear once in Waiting on you");
            Console.WriteLine("PASS  Codex " + (packaged ? "packaged" : "direct") + " logs " + scenario);
        }

        Log(requests, Reveal(thread, 21, "remote"));
        Log(requests, "[renderer] quoted text " + Reveal(thread, 22));
        Expect("working", "ignore remote hosts and quoted review requests");
        Log(requests, Reveal(thread, 30));
        Expect("approval", "show a single approval for the running session");
        Emit(rollout, new { type = "exec_command_end", call_id = "other-command" });
        Log(responses, Reply(301));
        Log(responses, Reply(30, "item/commandExecution/requestApproval"));
        Log(responses, "[renderer] quoted text " + Reply(30));
        Expect("approval", "preserve requests across unrelated work, IDs, methods and quoted responses");
        Log(unrelated, Reply(30));
        Expect("approval", "isolate identical request IDs from another desktop instance");
        monitor = Open();
        Expect("approval", "recover pending requests after a restart");

        string custom = Path.Combine(home, "custom");
        Rollout(custom, thread);
        monitor = new MonitorData(home, local, true, null, custom);
        Expect("working", "leave custom CODEX_HOME sessions alone even with a matching ID");
        monitor = Open();
        Expect("approval", "keep the original profile's request pending");
        Log(responses, Reply(30));
        Expect("working", "match responses across files from the same desktop instance");
        monitor = Open();
        Expect("working", "do not revive an answered request on restart");

        Rollout(standard, other);
        Log(requests, Reveal(thread, 40));
        Log(requests, Reveal(thread, 41));
        Log(requests, Reveal(other, 42));
        monitor = Open();
        Expect("approval", "route concurrent approvals to the correct sessions", "approval");
        Log(responses, Reply(42));
        Expect("approval", "release only the session that received an answer", "working");
        Log(responses, Reply(41));
        Expect("approval", "retain the first request when the second is answered", "working");
        Log(responses, Reply(40));
        Expect("working", "resume both sessions after every answer", "working");
        monitor = Open();
        Expect("working", "replay interleaved files without repeating approvals", "working");
    }
}
