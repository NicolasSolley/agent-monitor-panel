<p align="center">
  <img src="docs/demo.gif" width="960" alt="Agent Monitor Panel on Windows. Claude asks a question while Codex keeps testing. When Codex finishes, dismissing the Done card leaves Claude in view.">
</p>

<h1 align="center"><img src="docs/icon.png" width="36" height="36" align="absmiddle" alt=""> Agent Monitor Panel</h1>

<p align="center">
  Pin Claude Code and Codex activity above your other windows. See what’s running, catch a question or approval, and jump back to the right app while you work.
</p>

<p align="center">
  <a href="https://github.com/NicolasSolley/agent-monitor-panel/raw/refs/heads/main/docs/demo.mp4">Download the 12-second demo in 1080p</a> · <a href="#get-started">Get started</a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%282004%2B%29%20%7C%2011-1477CF" alt="Windows 10 (2004 or later) and Windows 11">
  <img src="https://img.shields.io/badge/Architecture-x64-475569" alt="x64">
  <img src="https://img.shields.io/badge/.NET-10%20%C2%B7%20WPF-634AC7" alt=".NET 10 and WPF">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-078073" alt="MIT license"></a>
</p>

<p align="center">
  <a href="#sessions-and-requests">Sessions</a> · <a href="#widgets">Widgets</a> · <a href="#usage-limits">Usage</a> · <a href="#customize-the-panel">Customize</a> · <a href="#build-and-test">Build</a>
</p>

<p align="center">
  <img src="docs/desktop.png" width="676" alt="List shows two running tasks. Compact shows a pending Codex approval, a working Claude session and a finished Codex task.">
</p>

In **List** (left), you can see what each agent is working on. **Compact** (right) shows a request, a running task and a finished task in the same space. When a question or approval appears under **Waiting on you**, click the row to switch back to the agent’s app.

<p align="center"><sub>The demo and screenshots use the Windows app with sample sessions and usage data.</sub></p>

## Get started

1. Install the [Windows x64 .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source. Clone the repository or choose **Code → Download ZIP** and extract it.
2. Run **Setup.cmd** from the project folder. The first build downloads Microsoft runtime packs, then installs the panel for your Windows account.
3. Press **Enter** at the optional connection prompts to use local session logs. Choose **Y** for additional events such as permission requests. See [Optional hooks](#optional-hooks) first.
4. Start a Code session in Claude Desktop or a local Codex task. The **Agent Monitor Panel** desktop shortcut reopens the panel.

If you already have a self-contained Windows build, extract the whole package and run **PanelSetup.exe**. The runtime is included. The ZIP in GitHub’s Code menu contains source files.

The panel detects local providers on first launch. Switch between **Claude Code**, **Codex** and **Both** in **Settings → Agents**. It follows local coding sessions on the current PC. Regular Claude and ChatGPT chats and remote-only sessions are outside its scope.

## Sessions and requests

**Waiting on you** opens at the top when an agent asks a question, needs approval, requests input, offers a plan for review or reports an error. A request can surface even on a limits-only panel. Each session appears once, with its status and provider together. Answer in the original app to return the session to its current status.

A background job can keep running while you decide. The panel tracks outstanding questions separately, so a command finishing won’t dismiss one. When you enable **Question and reply previews**, a short excerpt appears below the session title when available.

| List | Compact |
| :---: | :---: |
| <img src="docs/sessions.png" width="326" alt="List with an approval, a plan review, a question and two sessions"> | <img src="docs/compact.png" width="326" alt="Compact rows for input, approval, questions, plan review, an error, working, done and paused"> |

Session rows keep their order as replies arrive. **Working** shows a rotating blue arc while a task runs, including known background jobs. The arc stays still if Windows animations are off.

**Done** means the latest turn finished with no known background tasks. These rows move to the bottom. Click **×** to clear a finished turn without closing the conversation. When work resumes, the row returns to its usual position.

## Widgets

| Cards, requests, counts and limits | Usage history, tokens and activity |
| :---: | :---: |
| <img src="docs/tracking.png" width="326" alt="Cards layout with a question, an approval, working and finished sessions, status counts and usage limits"> | <img src="docs/activity.png" width="326" alt="The panel showing Claude output tokens, Codex usage history, token counts and recent activity"> |

| Widget | What you can see |
| --- | --- |
| Sessions | Each session’s status, provider and optional time since the last event. |
| Waiting on you | Requests you can open in the originating app. |
| Status counts | How many sessions are working, need you or have finished a turn. Multiple background commands in one session count once. |
| Usage limits | Reported plan percentages and time until each reset. |
| Usage history | A 24-hour usage chart when readings are available, or recent Claude output token samples. |
| Token usage | Input including cached tokens and output for the latest reported sample. |
| Recent activity | The last five status changes since launch. The same session can appear more than once. Pending requests stay in Waiting. |

<details>
<summary>How fresh is the status?</summary>

The panel checks local data about once a second. New logs can take several seconds to appear. On restart, the panel looks back up to 16 MiB per active Claude transcript and 2 MiB per recent Codex session. It can miss older requests, interrupted writes and prompts that only appear in the app.

Both readers use structured request events when available. They also recognize common direct questions in English at the end of a final reply. This text check can miss unusual phrasing or flag an optional follow-up. An ordinary reply can clear an inferred question. A structured response with a matching request ID clears that specific request.

A Done card has no extra dismissal timer. It remains while its session is available to the panel. Finished Codex and hook-only records age out after six hours. A live Claude Desktop session can remain visible longer.

</details>

## Usage limits

**Detailed** gives a single limit the full width, shows two limits for one agent side by side, and switches to one column per agent when you track both. **Rings** offers a circular view. Blue means less than 50% used, yellow means 50–89%, and red means 90% or more.

| Two limits | One limit |
| :---: | :---: |
| <img src="docs/limits.png" width="326" alt="Claude five-hour and weekly limits side by side"> | <img src="docs/weekly.png" width="326" alt="A single full-width weekly Codex limit"> |
| **Two providers** | **Rings** |
| <img src="docs/columns.png" width="326" alt="Claude and Codex in separate columns"> | <img src="docs/rings.png" width="326" alt="Claude rings with reset times"> |

- **Claude Code** — The panel checks for five-hour and weekly limits in Claude Desktop about every three seconds. If the sidebar shows a single limit, minimize Claude and leave it running. The panel can briefly expand the usage menu in the minimized window to read both meters. It attempts this at most once a minute. While Claude is visible, the panel reads only what Claude exposes. Opening the usage circle can refresh a missing number.
- **Codex** — Each gauge uses the latest valid reading for that window from local chats and their background workers. Workers share the plan and do not add session cards. If Codex reports only a weekly limit, you see one gauge. The percentage can lag the account page until Codex writes another usage event.
- **Token counts** — These are separate from plan limits. The panel never estimates a plan percentage from token totals.

Claude Desktop readings depend on English accessibility labels and a compatible usage menu. The panel can show the last reading until Claude exposes a new one. In **Settings → Widgets**, click **Options ↓** and turn off **Read Claude Desktop usage** under **Usage** to disable them. This switch appears when you follow Claude using its default configuration folder. Cached readings are scoped to the current Claude Desktop process. The panel can also read a local Agent Monitor snapshot. Expired limits disappear.

## Customize the panel

Click the gear to open Settings beside the panel. In **Widgets**, click **Options ↓** to jump to the controls for headings, empty sections, sessions and usage. Rest the pointer directly on a setting or widget name for just under a second to see its description. On the pinned panel, a hand cursor shows what you can click.

<p align="center"><img src="docs/hidden-titles.png" width="326" alt="Two working sessions and detailed plan limits separated by a line with widget headings turned off"></p>

**Widgets → Hide widget titles** removes the heading, count and fold arrow above each widget. Divider lines, agent labels and session names stay visible. The panel fits its contents automatically and remembers any height you choose for this view separately. Empty widgets set to collapse disappear until activity returns. Turn the switch off to restore your saved folds and height.

Drag the panel by its top bar. It stays inside the available work area and can sit flush against a corner. Move your pointer to another monitor to take the panel there. Click the pin to keep both windows on top and drag an edge or corner to resize. The panel grows vertically to fit new content and scrolls if it reaches the available screen height. Double-click an edge or corner to restore the starting size.

| Arrange widgets | Customize widgets |
| :---: | :---: |
| <img src="docs/preview.png" width="384" alt="Controls to add, remove and reorder widgets"> | <img src="docs/widget-options.png" width="384" alt="Widget headings, empty sections, session details and usage gauges"> |

**To match the opening screenshots**, select **Both** in Agents. In Widgets, arrange **Waiting on you**, **Sessions** and **Usage limits** in that order. Click **Options ↓**, set **Waiting on you** to **Hide** when empty, choose **List** or **Compact** and use **Detailed** gauges. In Display, choose **Dark** and **Rounded** with borders visible and glass off.

- **Widgets** — Add a widget below the active list, drag its entire row to reorder it, or click **×** to remove it. You can also focus a row and press Up or Down. Press Esc to cancel a drag.
- **When empty** — Choose Show or Collapse for Sessions and Waiting on you. Choose Hide to remove Waiting on you completely until a request arrives. Click any widget heading to fold it manually.
- **Sessions** — In Widgets, choose **List**, **Compact** or **Cards** and how many sessions to show. **Show time since activity** adds the age of the last event to Sessions and Waiting on you. It starts off. Recent activity keeps its timestamps. You can also control titles, current actions, finished turns and question and reply previews.
- **Usage** — In Widgets, choose **Detailed** or **Rings** for limit gauges and decide whether to read Claude Desktop usage.
- **Display** — Choose a light or dark theme, set the accent color and turn on **Sound when needed or done** for audible alerts.
- **Window edges** — Choose **Rounded** or **Square** in Display. **Hide window borders** removes the outside line on both windows. You can still resize the panel from any edge or corner.
- **Frosted glass** — Turn this on in Display for a blurred background on the panel and its settings. It starts off. Windows 11 with transparency effects enabled is required. The panel keeps a solid background in high contrast or when the effect is unavailable.
- **Agents** — Follow one provider or both. Changing the filter leaves any installed hooks connected.

<details>
<summary>See Display and Agents settings</summary>

| Display | Agents |
| :---: | :---: |
| <img src="docs/settings.png" width="384" alt="Display settings with the theme, corner shape, glass switch, accent palette and notification sound"> | <img src="docs/agents.png" width="384" alt="Agent selection, local session information and optional Codex alerts"> |

</details>

## Optional hooks

The panel can follow local sessions without hooks. For extra approval and turn events, you can opt into a third-party Windows hook handler during setup. If the handler is missing, setup shows its GitHub download URL before asking you to connect. The handler is unsigned. Setup checks the file against the SHA-256 digest in [the installer](setup/Install.cs) before running it and leaves any different installed version in place.

The handler registers events in `%USERPROFILE%\.claude\settings.json` or `%USERPROFILE%\.codex\hooks.json` and makes a backup of an existing configuration. Review new hooks in Codex settings before relying on them. Start a new session after connecting. If you skipped hooks, close the panel and rerun setup later. With the verified handler installed, **Agents** also offers a Codex connection button when needed.

## Privacy and storage

- The panel reads local Claude metadata and recent project events under `%USERPROFILE%\.claude`, plus local Codex session logs and the thread index under `%USERPROFILE%\.codex`. It does not send your activity to the repository owner.
- Local absolute paths set in `CLAUDE_CONFIG_DIR` or `CODEX_HOME` override the respective default. Restart the panel after changing them. Automatic hook setup and shared Agent Monitor data are skipped for a custom location.
- The panel and its preferences live in `%LOCALAPPDATA%\AgentMonitor`. Optional hook records can include session titles, paths and short message excerpts. People sharing a Windows login can see the same local activity. Before screen sharing, open **Widgets → Options ↓** and turn off **Show session titles** and **Question and reply previews**.
- The panel opens the app when you click a session. The original app handles your responses and approvals.

## Build and test

With the .NET 10 SDK installed, run these commands in PowerShell from the repository root. Neither command installs hooks or opens the panel.

```powershell
.\Setup.cmd --build-only
.\tests\Smoke.cmd
```

The tests use local sample profiles to check provider selection, background work, pending requests, dismissals, screen edges, display settings and usage data. The build produces self-contained Windows x64 executables in `build\`. Keep `PanelSetup.exe`, `ClaudePanel.exe` and `LICENSE` together. Rebuild with a patched .NET 10 SDK to update the bundled runtime.

## Update or remove

Close the panel and run **Setup.cmd** from a new copy to update. A changed executable is backed up, and the layout remains in place.

Closing the panel leaves optional hooks installed. Before disconnecting, copy any `.agentmonitor-backup` files you want to keep. The disconnect command replaces the backup. In PowerShell run only the line for each provider you connected.

```powershell
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','claude' -WindowStyle Hidden -Wait
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','codex' -WindowStyle Hidden -Wait
```

To remove just the panel, close it and remove the desktop shortcut and `ClaudePanel.exe` from `%LOCALAPPDATA%\AgentMonitor`. Its settings and cached readings are `panel-settings.json`, `panel-position.txt` and `panel-usage.json`. The folder may contain data used by other Agent Monitor installations.

## License

[MIT](LICENSE)
