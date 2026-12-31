<h1 align="center"><img src="docs/icon.png" width="36" height="36" align="absmiddle" alt=""> Agent Monitor Panel</h1>

<p align="center">See when Claude Code and Codex need you or finish a task, even while minimized.</p>

<p align="center">
  <img src="docs/demo.gif" width="838" alt="Agent Monitor Panel on Windows. Claude asks a question while Codex keeps testing. When Codex finishes, dismissing the Done card leaves Claude in view.">
</p>

<p align="center"><sub>Windows app with sample sessions · <a href="https://github.com/NicolasSolley/agent-monitor-panel/raw/refs/heads/main/docs/demo.mp4">Download the 12-second demo in 1080p</a></sub></p>

## Get started

**Windows 10 (version 2004 or later) or Windows 11 · x64**

1. Install the [Windows x64 .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). [Download the source ZIP](https://github.com/NicolasSolley/agent-monitor-panel/archive/refs/heads/main.zip) and extract it.
2. Double-click **Setup.cmd**. Press **Enter** for local monitoring or **Y** to add [optional alerts](#optional-alerts) for that agent.
3. Start a local task in **Claude Desktop → Code** or **Codex**. The panel detects it automatically. You can minimize the agent and keep working.

The panel finds local coding sessions under your Windows account without a separate login or API key. It skips regular Claude and ChatGPT chats and cloud-only tasks.

## On the panel

<p align="center">
  <img src="docs/desktop.png" width="676" alt="List shows two running tasks. Compact shows a pending Codex approval, a working Claude session and a finished Codex task.">
</p>

- **Working** means the agent is busy, including any background jobs the panel can see.
- **Waiting on you** brings questions, approvals, plan reviews and errors to the top, even when other work continues. Click the row to return to the app.
- **Done** appears at the bottom when a turn finishes. Click **×** to clear it. The session returns when work resumes.

To match the demo, add **Usage limits** in **Settings → Widgets**. Switch between **List** and **Compact** under **Options ↓**. The pin keeps the panel above your other windows.

## Optional alerts

Setup asks separately for each agent it detects in a default folder. Choose **Y** to add hooks for approvals and turn changes. This can download an unsigned third-party helper. Without hooks, the panel can miss prompts that only appear in the app.

If you connect Codex, review the new hooks in **Settings → Hooks** in Codex. Start a new session for each agent you connected. To add alerts later, close the panel and rerun setup.

<details>
<summary>What changes when I connect an agent?</summary>

Setup shows the download URL before asking. It checks the helper against the SHA-256 digest in [the installer](setup/Install.cs) before running it and leaves other installed versions in place.

The helper backs up the existing configuration before adding hooks to `%USERPROFILE%\.claude\settings.json` or `%USERPROFILE%\.codex\hooks.json`. Hook records can include session titles, paths and message excerpts. With the verified helper installed, **Settings → Agents** also offers a Codex connection button when needed. Changing the agent filter leaves installed hooks in place.

</details>

## Explore the panel

<details>
<summary>Sessions, requests and status updates</summary>

<p align="center">
  <img src="docs/sessions.png" width="326" alt="List with an approval, a plan review, a question and two sessions">
  <img src="docs/compact.png" width="326" alt="Compact rows for input, approval, questions, plan review, an error, working, done and paused">
</p>

Each session appears once. Requests surface even if you only added usage widgets. Active rows keep their order as replies arrive. A blue arc rotates while the agent works, unless Windows animations are off. A question stays visible even if a background command finishes. Turn on **Question and reply previews** for a short excerpt when available.

The panel checks local data about once a second. New logs can take several seconds to appear. On restart, it reads up to 16 MiB of each active Claude transcript and 2 MiB of each recent Codex session. It can miss older requests and interrupted writes.

Both readers use structured events when available. They also recognize common direct questions in English at the end of a final reply. Unusual wording can slip through, and an optional follow-up can look like a request. A reply clears an inferred question. A matching response clears a structured request.

**Done** means the latest turn finished with no known background jobs. Finished Codex and hook-only records age out after six hours. A live Claude Desktop session can remain visible longer.

</details>

<details>
<summary>Widgets, token usage and recent activity</summary>

<p align="center">
  <img src="docs/tracking.png" width="326" alt="Cards layout with a question, an approval, working and finished sessions, status counts and usage limits">
  <img src="docs/activity.png" width="326" alt="The panel showing Claude output tokens, Codex usage history, token counts and recent activity">
</p>

| Widget | What you can see |
| --- | --- |
| Sessions | Each session’s status, provider and optional time since the last event. |
| Waiting on you | Requests you can open in the originating app. |
| Status counts | How many sessions are working, need you or have finished a turn. Multiple background commands in one session count once. |
| Usage limits | Reported plan percentages and time until each reset. |
| Usage history | A 24-hour usage chart when readings are available, or recent Claude output token samples. |
| Token usage | Input including cached tokens and output for the latest reported sample. |
| Recent activity | The last five status changes since launch. The same session can appear more than once. Pending requests stay in Waiting on you. |

</details>

<details>
<summary>Usage limits, reset times and refresh rates</summary>

<p align="center">
  <img src="docs/limits.png" width="326" alt="Claude five-hour and weekly limits side by side">
  <img src="docs/weekly.png" width="326" alt="A single full-width weekly Codex limit">
</p>
<p align="center">
  <img src="docs/columns.png" width="326" alt="Claude and Codex in separate columns">
  <img src="docs/rings.png" width="326" alt="Claude rings with reset times">
</p>

**Detailed** gives one limit the full width, places two side by side or shows a column for each agent. **Rings** shows the same readings as circles. Blue means less than 50% used, yellow means 50–89%, and red means 90% or more.

- For **Claude Code**, the panel checks Claude Desktop for five-hour and weekly limits about every three seconds when a usage widget is active. Leave Claude running. While minimized, its usage menu may briefly expand at most once a minute to read both meters. While Claude is visible, opening the usage circle can refresh a missing value.
- For **Codex**, the panel uses the latest valid reading for each limit from local sessions and background workers. If Codex reports only a weekly limit, you see one gauge. Values can lag the account page until Codex writes another event.
- **Token counts** show local activity. The panel never estimates a plan percentage from tokens.

Claude readings depend on English accessibility labels and a compatible usage menu. You can turn off **Read Claude Desktop usage** under **Settings → Widgets → Options ↓**. This switch appears when following Claude with its default configuration folder. Cached desktop readings belong to the current Claude process. The panel can also read a local Agent Monitor snapshot. Expired limits disappear.

</details>

<details>
<summary>Layouts, themes and window controls</summary>

<p align="center">
  <img src="docs/preview.png" width="384" alt="Controls to add, remove and reorder widgets">
  <img src="docs/widget-options.png" width="384" alt="Widget headings, empty sections, session details and usage gauges">
</p>

Open the gear beside the pin. Hover over a setting name for a short explanation.

- **Widgets** lets you add widgets, drag a row to move it or click **×** to remove it. You can also focus a row and press Up or Down. Press Esc to cancel a drag.
- **Options ↓** lets you collapse empty Sessions and Waiting on you sections, hide **Waiting on you** until needed and choose **List**, **Compact** or **Cards**. You can show session titles, current actions, time since activity, finished turns and previews.
- **Hide widget titles** keeps the dividers and removes the headings. Empty sections set to collapse disappear until activity returns. The panel remembers the height for this view separately.

<p align="center">
  <img src="docs/hidden-titles.png" width="326" alt="Two working sessions and detailed plan limits separated by a line with widget headings turned off">
</p>

To recreate the examples, select **Both** in **Agents**. Arrange **Waiting on you**, **Sessions** and **Usage limits** in that order. Hide **Waiting on you** when empty and choose **Detailed** gauges.

<p align="center">
  <img src="docs/settings.png" width="384" alt="Display settings with the theme, corner shape, glass switch, accent palette and notification sound">
  <img src="docs/agents.png" width="384" alt="Agent selection, local session information and optional Codex alerts">
</p>

**Display** controls the theme, accent color, sounds, borders and corner shape. **Frosted glass** needs Windows 11 with transparency effects enabled. High contrast keeps the background solid.

Drag the top bar to move the panel. It stays within the work area until the pointer reaches another monitor. Drag an edge or corner to resize, or double-click one to restore the starting size. The panel grows to fit new content and scrolls when it reaches the screen height.

</details>

## Help

<details>
<summary>Why is a session missing?</summary>

On first launch the panel looks for Claude Code and Codex in your Windows profile. If it sees just one, it selects that agent. If it finds both or neither, it watches for both. Your saved choice takes priority. If you add another agent later, select **Settings → Agents → Both**.

Open a live **Code** session in Claude Desktop or start a **local** Codex task. New Codex logs can take about eight seconds to appear. For standalone Claude Code terminal sessions, enable the optional hooks. Answer requests in the original app.

</details>

<details>
<summary>Privacy and local files</summary>

- The panel reads local Claude metadata and recent project events under `%USERPROFILE%\.claude`, plus local Codex session logs and the thread index under `%USERPROFILE%\.codex`. It does not send your activity to the repository owner.
- Local absolute paths set in `CLAUDE_CONFIG_DIR` or `CODEX_HOME` override the respective default. Restart the panel after changing them. Automatic hook setup and shared Agent Monitor data are skipped for a custom location.
- The panel and its preferences live in `%LOCALAPPDATA%\AgentMonitor`. People sharing a Windows login can see the same local activity. Before screen sharing, open **Widgets → Options ↓** and turn off **Show session titles** and **Question and reply previews**.
- The panel opens the app when you click a session. The original app handles your responses and approvals.

</details>

<details>
<summary>Build from source and run the tests</summary>

The first build downloads Microsoft runtime packs. **Setup.cmd** installs the panel for your Windows account, starts it and creates a desktop shortcut. If you already have a self-contained Windows build, keep its files together and run **PanelSetup.exe**. The source ZIP requires the SDK.

With the .NET 10 SDK installed, run these commands in PowerShell from the repository root. Neither command installs hooks or opens the panel.

```powershell
.\Setup.cmd --build-only
.\tests\Smoke.cmd
```

The tests use local sample profiles to check provider selection, background work, pending requests, dismissals, screen edges, display settings and usage data. The build produces self-contained Windows x64 executables in `build\`. Keep `PanelSetup.exe`, `ClaudePanel.exe` and `LICENSE` together. Rebuild with a patched .NET 10 SDK to update the bundled runtime.

</details>

<details>
<summary>Update, disconnect or uninstall</summary>

Close the panel and run **Setup.cmd** from a new copy to update. A changed executable is backed up, and the layout remains in place.

Closing the panel leaves optional hooks installed. Before disconnecting, copy any `.agentmonitor-backup` files you want to keep. The disconnect command replaces the backup. In PowerShell run only the line for each provider you connected.

```powershell
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','claude' -WindowStyle Hidden -Wait
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','codex' -WindowStyle Hidden -Wait
```

To remove just the panel, close it and remove the desktop shortcut and `ClaudePanel.exe` from `%LOCALAPPDATA%\AgentMonitor`. Its settings and cached readings are `panel-settings.json`, `panel-position.txt` and `panel-usage.json`. The folder may contain data used by other Agent Monitor installations.

</details>

[MIT License](LICENSE)
