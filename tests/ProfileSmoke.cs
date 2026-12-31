// Exercise the real local readers against isolated synthetic sessions.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal static class ProfileSmoke {
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private static readonly DateTime Start = DateTime.UtcNow.AddMinutes(-2);
    private static readonly double Epoch = (Start - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
    private static readonly string ThreadId = Guid.NewGuid().ToString();

    static void Check(bool ok, string label) {
        if (!ok) throw new InvalidOperationException(label);
        Console.WriteLine("PASS  " + label);
    }

    static string Put(string path, object data) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, Json.Serialize(data) + "\n");
        return path;
    }

    static string Claude(string root, string title) {
        Put(Path.Combine(root, "sessions", "42.json"), new {
            sessionId = ThreadId, entrypoint = "claude-desktop", kind = "interactive",
            name = title, status = "busy", statusUpdatedAt = (Epoch - 4) * 1000
        });
        return Put(Path.Combine(root, "projects", "example", ThreadId + ".jsonl"), new {
            sessionId = ThreadId, timestamp = Start.ToString("o"), type = "assistant",
            message = new { stop_reason = "tool_use", content = new[] { new { type = "tool_use", name = "Read" } } }
        });
    }

    static object Event(string kind, int seconds) {
        return new {
            type = "event_msg", timestamp = Start.AddSeconds(seconds).ToString("o"),
            payload = new { type = kind }
        };
    }

    static string Codex(string root, string title) {
        Put(Path.Combine(root, "session_index.jsonl"), new { id = ThreadId, thread_name = title });
        string day = Start.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
        return Put(Path.Combine(root, "sessions", day, "rollout-" + ThreadId + ".jsonl"), Event("task_started", 0));
    }

    static void CheckLists() {
        var approval = new Row { id = "a", state = "approval" };
        var question = new Row { id = "q", state = "question" };
        var working = new Row { id = "w", state = "working" };
        var done = new Row { id = "d", state = "yourTurn" };
        var rows = new[] { approval, question, working, done };
        var blocked = new[] { approval, question };
        var options = new PanelOptions { Finished = true };
        options.Order.Add(1);
        var shown = new SessionLists(options, rows);
        Check(shown.Sessions.SequenceEqual(rows) && shown.Waiting.SequenceEqual(blocked)
              && shown.HeadingCount == 4, "Finished turns appear in Sessions only, with no duplicate heading count");

        options.Finished = false;
        var hidden = new SessionLists(options, rows);
        Check(hidden.Sessions.SequenceEqual(new[] { approval, question, working })
              && hidden.Waiting.SequenceEqual(blocked) && hidden.HeadingCount == 3,
              "Hiding finished turns updates Sessions and its heading without hiding blockers");

        options.Order.Remove(0);
        options.Finished = true;
        var waiting = new SessionLists(options, rows);
        Check(waiting.Waiting.SequenceEqual(blocked) && waiting.HeadingCount == 2,
              "Waiting alone counts only sessions that need attention");
        Check(new SessionLists(options, new[] { working, done }).HeadingCount == 0,
              "Working and finished sessions do not inflate an empty Waiting heading");
    }

    static void Append(string log, object entry) {
        File.AppendAllText(log, Json.Serialize(entry) + "\n");
    }

    static void Hook(string local, string state, int seconds) {
        Put(Path.Combine(local, "AgentMonitor", "sessions", "claude-" + ThreadId + ".json"), new {
            agent = "claude", sessionId = ThreadId, state = state, since = Epoch + seconds, updated = Epoch + seconds
        });
    }

    static void EndTurn(string log, int seconds) {
        Append(log, new {
            sessionId = ThreadId, timestamp = Start.AddSeconds(seconds).ToString("o"), type = "assistant",
            message = new { role = "assistant", stop_reason = "end_turn" }
        });
    }

    static void CompleteJob(string log, string jobId, int seconds) {
        Append(log, new {
            sessionId = ThreadId, timestamp = Start.AddSeconds(seconds).ToString("o"),
            type = "queue-operation", operation = "enqueue",
            content = "<task-notification>\n<task-id>" + jobId + "</task-id>\n<status>completed</status>\n</task-notification>"
        });
    }

    static void CheckBackground(string home, int jobCount) {
        string local = Path.Combine(home, "local");
        string log = Claude(Path.Combine(home, ".claude"), "Background work");
        for (int i = 1; i <= jobCount; i++) {
            Append(log, new {
                sessionId = ThreadId, timestamp = Start.AddSeconds(i).ToString("o"), type = "user",
                message = new { role = "user", content = new[] { new { type = "tool_result", tool_use_id = "tool_" + i } } },
                toolUseResult = new { backgroundTaskId = "job_" + i }
            });
        }
        EndTurn(log, 3);
        Hook(local, "working", 4);
        // The desktop transcript writes this summary just after the Stop hook.
        Append(log, new {
            sessionId = ThreadId, timestamp = Start.AddSeconds(4).AddMilliseconds(22).ToString("o"),
            type = "system", subtype = "stop_hook_summary"
        });
        var reader = new MonitorData(home, local, true);
        var row = reader.Fetch(0).rows.Single();
        if (jobCount == 0) {
            Check(row.state == "working", "A late Stop summary cannot override a working hook when task IDs are unavailable");
            return;
        }
        if (jobCount == 1) {
            Check(row.state == "working" && row.detail.Contains("1 background"), "One active job is tracked");
            Hook(local, "yourTurn", 5);
            row = reader.Fetch(0).rows.Single();
            Check(row.state == "working" && row.detail.Contains("1 background"),
                  "A newer finished hook cannot dismiss a job without its completion event");
            Hook(local, "approval", 6);
            Check(reader.Fetch(0).rows.Single().state == "approval", "An approval request takes priority over background jobs");
            CompleteJob(log, "job_1", 10);
            Check(reader.Fetch(0).rows.Single().state == "approval",
                  "Finishing a background job does not dismiss an unanswered approval");
            Hook(local,"question",11);
            Append(log,new {
                sessionId=ThreadId, timestamp=Start.AddSeconds(12).ToString("o"),
                type="user",message=new {role="user",content="Continue"}
            });
            Check(reader.Fetch(0).rows.Single().state == "working", "A quick answer clears the earlier question");
            return;
        }
        Check(row.state == "working" && row.detail.Contains("2 background"), "Stop summary leaves two background jobs working");
        CompleteJob(log, "job_1", 5);
        row = reader.Fetch(0).rows.Single();
        Check(row.state == "working" && row.detail.Contains("1 background"), "A completion removes only its own background job");
        CompleteJob(log, "job_2", 6);
        row = reader.Fetch(0).rows.Single();
        Check(row.state == "working" && String.IsNullOrEmpty(row.detail),
              "After the last notification Claude is still working on its reply");
        EndTurn(log, 7);
        Hook(local, "yourTurn", 8);
        Check(reader.Fetch(0).rows.Single().state == "yourTurn", "A final reply and completed hook mark the turn done");
    }

    static void Run(string root) {
        string one = Path.Combine(root, "First profile");
        string two = Path.Combine(root, "Other \u03a9 profile");
        string localOne = Path.Combine(one, "local");
        string localTwo = Path.Combine(two, "local");
        string prefsOne = Path.Combine(localOne, "AgentMonitor");
        string prefsTwo = Path.Combine(localTwo, "AgentMonitor");

        var empty = new MonitorData(one, localOne, true);
        Check(empty.Fetch(2).rows.Count == 0 && empty.DetectAgent() == 2,
              "Empty profile waits for either provider without creating sessions");
        string log = Claude(Path.Combine(one, ".claude"), "First task");
        string events = Codex(Path.Combine(two, ".codex"), "Second task");
        var a = new MonitorData(one, localOne, true);
        var b = new MonitorData(two, localTwo, true);
        var first = PanelOptions.Load(prefsOne, a.DetectAgent());
        var second = PanelOptions.Load(prefsTwo, b.DetectAgent());
        Check(first.Agent == 0 && second.Agent == 1, "First run selects the locally available provider");
        Check(a.Fetch(2).rows.Single().title == "First task" && b.Fetch(2).rows.Single().title == "Second task",
              "Profiles stay isolated even with matching session IDs");
        Check(a.Fetch(1).rows.Count == 0 && b.Fetch(0).rows.Count == 0,
              "Absent providers return no sessions");

        Check(a.Fetch(0).rows.Single().state == "working", "Claude starts working");
        File.AppendAllText(log, Json.Serialize(new {
            sessionId = ThreadId, timestamp = Start.AddSeconds(3).ToString("o"),
            type = "assistant", message = new { stop_reason = "end_turn" }
        }) + "\n");
        Check(a.Fetch(0).rows.Single().state == "yourTurn", "Claude completion replaces stale busy metadata");
        Check(b.Fetch(1).rows.Single().state == "working", "Codex remains independent");
        File.AppendAllText(events, Json.Serialize(Event("request_user_input", 4)) + "\n");
        Check(b.Fetch(1).rows.Single().state == "question", "Codex requests input");
        File.AppendAllText(events, Json.Serialize(Event("task_complete", 5)) + "\n");
        Check(b.Fetch(1).rows.Single().state == "yourTurn", "Codex completes");

        first.Width = 2;
        first.Order.Add(5);
        second.Width = 0;
        second.Theme = 1;
        Check(first.Save(prefsOne) && second.Save(prefsTwo), "Save independent widget preferences");
        Claude(Path.Combine(two, ".claude"), "Second local Claude session");
        var reopened = new MonitorData(two, localTwo, true);
        Check(reopened.DetectAgent() == 2 && reopened.Fetch(2).rows.Count == 2,
              "Combined view discovers both providers");
        Put(Path.Combine(prefsTwo, "sessions", "claude-" + ThreadId + ".json"), new {
            agent = "claude", sessionId = ThreadId, state = "approval", updated = Epoch + 8
        });
        var merged = reopened.Fetch(2).rows;
        Check(merged.Count == 2 && merged.First().state == "approval" && merged.Last().agent == "codex",
              "Hook state merges without duplication and puts requests first");
        Check(a.Fetch(2).rows.Single().state == "yourTurn", "Second profile hook cannot affect first profile");
        var restored = PanelOptions.Load(prefsTwo, reopened.DetectAgent());
        Check(restored.Agent == 1 && restored.Width == 0 && restored.Theme == 1 && !restored.Has(5)
              && reopened.Fetch(restored.Agent).rows.Single().title == "Second task",
              "Saved preference wins when another provider becomes available");
        Check(PanelOptions.Load(prefsOne, a.DetectAgent()).Has(5),
              "The other profile retains its own widgets");

        string altClaude = Path.Combine(two, "custom Claude data");
        string altCodex = Path.Combine(two, "custom Codex data");
        Claude(altClaude, "Alternate Claude");
        Codex(altCodex, "Alternate Codex");
        Put(Path.Combine(prefsTwo, "sessions", "codex-example.json"), new {
            agent = "codex", sessionId = Guid.NewGuid().ToString(), state = "working", updated = Epoch + 10
        });
        var usage = new { fetchedAt = Epoch, fiveHour = new { percent = 42, resetsAt = Epoch + 3600 } };
        Put(Path.Combine(prefsTwo, "snapshot.json"), new { claude = usage, codex = usage });
        var custom = new MonitorData(two, localTwo, true, altClaude, altCodex);
        Check(custom.DetectAgent() == 2 && custom.Fetch(0).rows.Single().title == "Alternate Claude"
              && custom.Fetch(1).rows.Single().title == "Alternate Codex",
              "Explicit config paths select the right session roots");
        var customBoard=custom.Fetch(2);
        Check(customBoard.rows.Count==2 && customBoard.rows.All(r=>r.state=="working") &&
              customBoard.accounts.All(x=>x.limits.Count==0),
              "Default hooks and plan snapshots stay out of custom profiles");
        Check(reopened.Fetch(2).accounts.All(x=>x.limits.Single().percent==42),
              "Default profiles can use saved percentages");
        var invalid=new MonitorData(two,localTwo,true,"relative",".");
        Check(invalid.Fetch(2).rows.Count==0,"Invalid overrides cannot fall back to default sessions");

        CheckLists();
        CheckBackground(Path.Combine(root, "Two jobs"), 2);
        CheckBackground(Path.Combine(root, "Missing job history"), 0);
        CheckBackground(Path.Combine(root, "Approval during job"), 1);
    }

    public static int Main() {
        try {
            Run(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Guid.NewGuid().ToString("N")));
            return 0;
        } catch (Exception e) {
            Console.Error.WriteLine("FAIL  " + e.Message);
            return 1;
        }
    }
}
