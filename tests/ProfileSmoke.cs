// Exercise the real local readers against isolated synthetic sessions.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Json = System.Text.Json.JsonSerializer;
using Obj = System.Collections.Generic.Dictionary<string, object>;

internal static class ProfileSmoke {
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

    static void CheckJson(string home) {
        const long instance = 638724955551234567L;
        var record = PanelJson.Decode("\uFEFF{\"title\":\"Caf\u00e9 \\u03a9\",\"message\":{\"active\":true," +
                                      "\"items\":[null,7,638724955551234567,13.25,2.75e2]}}");
        Check(record["title"] as string == "Caf\u00e9 \u03a9" && record["message"] is Obj,
              "Unicode session titles and nested objects survive JSON decoding");
        var message = (Obj)record["message"];
        var items = (object[])message["items"];
        Check(message["active"] is true && items[0] == null && (int)items[1] == 7 && (long)items[2] == instance
              && (decimal)items[3] == 13.25m && (double)items[4] == 275,
              "Arrays retain nulls, booleans, exact integers, decimals and exponent values");
        string deep = "{\"items\":" + new string('[', 56) + "0" + new string(']', 56) + "}";
        string large = "{\"title\":\"" + new string('a', 1_100_000) + "\"}";
        Check(PanelJson.Decode(deep) == null && PanelJson.Decode(large) == null &&
              PanelJson.Decode("{\"partial\":") == null && PanelJson.Decode("{\"n\":1e999}") == null,
              "Oversized, deeply nested, incomplete and non-finite events are ignored");

        var local = Path.Combine(home, "local");
        var prefs = Path.Combine(local, "AgentMonitor");
        Directory.CreateDirectory(prefs);
        File.WriteAllText(Path.Combine(prefs, "panel-settings.json"),
            "{\"Order\":[2,0],\"Details\":false,\"Heading\":\"legacy\",\"Pixels\":294}", System.Text.Encoding.UTF8);
        var options = PanelOptions.Load(prefs, 2);
        Check(options.Agent == 2 && !options.Details && options.Order.SequenceEqual(new[] { 2, 0 }),
              "A legacy settings file without an agent keeps its layout and uses the detected provider");
        Put(Path.Combine(prefs, "history.json"), new { claude = new[] { new object[] { Epoch, 42.5, null } } });
        var account = new MonitorData(home, local, true).Fetch(0).accounts.Single();
        Check(account.series[300].Single().percent == 42.5, "Nested usage history arrays retain measured percentages");
        DesktopUsage.Save(prefs, instance, new System.Collections.Generic.List<Meter> {
            new Meter { at = Epoch, minutes = 300, percent = 21.75, reset = Epoch + 3600 }
        });
        Check(DesktopUsage.Load(prefs, instance, Epoch + 60).Single().percent == 21.75
              && !DesktopUsage.Load(prefs, instance + 1, Epoch + 60).Any(),
              "Saved usage preserves app start ticks without rounding to a different instance");
    }

    static void CheckPanelFold(string root) {
        var options=PanelOptions.Load(root,2);
        var fold=new PanelFold();
        long now=100;
        var claude=new Row{agent="claude",id="same",state="working",at=10};
        var codex=new Row{agent="codex",id="same",state="working",at=10};
        bool Mini(params Row[] rows)=>fold.ShouldCollapse(options,rows,now);
        Check(!options.CollapseBetweenUpdates && !Mini(), "The panel starts expanded by default");
        fold.SetManual(true);
        Check(Mini() && !Mini(claude), "Manual collapse works until a new session arrives");
        options.CollapseBetweenUpdates=true;
        options.HiddenTitlesHeight=257;
        options.HideWidgetTitles=true;
        Check(options.Save(root) && PanelOptions.Load(root).CollapseBetweenUpdates &&
            PanelOptions.Load(root).PreferredHeight==257, "Auto-collapse and expanded dimensions persist independently");
        Check(Mini(claude,codex), "Enabling automatic collapse ignores existing work");
        claude.at++;claude.detail="Running tests";
        Check(Mini(codex,claude), "Tool events and row order do not wake the panel");
        claude.state="yourTurn";
        Check(!Mini(claude,codex), "A completion opens the panel");
        now+=PanelFold.ShowMilliseconds-1;
        codex.at++;
        Check(!Mini(codex,claude), "Completion stays visible for the entire interval");
        now++;
        Check(Mini(claude,codex), "Background work does not extend the completion interval");
        claude.at+=2;
        Check(!Mini(claude,codex), "A second turn completed between polls reopens the panel");
        now+=20000;
        Check(Mini(claude,codex), "Quiet sessions shrink to the arrow again");
        foreach(string state in new[]{"question","approval","plan","input","error","unavailable"}){
            codex.state=state;
            bool shown=!Mini(claude,codex);
            now+=60000;
            Check(shown && !Mini(claude,codex) && fold.NeedsAttention, state+" stays visible until resolved");
        }
        codex.state="approval";
        Mini(codex);
        fold.SetManual(true);
        Check(Mini(codex), "An acknowledged request can be tucked away manually");
        codex.at++;
        Check(!Mini(codex), "A different approval in the same session reopens the panel");
        codex.state="working";
        Check(!Mini(codex), "Resuming after an approval shows the new status");
        now+=20000;
        Check(Mini(codex), "Activity returns to the tab after a resumed task");
        fold.SetManual(false);
        now+=20000;
        Check(!Mini(codex), "Explicit expansion stays open");
        fold.SetManual(true);
        options.Finished=false;
        codex.state="yourTurn";
        Check(Mini(codex), "Hidden completions do not wake the panel");
        options.Agent=0;
        claude.state="question";
        Check(!Mini(claude) && !new PanelFold().ShouldCollapse(options,new[]{claude},now),
              "A pending request opens on first load or an agent switch");
        options.CollapseBetweenUpdates=false;
        Check(!Mini(), "Turning off automatic collapse restores the full panel");
    }

    static void CheckTabStatus() {
        var options=new PanelOptions{Agent=2,CollapseBetweenUpdates=true};
        var fold=new PanelFold();
        var claude=new Row{agent="claude",id="same",state="working",at=1};
        var codex=new Row{agent="codex",id="same",state="working",at=2};
        TabStatus Status(params Row[] rows){
            fold.ShouldCollapse(options,rows,100);
            return fold.Status;
        }
        Check(Status()==TabStatus.Idle && Status(claude,codex)==TabStatus.Working,
            "An empty tab is idle and two working agents show work in progress");
        foreach(string state in new[]{"question","approval","input","plan","error","unavailable"}){
            codex.state=state;
            Check(Status(claude,codex)==TabStatus.NeedsYou && Status(codex,claude)==TabStatus.NeedsYou,
                "The tab prioritizes "+state+" over work in either order");
        }
        fold.SetManual(true);
        Check(fold.ShouldCollapse(options,new[]{claude},101) && fold.Status==TabStatus.Working,
            "A vanished request restores the working color without reopening");
        codex.state="yourTurn";
        Check(Status(codex,claude)==TabStatus.Working && Status(claude,codex)==TabStatus.Working,
            "One completion never hides the other active session");
        claude.state="yourTurn";
        Check(Status(claude,codex)==TabStatus.Done, "All visible sessions finished");
        claude.state="interrupted";
        Check(Status(claude,codex)==TabStatus.Idle, "A paused session prevents an all-done signal");
        claude.state="idle";
        Check(Status(claude,codex)==TabStatus.Idle, "A standing-by session prevents an all-done signal");
        options.Finished=false;
        Check(Status(codex)==TabStatus.Idle, "A hidden completion does not turn the tab green");
        options.Finished=true;
        Check(options.DismissDone(codex) && Status(codex)==TabStatus.Idle,
            "Dismissed completions do not turn the tab green");
        var extra=new Row{agent="claude",id="other",state="approval"};
        Check(Status(claude,codex,extra)==TabStatus.NeedsYou,
            "Another conversation from the same agent can still need attention");
    }

    static void CheckLists() {
        var left=new Row{agent="claude",id="a",state="working",at=Epoch};
        var middle=new Row{agent="claude",id="b",state="working",at=Epoch+2};
        var right=new Row{agent="codex",id="a",state="working",at=Epoch+1};
        var stable=new[]{left,middle,right};
        var prefs=new PanelOptions();
        var baseline=new SessionLists(prefs,stable).Sessions;
        left.at+=42;middle.title="Renamed";right.at+=52;
        Check(new SessionLists(prefs,stable.Reverse()).Sessions.SequenceEqual(baseline),
            "New replies, renames and discovery order never shuffle sessions");
        left.state="yourTurn";middle.state="interrupted";
        Check(new SessionLists(prefs,stable).Sessions.SequenceEqual(new[]{middle,right,left}),
            "Done follows both paused and working sessions");
        left.state="working";right.state="question";
        var split=new SessionLists(prefs,stable);
        Check(split.Waiting.Single()==right && split.Sessions.SequenceEqual(new[]{left,middle}),
            "A request moves to Waiting and a resumed session returns to its slot");
        right.state="working";
        Check(new SessionLists(prefs,stable.Reverse()).Sessions.SequenceEqual(baseline),
            "Answering a question restores the same session order");
        var approval = new Row { id = "a", state = "approval" };
        var question = new Row { id = "q", state = "question" };
        var working = new Row { id = "w", state = "working" };
        var done = new Row { id = "d", state = "yourTurn" };
        var rows = new[] { approval, question, working, done };
        var blocked = new[] { approval, question };
        var options = new PanelOptions { Finished = true };
        options.Order.Add(1);
        var shown = new SessionLists(options, rows);
        Check(shown.Sessions.SequenceEqual(new[]{working,done}) && shown.Waiting.SequenceEqual(blocked),
              "Requests appear in Waiting only and finished turns appear in Sessions only");
        foreach(int agent in new[]{0,1,2}){
            options.Agent=agent;
            Check(options.Heading=="Agent Monitor","The panel title stays the same for provider selection "+agent);
        }

        options.Finished = false;
        var hidden = new SessionLists(options, rows);
        Check(hidden.Sessions.SequenceEqual(new[] { working })
              && hidden.Waiting.SequenceEqual(blocked),
              "Hiding finished turns keeps requests in Waiting");

        options.Finished = true;
        var requests = new[] { approval, question, new Row { state = "input" },
                               new Row { state = "plan" }, new Row { state = "error" } };
        options.Order.Remove(1);
        var sessionsOnly = new SessionLists(options, requests);
        Check(sessionsOnly.Sessions.Count == 0 && sessionsOnly.Waiting.SequenceEqual(requests)
              && sessionsOnly.DisplayOrder(options).SequenceEqual(new[] { 1, 0 }) && !options.Has(1),
              "A Sessions-only layout temporarily shows Waiting for pending requests");
        Check(new SessionLists(options, new[] { working }).DisplayOrder(options).SequenceEqual(new[] { 0 }),
              "Waiting disappears again from a Sessions-only layout when the request clears");
        options.Order.Add(1);
        var both = new SessionLists(options, requests);
        Check(both.Waiting.SequenceEqual(requests) && both.Sessions.Count == 0
              && both.DisplayOrder(options).SequenceEqual(new[] { 1, 0 }),
              "Every request type appears once in Waiting above Sessions");
        options.Order.Remove(0);
        var waiting = new SessionLists(options, rows);
        Check(waiting.Waiting.SequenceEqual(blocked),
              "Waiting alone counts only sessions that need attention");
        Check(new SessionLists(options, new[] { working, done }).Waiting.Count == 0,
              "Working and finished sessions do not inflate an empty Waiting heading");
    }

    static void CheckFinishedTurns(string root) {
        var options = new PanelOptions();
        var done = new Row { id = "turn", state = "yourTurn", at = Epoch, title = "PrivateTitle",
                             detail = "PrivateDetail", preview = "PrivatePreview" };
        var other = new Row { id = "another", state = "yourTurn", at = Epoch - 86400 };
        var codex = new Row { agent = "codex", id = "turn", state = "yourTurn", at = Epoch };
        var request = new Row { id = "turn", state = "approval", at = Epoch + 1 };
        var working = new Row { id = "turn", state = "working", at = Epoch + 1 };
        Check(options.ShowRow(other) && options.DismissDone(done) && !options.DismissDone(done),
              "Completed turns remain visible until individually dismissed");
        var lists = new SessionLists(options, new[] { done, other, codex, request });
        Check(lists.Sessions.SequenceEqual(new[] { other, codex }) && lists.Waiting.Single() == request,
              "Dismissing a completion leaves other sessions, matching IDs on other agents and requests visible");
        Check(options.DismissDone(other) && options.Save(root), "Multiple independent dismissals can be saved");
        string settings = Path.Combine(root, "panel-settings.json");
        Check(!File.ReadAllText(settings).Contains("Private"), "Dismissals store no title, detail or preview");
        options = PanelOptions.Load(root);
        Check(!options.ShowRow(done) && !options.ShowRow(other) && options.ShowRow(codex),
              "Only the selected completions stay hidden after reopening");
        var rounded = new Row { id = "turn", state = "yourTurn", at = Epoch + 0.0001 };
        options.Observe(rounded);
        options.Observe(new Row { agent = "codex", id = "turn", state = "working", at = Epoch + 1 });
        Check(!options.ShowRow(rounded), "Timestamp rounding and activity on another provider keep the dismissal intact");
        options.Observe(working);
        Check(options.ShowRow(working) && options.ShowRow(done) && !options.ShowRow(other),
              "Resumed work clears only its own stale dismissal");
        options.DismissDone(done);
        options.Observe(request);
        Check(options.ShowRow(request) && options.ShowRow(done), "An approval reopens a previously dismissed session");
        options.DismissDone(done);
        var next = new Row { id = done.id, state = "yourTurn", at = Epoch + 2 };
        Check(options.ShowRow(next), "A later completion appears even when the intervening work was missed");
        options.Observe(next);
        Check(options.ShowRow(done) && options.DismissDone(next), "The new completion can be dismissed independently");
        options.Observe(done);
        options.Observe(working);
        Check(!options.DismissDone(done) && !options.ShowRow(next),
              "Stale activity and older clicks cannot undo a newer dismissal");
        Check(!options.DismissDone(null) && !options.DismissDone(working) && !options.DismissDone(request) &&
              !options.DismissDone(new Row { state = "yourTurn", at = Epoch }) &&
              !options.DismissDone(new Row { state = "yourTurn", id = "invalid/id", at = Epoch }) &&
              !options.DismissDone(new Row { state = "yourTurn", agent = "unknown", id = "x", at = Epoch }) &&
              new[] { 0d, -1d, double.NaN, double.PositiveInfinity }
                  .All(at => !options.DismissDone(new Row { state = "yourTurn", id = "x", at = at })),
              "Invalid rows and active requests cannot be dismissed");
        for (int i = 0; i < 300; i++)
            options.DismissDone(new Row { state = "yourTurn", id = "item" + i, at = Epoch + i });
        Check(options.Dismissed.Count == 256 && options.Save(root) && PanelOptions.Load(root).Dismissed.Count == 256,
              "Dismissal storage stays bounded across restarts");
        Put(settings, new { Finished = false });
        var legacy = PanelOptions.Load(root);
        Check(!legacy.ShowRow(done) && legacy.ShowRow(request) && legacy.ShowRow(working),
              "The global finished-turn switch still hides only completed turns");
    }

    static void CheckViewSettings(string root) {
        var previous=new[]{"","#65AAFF","#A68AFF","#50C9A7","#E8B64B","#F47FA0"};
        for(int i=1;i<previous.Length;i++){
            var dir=Path.Combine(root,"Old presets");
            Put(Path.Combine(dir,"panel-settings.json"),new {AccentColor=previous[i],Details=false});
            var optionsForColor=PanelOptions.Load(dir);
            Check(optionsForColor.AccentColor==PanelOptions.AccentValues[i] && !optionsForColor.Details,
                  "The previous preset follows its deeper replacement without changing preferences");
            optionsForColor.CustomAccent=true;
            optionsForColor.AccentColor=previous[i];
            Check(optionsForColor.Save(dir) && PanelOptions.Load(dir).AccentColor==previous[i],
                  "Custom colors can still use the previous shade");
        }
        foreach(string value in new[]{"#818af4","#000000","#FFFFFF","bad color","#12345678","",null}){
            var colorRoot=Path.Combine(root,"Accent");
            Put(Path.Combine(colorRoot,"panel-settings.json"),new{AccentColor=value, Width=2,Details=false});
            var prefs=PanelOptions.Load(colorRoot);
            string expected=value!=null && value.Length==7 ? value.ToUpperInvariant() : "";
            Check(prefs.AccentColor==expected && prefs.Width==2 && !prefs.Details,
                  "Accent settings normalize valid colors and safely handle invalid data");
        }
        var order = new[] { 1, 0, 3, 6 };
        Put(Path.Combine(root, "panel-settings.json"), new {
            Simple = true, Agent = 2, Theme = 1, Width = 2, Style = 2, Finished = false, Preview = true,
            Order = order, AutoCollapse = new[] { 0, 1 }, Folded = new[] { 3 }
        });
        Func<PanelOptions, bool> preserved = options => options.Agent == 2 && options.Theme == 1 && options.Width == 2
            && options.Style == 2 && !options.Finished && options.Preview && options.Order.SequenceEqual(order)
            && options.AutoCollapse.SequenceEqual(new[] { 0, 1 }) && options.Folded.SequenceEqual(new[] { 3 });
        var legacy = PanelOptions.Load(root);
        Check(preserved(legacy), "A legacy Simple profile keeps its agent, appearance, widget order and folds");
        Check(legacy.Save(root) && preserved(PanelOptions.Load(root)),
              "Migrated preferences survive saving and reopening");
        Check(!legacy.HideWidgetTitles,"Existing profiles keep widget headings");
        Check(!legacy.ShowActivityAge && !new PanelOptions().ShowActivityAge,
            "New and existing profiles hide session timers by default");
        legacy.ShowActivityAge=true;
        Check(legacy.Save(root) && PanelOptions.Load(root).ShowActivityAge && preserved(PanelOptions.Load(root)),
            "Showing time since activity survives restart without changing other settings");
        legacy.ShowActivityAge=false;
        Check(legacy.Save(root) && !PanelOptions.Load(root).ShowActivityAge,
            "Hiding session timers survives restart");
        legacy.HideWidgetTitles=true;
        Check(legacy.Save(root) && PanelOptions.Load(root).HideWidgetTitles && preserved(PanelOptions.Load(root)),
              "Widget titles can be hidden independently of session titles and saved folds");
        var folds=new WidgetFolds();
        var empty=new SessionLists(legacy,Array.Empty<Row>());
        Check(folds.View(0,legacy,empty)==WidgetView.Hidden && folds.View(1,legacy,empty)==WidgetView.Hidden,
              "Empty automatic widgets leave no heading or divider when titles are hidden");
        var active=new SessionLists(legacy,new[]{new Row{state="question"},new Row{state="working"}});
        Check(Enumerable.Range(0,7).All(n=>folds.View(n,legacy,active)==WidgetView.ContentOnly),
              "All seven widget bodies including new requests remain accessible without headings");
        legacy.HideWidgetTitles=false;
        Check(folds.View(3,legacy,active)==WidgetView.Collapsed && folds.View(1,legacy,active)==WidgetView.Expanded,
              "Restoring titles brings back saved folds and leaves a new question open");
    }

    static void CheckWidgetOrder(string root) {
        var options = new PanelOptions { Order = new[] { 0, 3, 1, 6 }.ToList() };
        options.Folded.Add(3);
        Check(options.MoveWidget(6, 0) && options.Order.SequenceEqual(new[] { 6, 0, 3, 1 }),
              "Moving Recent activity to the first position keeps the other widgets in order");
        var expected = new[] { 6, 0, 1, 3 };
        Check(options.MoveWidget(3, 3) && options.Order.SequenceEqual(expected),
              "Moving Usage limits by ID to the final index works after a previous move");
        Check(!options.MoveWidget(1, 2) && options.Order.SequenceEqual(expected),
              "Dropping a widget on its current position changes nothing");
        Check(!options.MoveWidget(2, 0) && !options.MoveWidget(-1, 0)
              && !options.MoveWidget(6, -1) && !options.MoveWidget(6, expected.Length)
              && options.Order.SequenceEqual(expected), "Missing widgets and invalid destinations leave the order intact");
        var urgent = new SessionLists(options, new[] { new Row { state = "approval" } });
        Check(urgent.DisplayOrder(options).SequenceEqual(new[] { 1, 6, 0, 3 }) && options.Order.SequenceEqual(expected),
              "A pending request temporarily brings Waiting forward without overwriting the chosen order");
        Check(options.Save(root), "The reordered widgets save successfully");
        var restored = PanelOptions.Load(root);
        Check(restored.Order.SequenceEqual(expected) && restored.Folded.SequenceEqual(new[] { 3 })
              && restored.AutoCollapse.SequenceEqual(new[] { 1 }),
              "Reopening restores the chosen order and keeps fold preferences with each widget");
    }

    static void CheckRequestRouting(string home) {
        string local = Path.Combine(home,"local");
        var monitor = new MonitorData(home,local,true);
        foreach(var status in new[]{"question","waiting_for_approval","plan_review","needs_user_input","error"}) {
            Put(Path.Combine(home,".claude","sessions","42.json"),new {
                sessionId=ThreadId, entrypoint="claude-desktop", kind="interactive", status=status, statusUpdatedAt=Epoch*1000
            });
            Put(Path.Combine(local,"AgentMonitor","sessions","codex-test.json"),new {
                agent="codex", sessionId=ThreadId, state=status, updated=Epoch
            });
            var rows=monitor.Fetch(2).rows;
            var opts=new PanelOptions{HideEmptyWaiting=true};
            opts.Order.Add(1);
            var lists=new SessionLists(opts,rows);
            Check(rows.Count==2 && lists.Waiting.Count==2 && lists.Sessions.Count==0,
                "Both agents route "+status+" exclusively to Waiting");
        }
        var options=new PanelOptions{HideEmptyWaiting=true};
        options.Order.Add(1);
        options.AutoCollapse.Clear();
        options.Folded.Add(1);
        Check(options.Save(local) && PanelOptions.Load(local).HideEmptyWaiting, "Hide empty Waiting persists");
        var folds=new WidgetFolds();
        var sessionLists=new SessionLists(options,new[]{new Row{state="question"}});
        Check(!folds.IsFolded(1,options,sessionLists), "Hiding empty Waiting opens pending questions even with a prior manual fold");
        options.HideEmptyWaiting=false;
        Check(!folds.IsFolded(1,options,sessionLists),"A saved fold cannot hide an incoming request");
        folds.Toggle(1,options,false);
        Check(folds.IsFolded(1,options,sessionLists),"A user can still fold the current request");
        sessionLists.Waiting.Add(new Row{state="approval",id="next"});
        Check(!folds.IsFolded(1,options,sessionLists),"A different request reopens a manually folded section");
        Check(folds.IsFolded(1,options,new SessionLists(options,Array.Empty<Row>())),"Clearing requests restores the saved fold");
        var metersOnly=new PanelOptions{Order=new[]{3}.ToList()};
        Check(sessionLists.DisplayOrder(metersOnly).SequenceEqual(new[]{1,3}) && !metersOnly.Has(1),
            "Requests temporarily appear even on a usage-only panel");
    }

    static void CheckWaitingFolds(string root) {
        var options = new PanelOptions();
        Check(options.AutoCollapse.SequenceEqual(new[] { 1 }), "Only Waiting auto-collapses by default");
        Put(Path.Combine(root, "panel-settings.json"), new { Order = new[] { 0, 1, 6 }, Width = 2 });
        options = PanelOptions.Load(root);
        Check(options.Width == 2 && options.AutoCollapse.SequenceEqual(new[] { 1 }),
              "Older settings gain the Waiting default without losing the existing layout");

        var board = new Board();
        var folds = new WidgetFolds();
        Func<int, bool> folded = n => folds.IsFolded(n, options, new SessionLists(options, board.rows));
        board.rows.Add(new Row { state = "yourTurn" });
        Check(folded(1) && !folded(6), "Finished work leaves Waiting collapsed and manual widgets open");
        folds.Toggle(1, options, folded(1));
        Check(!folded(1), "An empty Waiting widget can be opened manually");
        board.rows.Add(new Row { state = "working" });
        Check(!folded(1), "An unrelated status refresh leaves the empty Waiting widget manually open");
        board.rows.Add(new Row { state = "approval" });
        Check(!folded(1), "An approval opens Waiting");
        board.rows.Clear();
        Check(folded(1), "Waiting resumes automatic collapse after the request clears");
        board.rows.Add(new Row { state = "question" });
        Check(!folded(1), "A new question reopens Waiting");
        folds.Toggle(1, options, folded(1));
        Check(folded(1) && !options.Folded.Contains(1), "Temporarily hiding a request does not save a manual fold");
        board.rows.Clear();
        Check(folded(1), "Waiting stays closed after a hidden request clears");
        board.rows.Add(new Row { state = "plan" });
        Check(!folded(1), "The next request opens Waiting even after a manual collapse");
        folds.Toggle(1, options, folded(1));
        board.rows.Add(new Row { id = "other", state = "approval", at = Epoch });
        Check(!folded(1), "A second request reopens Waiting even while the first request is unresolved");
        folds.Toggle(1, options, folded(1));
        board.rows.RemoveAt(0);
        Check(folded(1), "Resolving one of several requests does not undo a manual collapse");
        board.rows[0].at = Epoch + 1;
        Check(!folded(1), "A fresh request in the same session reopens Waiting");
        folds.Toggle(1, options, folded(1));
        folds.Reset();
        Check(!folded(1), "Changing preferences clears the temporary override");

        options.AutoCollapse.Add(0);
        folds.Toggle(6, options, folded(6));
        Check(folded(6) && options.Folded.Contains(6) && options.Save(root), "Manual folds save alongside auto-collapse choices");
        options = PanelOptions.Load(root);
        folds = new WidgetFolds();
        Check(options.AutoCollapse.OrderBy(n => n).SequenceEqual(new[] { 0, 1 })
              && folded(0) && !folded(1) && folded(6), "Reopening restores independent per-widget preferences");
        folds.Toggle(6, options, folded(6));
        options.AutoCollapse.Clear();
        Check(!folded(0) && !folded(6) && options.Save(root), "Manual expansion and opting out can be saved");
        options = PanelOptions.Load(root);
        Check(options.AutoCollapse.Count == 0 && options.Folded.Count == 0,
              "An explicit opt-out survives reload without restoring the Waiting default");
    }

    static void CheckWidgetContent(string root) {
        var all = Enumerable.Range(0, PanelOptions.Names.Length).ToArray();
        Put(Path.Combine(root, "panel-settings.json"), new {
            Order = all, AutoCollapse = new[] { 0, 1, 2, 3, 4, 6 }, Folded = new[] { 3, 5 }
        });
        var options = PanelOptions.Load(root);
        Check(options.AutoCollapse.SequenceEqual(new[] { 0, 1 }) && options.Folded.SequenceEqual(new[] { 5 }),
              "Migration removes obsolete auto-collapse settings and retains independent manual folds");
        var folds = new WidgetFolds();
        var board = new Board();
        Func<int, bool> folded = n => folds.IsFolded(n, options, new SessionLists(options, board.rows));
        Check(folded(0) && folded(1) && !folded(2) && !folded(3) && !folded(4) && folded(5) && !folded(6),
              "Empty non-session widgets respect only their manual fold settings");
        foreach (int n in all.Skip(2)) folds.Toggle(n, options, folded(n));
        Check(options.Save(root), "Updated manual folds save after migration");
        options = PanelOptions.Load(root);
        Check(options.AutoCollapse.SequenceEqual(new[] { 0, 1 }) && options.Folded.SequenceEqual(new[] { 2, 3, 4, 6 }),
              "All five manual widgets can be toggled and restored independently");

        var row = new Row { state = "idle" };
        board.rows.Add(row);
        Check(!folded(0), "Idle sessions open Sessions");
        row.state = "yourTurn";
        options.Finished = false;
        Check(folded(0), "Sessions uses filtered rows when finished turns are hidden");
        options.Finished = true;
        Check(!folded(0), "Showing finished sessions reopens Sessions");
        row.state = "working";
        Check(!folded(0) && folded(1), "Working opens Sessions while Waiting remains closed");
        row.state = "input";
        Check(folded(0) && !folded(1) && folded(2), "A request opens Waiting and leaves the manual Status counts fold intact");
        options.Order.Remove(1);
        options.AutoCollapse.Remove(1);
        Check(folded(0) && !folded(1), "Requests remain visible even when Waiting is absent from the saved order");
    }

    // Exercise the parsers directly. No desktop window or accessibility tree is needed.
    static void CheckDesktopUsage() {
        var gate=new DesktopUsage.RefreshGate();
        Check(!gate.Due(1,false,true,100) && !gate.Due(1,false,true,110),
            "Claude usage refresh leaves visible windows alone");
        Check(!gate.Due(1,true,true,113) && gate.Due(1,true,true,116),
            "Claude can refresh a missing meter after settling in the background");
        Check(!gate.Due(1,true,true,119) && !gate.Due(1,true,true,175) && gate.Due(1,true,true,176),
            "Minimized Claude usage requests are limited to once per minute");
        Check(!gate.Due(1,true,false,270) && !gate.Due(1,true,true,305),
            "Two exposed meters suppress unnecessary menu requests");
        Check(!gate.Due(1,false,true,360) && !gate.Due(1,true,true,363) && !gate.Due(2,true,true,366)
              && gate.Due(2,true,true,369),"Restoring or restarting Claude resets the minimized window checks");
        var retry = new DesktopUsage.RefreshGate();
        Check(!retry.Due(1,true,true,0,false) && !retry.Due(1,true,true,3,false) &&
              retry.Due(1,true,true,6,true) && !retry.Due(1,true,true,9,true),
              "An unavailable usage button does not consume the background refresh");
        var now = new DateTime(2026, 1, 7, 23, 30, 0, DateTimeKind.Local); // Wednesday
        var thursday = new DateTime(2026, 1, 8, 2, 10, 0, DateTimeKind.Local);
        var saturday = new DateTime(2026, 1, 10, 7, 0, 0, DateTimeKind.Local);
        var epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        const string session = "5-hour limit";
        const string week = "Weekly \u00b7 all models";
        const string sessionReset = "Resets Thu 2:10 AM";
        const string weekReset = "Resets Sat 7:00 AM";

        var five = DesktopUsage.ParseButton("Usage: " + session + ": 12%, " + sessionReset, now);
        Check(five != null && five.percent == 12 && five.minutes == 300
              && five.reset == (thursday.ToUniversalTime() - epoch).TotalSeconds,
              "A five-hour reset after midnight uses the next local day");
        var weekly = DesktopUsage.ParseButton("Usage: " + week + ": 67%, " + weekReset, now);
        Check(weekly != null && weekly.percent == 67 && weekly.minutes == 7 * 24 * 60
              && weekly.reset == (saturday.ToUniversalTime() - epoch).TotalSeconds,
              "The all-model weekly button reports a seven-day window and local reset");

        var empty = DesktopUsage.ParseMeter(session, 0, sessionReset, now);
        var full = DesktopUsage.ParseMeter(week, 100, weekReset, now);
        Check(empty != null && empty.percent == 0 && empty.minutes == 300 && empty.reset == five.reset
              && full != null && full.percent == 100 && full.minutes == 10080 && full.reset == weekly.reset,
              "Separate meter values preserve both percentage boundaries and match the buttons");
        Check(DesktopUsage.ParseButton("Usage: 5-hour limit: 101%, Resets Thu 2:10 AM", now) == null
              && DesktopUsage.ParseMeter(session, -1, sessionReset, now) == null
              && DesktopUsage.ParseMeter(week, 101, weekReset, now) == null
              && DesktopUsage.ParseMeter(week, double.NaN, weekReset, now) == null,
              "Invalid percentages cannot become usage readings");
        Check(DesktopUsage.ParseButton("Usage: Storage: 12%, Resets Thu 2:10 AM", now) == null
              && DesktopUsage.ParseMeter("Context window", 12, sessionReset, now) == null,
              "Unrelated labels are ignored even with valid percentages and reset times");
        const string modelWeek = "Weekly \u00b7 Sonnet only";
        Check(DesktopUsage.ParseButton("Usage: " + modelWeek + ": 67%, " + weekReset, now) == null
              && DesktopUsage.ParseMeter(modelWeek, 67, weekReset, now) == null,
              "Model-specific weekly usage cannot stand in for all models");
        Check(DesktopUsage.ParseButton("Usage: 5-hour limit: 12%, Resets Thu 2:67 AM", now) == null
              && DesktopUsage.ParseMeter(week, 67, "Resets Sat 26:00 PM", now) == null,
              "Invalid reset times are rejected");
        Check(DesktopUsage.ParseMeter(session, 12, sessionReset, thursday.AddMinutes(1)) == null,
              "An expired five-hour reset cannot roll forward to next week");
        Check(DesktopUsage.IsUsageButton("Usage: 5-hour limit: 99%, Resets Thu 2:10 AM") &&
              DesktopUsage.IsUsageButton("Usage: Weekly · all models: 73%, Resets Sat 7:00 AM") &&
              !DesktopUsage.IsUsageButton("Usage: Storage: 55%, Resets Thu 2:10 AM"),
              "Only recognized Claude controls can refresh even when the old timestamp expires");
        var after = thursday.AddMinutes(2);
        var zero = DesktopUsage.ParseMeter(session,0,"Resets at 7:10 AM",after);
        Check(zero!=null && zero.percent==0 && zero.minutes==300 &&
              zero.reset==(thursday.AddHours(5).ToUniversalTime()-epoch).TotalSeconds,
              "A confirmed zero percent starts a new Claude five-hour window");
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

    static void CheckConcurrentPrompts(string home){
        string local=Path.Combine(home,"local");
        string log=Claude(Path.Combine(home,".claude"),"Inbox");
        void Entry(int t,string type,object message,string promptSource=""){
            Append(log,new{sessionId=ThreadId,type,timestamp=Start.AddSeconds(t).ToString("o"),message,promptSource});
        }
        void Final(int t,string text){
            Entry(t,"assistant",new{role="assistant",stop_reason="end_turn",content=new[]{new{type="text",text}}});
        }
        void Tool(int t,string name,string id){
            Entry(t,"assistant",new{stop_reason="tool_use",content=new[]{new{type="tool_use",name,id,
                input=new{questions=new[]{new{question="Which tests should run?"}}}}}});
        }
        void Result(int t,string id){
            Entry(t,"user",new{content=new[]{new{type="tool_result",tool_use_id=id,content="Should I continue?"}}});
        }
        var reader=new MonitorData(home,local,true);
        Row Get()=>reader.Fetch(0).rows.Single();
        Append(log,new{sessionId=ThreadId,type="user",timestamp=Start.AddSeconds(1).ToString("o"),
            toolUseResult=new{backgroundTaskId="job_1"}});
        const string question="Should I carry on with the remaining checks?";
        Final(2,"The first test passed.\n\n"+question);
        Hook(local,"working",3);
        Append(log,new{sessionId=ThreadId,timestamp=Start.AddSeconds(3).AddMilliseconds(30).ToString("o"),
            type="system",subtype="stop_hook_summary",preventedContinuation=false});
        var first=Get();
        Check(first.state=="question" && first.preview==question && first.blocked,
            "A direct final question beats the Claude stop summary, busy hook and concurrent command");
        Entry(4,"user",new{content="<task-notification>Update</task-notification>"},"system");
        Append(log,new{sessionId=ThreadId,type="user",timestamp=Start.AddSeconds(5).ToString("o"),
            message=new{content="Context"},isMeta=true});
        Tool(6,"Read","unrelated");
        Result(7,"unrelated");
        Final(8,"More checks passed.");
        Hook(local,"yourTurn",9);
        Check(Get().state=="question" && Get().at==first.at,"Unrelated background progress keeps the original question and time");
        reader=new MonitorData(home,local,true);
        Check(Get().preview==question,"Reopening recovers the unanswered question");
        Entry(10,"user",new{content="Continue"},"human");
        Check(Get().state=="working","Answering a final question restores any background work");
        Tool(11,"AskUserQuestion","ask_1");
        Tool(12,"Bash","test");
        Result(13,"test");
        CompleteJob(log,"job_1",14);
        Check(Get().state=="question" && Get().preview=="Which tests should run?",
            "Only the matching Claude result resolves a structured prompt");
        Result(15,"ask_1");
        Check(Get().state=="working","A matching Claude answer clears Waiting");
        Tool(16,"ExitPlanMode","review");
        Final(17,"A different check is complete.");
        Check(Get().state=="plan","Plan review survives unrelated completion");
        Result(18,"review");
        Final(19,"What happened?\nThe issue is fixed.");
        Check(Get().state=="yourTurn","An answered question heading stays Done");
        Final(20,"> Should I retry?");
        Check(Get().state=="yourTurn","Quoted questions do not request input");
        Final(21,"Finished. **Would you like me to run it?**");
        Check(Get().state=="question","Formatted requests at the end of a reply are detected");
        Entry(22,"user",new{content="[Request interrupted by user]"});
        Check(Get().state=="interrupted","An explicit interruption clears a pending question");
        Append(log,new{sessionId=ThreadId,type="user",timestamp=Start.AddSeconds(23).ToString("o"),
            toolUseResult=new{backgroundTaskId="watcher"}});
        var options=new PanelOptions{Agent=2,CollapseBetweenUpdates=true,HideEmptyWaiting=true,HideWidgetTitles=true};
        var fold=new PanelFold();
        var other=new Row{agent="codex",id="second",state="working"};
        Check(fold.ShouldCollapse(options,new[]{Get(),other},0),"Two busy sessions can stay collapsed");
        const string review="Do the new icons look good to you, so I can include them in the next build?";
        Final(24,"The preview is ready.\n\n"+review);
        Hook(local,"working",25);
        Append(log,new{sessionId=ThreadId,timestamp=Start.AddSeconds(25).AddMilliseconds(30).ToString("o"),
            type="system",subtype="stop_hook_summary",preventedContinuation=false});
        var ask=Get();
        var rows=new[]{ask,other};
        var lists=new SessionLists(options,rows);
        Check(ask.state=="question" && ask.preview==review && lists.Waiting.Single()==ask && lists.Sessions.Single()==other,
            "A Claude review question takes priority over its own watcher and appears only in Waiting");
        Check(!fold.ShouldCollapse(options,rows,100) && fold.NeedsAttention &&
              !fold.ShouldCollapse(options,rows,100+PanelFold.ShowMilliseconds),
            "A review question opens the miniature panel and holds it open alongside another busy agent");
        Entry(26,"user",new{content="<task-notification>Progress</task-notification>"},"system");
        Result(26,"");
        Entry(26,"user",new{content="A background task finished."},"system");
        Final(27,"The other checks passed.");
        Check(Get().preview==review,"Background updates leave the review question visible");
        const string followup="Do the new icons look right to you, so I can publish the build with the updated documentation and release notes?";
        Final(28,"All checks passed.\n\n"+followup);
        reader=new MonitorData(home,local,true);
        var reopened=Get();
        Check(reopened.state=="question" && reopened.at>ask.at && reopened.preview.StartsWith("Do the new icons look right") &&
              reopened.preview.Length<=90,"A longer follow-up replaces the review question and survives restart");
        Entry(29,"user",new{content="Please change the color"},"human");
        Check(Get().state=="working" && !Get().blocked,"An actual reply clears the request while the watcher keeps running");
        CompleteJob(log,"watcher",30);
        Final(31,"Diagnostic output: Do the tests pass?");
        Check(Get().state=="yourTurn","A labeled diagnostic question stays out of Waiting");
        Final(32,"> Do the new icons look good to you?");
        Check(Get().state=="yourTurn","A quoted request for review stays out of Waiting");
        Final(33,"Does the layout look right?\nI checked it and fixed the spacing.");
        Check(Get().state=="yourTurn","A review question answered in the same reply stays out of Waiting");
        Final(34,"Which tests should run?");
        Tool(35,"AskUserQuestion","ask_2");
        Entry(36,"user",new{content="Also check the docs"},"human");
        Check(Get().state=="question","An unrelated message cannot answer a specific Claude tool request");
        Result(37,"ask_2");
        Final(38,"Finished.");
        Check(Get().state=="yourTurn","Matching Claude answer clears an echoed prose question too");
        var prefs=new PanelOptions();
        Check(!prefs.FrostedGlass && !prefs.SquareCorners && !prefs.HideWindowBorders,"New profiles start with outlined, rounded solid panels");
        prefs.SquareCorners=true;
        prefs.HideWindowBorders=true;
        prefs.FrostedGlass=true;
        Check(prefs.Save(local) && PanelOptions.Load(local).FrostedGlass,"Glass is remembered on restart");
        Check(PanelOptions.Load(local).SquareCorners,"Square corners survive restart independently of the theme");
        Check(PanelOptions.Load(local).HideWindowBorders,"The border preference survives restart");
        prefs.FrostedGlass=false;
        Check(prefs.Save(local) && PanelOptions.Load(local).SquareCorners,"Disabling glass keeps the corner preference");
    }

    static void CheckFinalRequests(string home){
        string local=Path.Combine(home,"local");
        string claude=Claude(Path.Combine(home,".claude"),"Draft");
        string codex=Codex(Path.Combine(home,".codex"),"Preview");
        var reader=new MonitorData(home,local,true);
        int time=0;
        foreach(var (label,text,expected) in new[]{
            ("noun subject","Do both options look right to you?","question"),
            ("short choice","Blue or green?","question"),
            ("unfamiliar wording","Ship version 2.1 today?","question"),
            ("formatted question","Ready. **Any objections before we publish?**","question"),
            ("numbered options","Which version do you prefer?\n\n1. Small\n2. Large","question"),
            ("bulleted options","Please choose one:\n- Small\n- Large","input"),
            ("full-width punctuation","この内容でよろしいですか？","question"),
            ("Arabic punctuation","هل نتابع؟","question"),
            ("Spanish question","¿Publicamos el cambio?","question"),
            ("confirmation","Build complete. Please confirm before I continue.","input"),
            ("explicit blocker","I need your approval before I publish.","input"),
            ("waiting","I'm waiting for your decision.","input"),
            ("no decision needed","No further action is required.","yourTurn"),
            ("optional help","Let me know if you need anything else.","yourTurn"),
            ("settings directions","Select Settings to get started.","yourTurn"),
            ("quoted example","Example: Should I deploy?","yourTurn"),
            ("Markdown quote","> Please approve the draft.","yourTurn"),
            ("fenced code","~~~text\nShould I proceed?","yourTurn"),
            ("answered heading","What changed?\n- New icons\n- Better colors","yourTurn"),
            ("question followed by answer","Can we run the tests? Yes, they passed.","yourTurn"),
            ("question in a link","https://example.org/query?","yourTurn"),
            ("no content","???","yourTurn")
        }){
            var at=Start.AddSeconds(++time).ToString("o");
            Append(claude,new{sessionId=ThreadId,timestamp=at,type="assistant",
                message=new{stop_reason="end_turn",content=new[]{new{type="text",text}}}});
            Append(codex,new{timestamp=at,type="event_msg",payload=new{type="task_complete",last_agent_message=text}});
            var rows=reader.Fetch(2).rows;
            Check(rows.Count==2 && rows.All(r=>r.state==expected),"Both readers handle "+label+" as "+expected);
            at=Start.AddSeconds(++time).ToString("o");
            Append(claude,new{sessionId=ThreadId,timestamp=at,type="user",promptSource="human",message=new{content="Continue"}});
            Append(codex,new{timestamp=at,type="event_msg",payload=new{type="user_message",message="Continue"}});
            Check(reader.Fetch(2).rows.All(r=>r.state=="working"),"Both readers resume after "+label);
        }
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

    static void CheckManualStop(string home) {
        string local = Path.Combine(home, "local");
        string root = Path.Combine(home, ".claude");
        string log = Claude(root, "Desktop monitor");
        var reader = new MonitorData(home, local, true);
        Row Get() => reader.Fetch(0).rows.Single();
        string At(int t) => Start.AddSeconds(t).ToString("o");
        void LaunchMonitor(string taskId, int t) {
            Append(log, new {
                sessionId = ThreadId, timestamp = At(t), type = "user",
                toolUseResult = new { taskId, timeoutMs = 1800000, persistent = false }
            });
        }
        void Finish(int t, string text = "The report is ready.") {
            Append(log, new {
                sessionId = ThreadId, timestamp = At(t), type = "assistant",
                message = new { role = "assistant", stop_reason = "end_turn", content = new[] { new { type = "text", text } } }
            });
            Hook(local, "working", t + 1);
            Append(log, new {
                sessionId = ThreadId, timestamp = Start.AddSeconds(t + 1).AddMilliseconds(22).ToString("o"),
                type = "system", subtype = "stop_hook_summary", preventedContinuation = false
            });
            Put(Path.Combine(root, "sessions", "42.json"), new {
                sessionId = ThreadId, entrypoint = "claude-desktop", kind = "interactive",
                status = "idle", statusUpdatedAt = (Epoch + t + 2) * 1000
            });
        }
        void Stop(string job, int t) {
            Append(log, new {
                sessionId = ThreadId, timestamp = At(t), type = "queue-operation", operation = "enqueue",
                stoppedTaskId = job,
                content = $"<task-notification>\n<task-id>{job}</task-id>\n<status>killed</status>\n</task-notification>"
            });
        }
        void Resume(int t) {
            Append(log, new {
                sessionId = ThreadId, timestamp = At(t), type = "user", promptSource = "human",
                message = new { content = "Continue" }
            });
        }

        // A long session can leave the launch outside the transcript window.
        Finish(1);
        Check(Get().state == "working", "An idle desktop alone cannot dismiss the working hook");
        Stop("job_1", 4);
        var row = Get();
        Check(row.state == "yourTurn" && row.detail == "", "A manual stop after the answer finishes even without launch history");
        reader = new MonitorData(home, local, true);
        Check(Get().state == "yourTurn", "Reopening the panel keeps the manually stopped session done");
        Resume(5);
        Check(Get().state == "working", "A new user prompt resumes work after a manual stop");

        LaunchMonitor("watch_a", 6);
        LaunchMonitor("watch_b", 7);
        Finish(8);
        row = Get();
        Check(row.state == "working" && row.detail.Contains("2 background"), "Both Monitor launches count as background work");
        Stop("watch_a", 11);
        row = Get();
        Check(row.state == "working" && row.detail.Contains("1 background"), "Stopping one monitor keeps the other running");
        Stop("watch_b", 12);
        Check(Get().state == "yourTurn", "Stopping the last monitor restores the completed answer");

        LaunchMonitor("expires", 13);
        Finish(14);
        Append(log, new {
            sessionId = ThreadId, timestamp = At(17), type = "queue-operation", operation = "enqueue",
            content = "<task-notification>\n<task-id>expires</task-id>\n<summary>Monitor</summary>\n" +
                      "<event>[Monitor expired after 30m with no events ...]</event>\n</task-notification>"
        });
        row = Get();
        Check(row.state == "working" && row.detail == "", "Ordinary expiry removes the monitor while Claude prepares a reply");
        EndTurn(log, 18);
        Check(Get().state == "yourTurn", "A reply after expiry completes the session");

        LaunchMonitor("question", 19);
        Finish(20, "Should I send the report?");
        Stop("question", 23);
        Check(Get().state == "question", "Stopping a monitor leaves a pending question visible");
        Resume(24);
        LaunchMonitor("approval", 25);
        Finish(26);
        Hook(local, "approval", 29);
        Stop("approval", 30);
        Check(Get().state == "approval", "Stopping a monitor preserves an unanswered approval");

        LaunchMonitor("old", 31);
        Finish(32);
        Resume(35);
        Stop("old", 36);
        Check(Get().state == "working", "A delayed manual stop cannot end a newer foreground turn");

        LaunchMonitor("watch", 37);
        Finish(38);
        Append(log, new {
            sessionId = ThreadId, timestamp = At(41), type = "queue-operation", operation = "enqueue",
            content = "<task-notification><task-id>watch</task-id><event>File changed</event></task-notification>"
        });
        Check(Get().detail.Contains("1 background"), "An ordinary event leaves the monitor active");
        Hook(local, "working", 40);
        Stop("watch", 42);
        Check(Get().state == "working", "A newer working hook is not a stale Stop hook");

        Append(log, new {
            sessionId = ThreadId, timestamp = At(43), type = "user", toolUseResult = new { backgroundTaskId = "shell" }
        });
        LaunchMonitor("second", 44);
        Finish(45);
        Stop("second", 48);
        Check(Get().detail.Contains("1 background"), "Stopping a monitor cannot end a separate shell command");
        Stop("shell", 49);
        Check(Get().state == "yourTurn", "Manually stopping the last shell command also restores Done");
    }

    static void CheckTaskStopResults(string home) {
        string local = Path.Combine(home, "local");
        string root = Path.Combine(home, ".claude");
        string log = Claude(root, "Shell tasks");
        var reader = new MonitorData(home, local, true);
        Row Get() => reader.Fetch(0).rows.Single();
        void Result(int t, object toolUseResult, bool failed = false) {
            Append(log, new {
                sessionId = ThreadId, timestamp = Start.AddSeconds(t).ToString("o"), type = "user", toolUseResult,
                message = new { role = "user", content = new[] { new { type = "tool_result", tool_use_id = "tool_" + t, is_error = failed } } }
            });
        }
        void Stop(int t, string task_id, string message, bool failed = false) =>
            Result(t, new { task_id, task_type = "local_bash", message, command = "example" }, failed);

        // TaskStop can report success directly without a queued completion notice.
        Result(1, new { backgroundTaskId = "job_a" });
        Result(2, new { backgroundTaskId = "job_b" });
        Check(Get().detail.Contains("2 background"), "Both shell tasks are running before TaskStop");
        Stop(3, "job_a", "Failed to stop task: job_a", true);
        Stop(4, "job_b", "Task job_b is still running");
        Check(Get().detail.Contains("2 background"), "Failed stops and ordinary task references leave jobs running");
        Stop(4, "job_b", "Successfully stopped task: job_b (example)", true);
        Stop(4, "job_a", "Successfully stopped task: job_a2 (example)");
        Stop(1, "job_b", "Successfully stopped task: job_b (example)");
        Check(Get().detail.Contains("2 background"), "Error flags, mismatched IDs and stale results cannot retire a worker");
        Stop(5, "job_a", "Successfully stopped task: job_a (example)");
        Check(Get().detail.Contains("1 background"), "A successful TaskStop retires only its own job");
        EndTurn(log, 6);
        Check(Get().state == "working", "Finishing a reply with one remaining worker keeps the session working");
        Stop(7, "job_b", "Successfully stopped task: job_b (example)");
        var row = Get();
        Check(row.state == "working" && row.detail == "", "The last TaskStop leaves the foreground turn working");
        EndTurn(log, 8);
        Hook(local, "yourTurn", 9);
        Put(Path.Combine(root, "sessions", "42.json"), new {
            sessionId = ThreadId, entrypoint = "claude-desktop", kind = "interactive",
            status = "idle", statusUpdatedAt = (Epoch + 10) * 1000
        });
        Check(Get().state == "yourTurn", "An answer after both TaskStop results shows Done");
        reader = new MonitorData(home, local, true);
        Check(Get().state == "yourTurn", "Restarting the panel does not revive stopped shell tasks");
    }

    static void CheckClaudeIdle(string home) {
        string local = Path.Combine(home, "local"), root = Path.Combine(home, ".claude");
        string log = Claude(root, "Idle check");
        var reader = new MonitorData(home, local, true);
        Row At(int t) => reader.Poll(Epoch + t).Single();
        void Report(string status, int t, int prompt = 1) {
            Put(Path.Combine(root, "sessions", "42.json"), new {
                sessionId = ThreadId, entrypoint = "claude-desktop", kind = "interactive",
                status, statusUpdatedAt = t == 0 ? 0 : (Epoch + t) * 1000, promptedAt = (Epoch + prompt) * 1000
            });
        }
        void Summary(int t) {
            Hook(local, "working", t);
            Append(log, new {
                sessionId = ThreadId, type = "system", subtype = "stop_hook_summary",
                timestamp = Start.AddSeconds(t).AddMilliseconds(25).ToString("o")
            });
        }

        Summary(10);
        Report("idle", 11);
        Check(At(310).state == "working", "A stale Stop hook gets five quiet minutes from the latest status");
        var done = At(312);
        Check(done.state == "yourTurn" && At(600).at == done.at,
              "An idle completed turn recovers from a stale hook with a stable completion time");
        reader = new MonitorData(home, local, true);
        Check(At(601).state == "yourTurn", "An idle completed turn survives a restart");
        Report("idle", 602, 602);
        Check(At(950).state != "yourTurn", "An old final answer cannot complete a new prompt");
        Report("busy", 9);
        Check(At(950).state == "working", "A busy desktop never qualifies for idle recovery");
        Report("unknown", 12);
        Check(At(950).state == "working", "An unrecognized status is not an idle report");
        Report("idle", 0);
        Check(At(950).state == "working", "An undated idle status cannot resolve a stale hook");
        Hook(local, "working", 13);
        Report("idle", 14);
        Check(At(950).state == "working", "A later working hook is evidence of new activity");
        Hook(local, "approval", 15);
        Check(At(950).state == "approval", "Quiet time cannot dismiss an approval");
        Hook(local, "question", 16);
        Check(At(950).state == "question", "Quiet time cannot dismiss an unanswered question");

        Append(log, new { sessionId = ThreadId, type = "user", timestamp = Start.AddSeconds(20).ToString("o"),
            toolUseResult = new { backgroundTaskId = "quiet_job" } });
        Summary(21);
        Report("idle", 22);
        Check(At(1000).detail.Contains("1 background"), "A quiet worker can run for longer than the idle grace period");
        CompleteJob(log, "quiet_job", 1001);
        Check(At(1300).state == "working" && At(1302).state == "yourTurn",
              "The last worker completion restarts the five-minute wait for a follow-up");
        Append(log, new { sessionId = ThreadId, type = "call-started", timestamp = Start.AddSeconds(1303).ToString("o") });
        Check(At(1304).state == "working" && At(1800).state == "working",
              "A new foreground tool wakes the session and can run silently");
        Summary(1801);
        Report("idle", 1802);
        Check(At(1803).state == "working", "A subsequent stop starts a new grace period");
        Append(log, new { sessionId = ThreadId, type = "attachment", data = new string('a', 800 * 1024) });
        Check(At(2200).state == "working", "A cached reply outside the latest transcript window cannot prove inactivity");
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
        Check(restored.Width == 1 && restored.Pixels == 326 && new PanelOptions().Pixels == 326,
              "Legacy Narrow and new profiles use Regular width");
        Check(PanelOptions.Load(prefsOne).Pixels == 420, "Saved Wide width is preserved");
        var sizeRoot=Path.Combine(prefsTwo,"custom-size");
        Directory.CreateDirectory(sizeRoot);
        foreach(int mode in new[]{0,1,2}){
            Put(Path.Combine(sizeRoot,"panel-settings.json"),new {Limits=mode});
            Check(PanelOptions.Load(sizeRoot).Limits==(mode==2?2:1),
                "Saved gauge mode "+mode+" maps to Detailed or Rings");
        }
        var sizeOptions=new PanelOptions{CustomWidth=389,CustomHeight=218};
        Check(sizeOptions.Save(sizeRoot) && PanelOptions.Load(sizeRoot).Pixels==389 &&
              PanelOptions.Load(sizeRoot).CustomHeight==218, "Custom dimensions survive a restart");
        sizeOptions.HideWidgetTitles=true;
        Check(sizeOptions.PreferredHeight==0 && sizeOptions.Pixels==389,
            "Hidden titles use automatic height without changing a custom width");
        sizeOptions.RememberHeight(171);
        Check(sizeOptions.Save(sizeRoot) && PanelOptions.Load(sizeRoot).PreferredHeight==171,
            "Resizing the view without titles saves an independent height");
        sizeOptions.HideWidgetTitles=false;
        Check(sizeOptions.PreferredHeight==218,"Revealing headings restores the original preferred height");
        sizeOptions.CustomWidth=0;sizeOptions.CustomHeight=0;
        Check(sizeOptions.Save(sizeRoot) && PanelOptions.Load(sizeRoot).Pixels==326 &&
              PanelOptions.Load(sizeRoot).CustomHeight==0,"Reset restores regular width and automatic height");
        Check(restored.Agent == 1 && restored.Theme == 1 && !restored.Has(5)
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

        CheckJson(Path.Combine(root, "JSON compatibility"));
        CheckLists();
        CheckPanelFold(Path.Combine(root,"Collapse between updates"));
        CheckTabStatus();
        CheckFinishedTurns(Path.Combine(root, "Finished turns"));
        foreach(int percent in new[]{0,49,50,89,90,100}){
            var gauge=new Meter{percent=percent};
            Check(gauge.Color(false)==(percent<50?"#59AAFF":percent<90?"#FBD052":"#FF6F77") &&
                  gauge.Color(true)==(percent<50?"#1867CD":percent<90?"#C18B00":"#C42A3F"),
                  "Usage gauge color in dark and light mode at "+percent+"%");
        }
        PlacementSmoke.Check();
        InstallSmoke.Check(Path.Combine(root, "Setup \u03a9"));
        CheckViewSettings(Path.Combine(root, "View preferences"));
        CheckWidgetOrder(Path.Combine(root, "Widget order"));
        CheckRequestRouting(Path.Combine(root,"Input routing"));
        CheckConcurrentPrompts(Path.Combine(root,"Concurrent prompts"));
        CheckFinalRequests(Path.Combine(root,"Final requests"));
        DesktopApprovalsSmoke.Check(Path.Combine(root,"Desktop approvals"));
        CodexPromptsSmoke.Check(Path.Combine(root,"Codex prompts"));
        CodexUsageSmoke.Check(Path.Combine(root,"Codex usage"));
        CheckWaitingFolds(Path.Combine(root, "Widget preferences"));
        CheckWidgetContent(Path.Combine(root, "Legacy widget folds"));
        CheckDesktopUsage();
        foreach(bool light in new[]{false,true}){
            Func<double,string> color=pct=>new Meter{percent=pct}.Color(light);
            Check(color(0)==color(49) && color(50)==color(89) && color(90)==color(100)
                  && new[]{color(49),color(50),color(90)}.Distinct().Count()==3,
                  (light?"Light":"Dark")+" gauges change color at 50% and 90%");
        }
        var readings=new System.Collections.Generic.List<Meter>{
            new Meter{percent=21,minutes=300,at=Epoch,reset=Epoch+8000},
            new Meter{percent=56,minutes=10080,at=Epoch,reset=Epoch+180000}
        };
        DesktopUsage.Save(prefsOne,123456,readings);
        var restoredUsage=DesktopUsage.Load(prefsOne,123456,Epoch+60);
        Check(restoredUsage.Count==2 && restoredUsage.First().percent==21 && restoredUsage.Last().percent==56,
              "Saved percentages round-trip with both reset times");
        Check(DesktopUsage.Load(prefsOne,123456,Epoch+8100).Single().minutes==10080,
              "Expired five-hour readings disappear independently");
        var weeklyOnly=DesktopUsage.Load(prefsOne,123456,Epoch+8100,out double seen);
        var rolling=new Account{name="Claude",limits=weeklyOnly,fiveHourSeen=seen>0};
        var waiting=rolling.VisibleLimits(Epoch+8100);
        Check(waiting.Count==2 && waiting[0].label=="5h" && waiting[0].reading==null &&
              waiting[1].reading.percent==56 && rolling.limits.Count==1,
              "Reset keeps the Claude row without displaying an expired or invented value");
        DesktopUsage.Save(prefsOne,123456,weeklyOnly,seen);
        DesktopUsage.Load(prefsOne,123456,Epoch+8200,out double seenAgain);
        DesktopUsage.Load(prefsOne,888,Epoch+8200,out double different);
        Check(seenAgain==seen && seen>0 && different==0,
              "Weekly-only saves preserve five-hour availability just for this instance");
        Check(new Account{name="Codex",limits=weeklyOnly}.VisibleLimits(Epoch+8200).Count==1 &&
              new Account{name="Claude",limits=weeklyOnly}.VisibleLimits(Epoch+8200).Count==1,
              "No extra gauges for plans with only a weekly reading");
        rolling.limits.Add(new Meter{minutes=300,percent=0,at=Epoch+8200,reset=Epoch+26000});
        var resumed=rolling.VisibleLimits(Epoch+8300);
        Check(resumed.Count==2 && resumed[0].reading.percent==0 && resumed[1].reading.percent==56,
              "A fresh five-hour reading replaces the waiting state and keeps the week");
        Check(!DesktopUsage.Load(prefsTwo,123456,Epoch+60).Any() && !DesktopUsage.Load(prefsOne,654321,Epoch+60).Any(),
              "Other profiles and new app instances do not inherit saved usage");
        CheckBackground(Path.Combine(root, "Two jobs"), 2);
        CheckBackground(Path.Combine(root, "Missing job history"), 0);
        CheckBackground(Path.Combine(root, "Approval during job"), 1);
        CheckManualStop(Path.Combine(root, "Manual monitor stops"));
        CheckTaskStopResults(Path.Combine(root, "TaskStop results"));
        CheckClaudeIdle(Path.Combine(root, "Claude inactivity"));
    }

    [STAThread]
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
