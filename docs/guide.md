# Agent Monitor Panel for Windows

[Back to the overview](../README.md) · [Download for Windows](https://github.com/NicolasSolley/agent-monitor-panel/releases/latest/download/AgentMonitorSetup.exe)

Open **AgentMonitorSetup.exe** and choose **Install & open**. Setup adds a desktop shortcut for your Windows account. You can minimize Claude Desktop or Codex and leave the panel pinned.

Local monitoring uses your Windows profile without a separate login or API key. Start a Code session in Claude Desktop or a local Codex task. Regular Claude and ChatGPT chats and cloud-only tasks are outside the panel.

## Monitor Claude Code and OpenAI Codex

- **Track multiple sessions.** Choose **Settings → Agents → Both** to follow Claude Code and Codex in one always-on-top desktop widget. You can also select either agent on its own.
- **Hear when an agent needs you.** In **Settings → Display**, enable **Sound when needed or done**. Click a question or approval request to return to the original app.
- **Check rate limits.** Add **Usage limits** in **Settings → Widgets** for reported five-hour and weekly percentages and reset times. Add **Token usage** for input and output counts.
- **Clear a finished task.** Click **×** beside **Done**. The session returns when work resumes.

## Collapse between updates

For long builds or test runs, turn on **Settings → Display → Collapse between updates**. The panel shrinks to a draggable arrow while work continues. Turn the switch off to keep the full panel visible.

<p align="center">
  <img src="desktop-arrow.png" width="838" alt="The small blue Working arrow sits at the top right while you write. The inset enlarges it for clarity.">
</p>

New sessions and status changes open the panel for **10 seconds**. Routine progress and usage refreshes leave it collapsed. Questions, approvals and errors keep it open until you respond, the issue clears or you collapse it yourself.

<p align="center">
  <img src="arrow-states.gif" width="720" alt="The four arrow states are Working in blue, Needs you in pulsing yellow, Done in green and Idle in gray.">
</p>

The arrow summarizes all the sessions you follow.

- **Blue** means at least one session is working.
- **Yellow** takes priority when a session needs you, even if others are working. If you collapse a pending request, the arrow pulses until you reopen the panel or the request clears. It stays solid with Windows animations off or high contrast on.
- **Green** means every visible session is done.
- **Gray** means the panel is idle, paused or empty.

Click the arrow to keep the panel open. Click **the same spot** to tuck it away until the next update. You can also press Enter or Space when the arrow has focus. Drag the small arrow near the bottom of the screen to open the panel upward.

## Optional alerts

Expand **Optional alerts** in the installer and select the agents you want to connect. Both boxes start unchecked. Setup offers alerts for detected agents using their default folders. Enabling alerts can download an unsigned third-party helper. Without hooks, the panel can miss prompts that only appear in the app.

If you connect Codex, review the new hooks in **Settings → Hooks** in Codex. Start a new session for each agent you connected. To add alerts later, close the panel and rerun setup.

<details>
<summary>What changes when I connect an agent?</summary>

Setup shows the download URL before asking. It checks the helper against the SHA-256 digest in [the installer](../setup/Install.cs) before running it and leaves other installed versions in place.

The helper backs up the existing configuration before adding hooks to `%USERPROFILE%\.claude\settings.json` or `%USERPROFILE%\.codex\hooks.json`. Hook records can include session titles, paths and message excerpts. With the verified helper installed, **Settings → Agents** also offers a Codex connection button when needed. Changing the agent filter leaves installed hooks in place.

</details>

## Explore the panel

<details>
<summary>Sessions, requests and status updates</summary>

<p align="center">
  <img src="sessions.png" width="47%" align="middle" alt="List with an approval, a plan review, a question and two sessions">
  <img src="compact.png" width="47%" align="middle" alt="Compact rows for input, approval, questions, plan review, an error, working, done and paused">
</p>

Each session appears once. Requests surface even if you only added usage widgets. Active rows keep their order as replies arrive. A blue arc rotates while the agent works, unless Windows animations are off. A question stays visible even if a background command finishes. Turn on **Question and reply previews** for a short excerpt when available.

The panel checks local data about once a second. New logs can take several seconds to appear. On restart, it reads up to 16 MiB of each active Claude transcript and 2 MiB of each recent Codex session. For an unresolved Codex alert, it can look back up to 64 MiB further to check whether the turn ended.

For a default Codex profile, the panel checks local desktop logs for approvals, including Computer Use. A prompt stays in **Waiting on you** while other work continues. The panel matches replies by app instance, method and request ID. If a reply is missing, a matching Computer Use result or the end of that turn can clear the alert. Missing or incomplete logs can still cause delayed or missed alerts. Answer prompts in Codex.

Both readers prioritize explicit requests from the agent. They also check the end of a final reply for questions, short lists of choices and common English requests like “Please confirm.” An ordinary reply clears an inferred request. When a tool supplies a request ID, the panel uses it to match the response.

An optional question can trigger an alert. A prompt that appears only on screen can be missed if the app exposes no event or message. Always review and answer requests in the original app.

**Done** means the latest turn finished with no known background jobs. If an old signal still says **Working**, the panel checks again after five minutes without activity. It marks the turn done only when Claude Desktop reports idle, the reply is complete and no worker or request is pending.

Finished Codex and hook-only records age out after six hours. A live Claude Desktop session can remain visible longer.

</details>

<details>
<summary>Widgets, token usage and recent activity</summary>

<p align="center">
  <img src="tracking.png" width="47%" align="middle" alt="Cards layout with a question, an approval, working and finished sessions, status counts and usage limits">
  <img src="activity.png" width="47%" align="middle" alt="The panel showing Claude output tokens, Codex usage history, token counts and recent activity">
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
  <img src="limits.png" width="47%" align="middle" alt="Claude five-hour and weekly limits side by side">
  <img src="weekly.png" width="47%" align="middle" alt="A single full-width weekly Codex limit">
</p>
<p align="center">
  <img src="columns.png" width="47%" align="middle" alt="Claude and Codex in separate columns">
  <img src="rings.png" width="47%" align="middle" alt="Claude rings with reset times">
</p>

**Detailed** gives one limit the full width, places two side by side or shows a column for each agent. **Rings** shows the same readings as circles. Blue means less than 50% used, yellow means 50–89%, and red means 90% or more.

- For **Claude Code**, the panel checks Claude Desktop for five-hour and weekly limits about every three seconds when a usage widget is active. Leave Claude running. While minimized, its usage menu may briefly expand at most once a minute to read both meters. While Claude is visible, opening the usage circle can refresh a missing value.
- For **Codex**, the panel uses the latest valid reading for each limit from local sessions and background workers. If Codex reports only a weekly limit, you see one gauge. Values can lag the account page until Codex writes another event.
- **Token counts** show local activity. The panel never estimates a plan percentage from tokens.

Claude readings depend on English accessibility labels and a compatible usage menu. You can turn off **Read Claude Desktop usage** under **Settings → Widgets → Options ↓**. This switch appears when following Claude with its default configuration folder. Cached desktop readings belong to the current Claude process. The panel can also read a local Agent Monitor snapshot. After a five-hour reset, the panel keeps a previously detected Claude meter in place with a dash until the new value arrives. A confirmed 0% is shown as 0%.

</details>

<details>
<summary>Layouts, themes and window controls</summary>

<p align="center">
  <img src="desktop.png" width="676" alt="List shows two running tasks with their titles. Compact shows a pending Codex approval, a working Claude session and a finished Codex task.">
  <br><sub>List and Compact layouts with the same usage widgets</sub>
</p>

<p align="center">
  <img src="preview.png" width="47%" align="middle" alt="Controls to add, remove and reorder widgets">
  <img src="widget-options.png" width="47%" align="middle" alt="Widget headings, empty sections, session details and usage gauges">
</p>

Open the gear beside the pin. Hover over a setting name for a short explanation.

- **Widgets** lets you add widgets, drag a row to move it or click **×** to remove it. You can also focus a row and press Up or Down. Press Esc to cancel a drag.
- **Options ↓** lets you collapse empty Sessions and Waiting on you sections, hide **Waiting on you** until needed and choose **List**, **Compact** or **Cards**. You can show session titles, current actions, time since activity, finished turns and previews.
- **Hide widget titles** keeps the dividers and removes the headings. Empty sections set to collapse disappear until activity returns. The panel remembers the height for this view separately.

<p align="center">
  <img src="hidden-titles.png" width="326" alt="Two working sessions and detailed plan limits separated by a line with widget headings turned off">
</p>

To recreate the examples, select **Both** in **Agents**. Arrange **Waiting on you**, **Sessions** and **Usage limits** in that order. Hide **Waiting on you** when empty and choose **Detailed** gauges.

<p align="center">
  <img src="settings.png" width="47%" align="middle" alt="Display settings with Collapse between updates turned on, plus theme, corners, glass, accent and sound controls">
  <img src="agents.png" width="47%" align="middle" alt="Agent selection, local session information and optional Codex alerts">
</p>

**Display** controls automatic collapse, theme, accent color, sounds, borders and corner shape. **Frosted glass** needs Windows 11 with transparency effects enabled. High contrast keeps the background solid.

Drag the title bar to move the panel. It stays within the work area until the pointer reaches another monitor. Drag an edge or corner to resize, or double-click one to restore the starting size. The panel grows to fit new content and scrolls when it runs out of room.

</details>

## Help

<details>
<summary>Why is a session missing?</summary>

**No active sessions** means the panel hasn’t found a session to show. If you’re new to both agents, install Claude Code or Codex separately. Selecting an agent in **Settings → Agents** only tells the panel which sessions to watch.

On first launch, the panel selects the one agent it detects in your Windows profile. If it finds both or neither, it watches for both. Your saved choice takes priority. If you add another agent later, select **Settings → Agents → Both**.

Open a live **Code** session in Claude Desktop or start a **local** Codex task. New Codex logs can take about eight seconds to appear. For standalone Claude Code terminal sessions, enable the optional hooks. Answer requests in the original app.

</details>

<details>
<summary>Privacy and local files</summary>

- The panel reads local Claude metadata and recent project events under `%USERPROFILE%\.claude`, plus local Codex session logs and the thread index under `%USERPROFILE%\.codex`. It also checks the local Codex desktop logs for approval events and keeps only the matching identifiers, timestamps and status in memory. It does not send your activity to the repository owner.
- Local absolute paths set in `CLAUDE_CONFIG_DIR` or `CODEX_HOME` override the respective default. Restart the panel after changing them. Automatic hook setup and shared Agent Monitor data are skipped for a custom location.
- The panel and its preferences live in `%LOCALAPPDATA%\AgentMonitor`. People sharing a Windows login can see the same local activity. Before screen sharing, open **Widgets → Options ↓** and turn off **Show session titles** and **Question and reply previews**.
- The panel opens the app when you click a session. The original app handles your responses and approvals.

</details>

<details>
<summary>Update, disconnect or uninstall</summary>

Close the panel, open the latest **AgentMonitorSetup.exe** and click **Update & open**. A changed executable is backed up, and the layout remains in place.

Closing the panel leaves optional hooks installed. Before disconnecting, copy any `.agentmonitor-backup` files you want to keep. The disconnect command replaces the backup. In PowerShell run only the line for each provider you connected.

```powershell
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','claude' -WindowStyle Hidden -Wait
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','codex' -WindowStyle Hidden -Wait
```

To remove the panel, close it, delete the desktop shortcut and remove `ClaudePanel.exe` and `AgentMonitor-Panel-LICENSE.txt` from `%LOCALAPPDATA%\AgentMonitor`. Its settings and cached readings are `panel-settings.json`, `panel-position.txt` and `panel-usage.json`. The folder may contain data used by other Agent Monitor installations.

</details>

## Build from source

Install the [Windows x64 .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands from the repository root in PowerShell.

```powershell
.\Setup.cmd --build-only
.\tests\Smoke.cmd
```

The first build downloads Microsoft runtime packs. The Windows x64 installer in `build\AgentMonitorSetup.exe` includes the runtime and license. To build and open the installer in one step, run `Setup.cmd` without arguments.

The tests use synthetic Windows profiles. They check installation, upgrades, provider selection, pending requests, background jobs, dismissals, window placement and usage resets without connecting to real accounts.
