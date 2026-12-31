# Agent Monitor Panel

Keep Claude Code and Codex in view while their windows are minimized. Pin a small panel above your work, see which session needs you, and click its card to return to the right app.

**Windows 10 and 11 · x64 · .NET 10 · WPF · MIT**

[Get started](#get-started) · [Sessions](#sessions-and-requests) · [Usage](#usage-limits) · [Customize](#customize-the-panel) · [Build](#build-and-test)

![Two example layouts showing all seven widgets, from session status and requests to usage history, token counts and recent activity](docs/tracking.png)

*Two layouts of the same panel. All screenshots use sample data.*

## Get started

1. Install the [Windows x64 .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) to build from source. Clone the repository or choose **Code → Download ZIP** and extract it.
2. Run **Setup.cmd** from the project folder. The first build downloads Microsoft runtime packs, then installs the panel for your Windows account.
3. Press **Enter** at the optional connection prompts to use local session logs. Choose **Y** for additional events such as permission requests. See [Optional hooks](#optional-hooks) first.
4. Start a Code session in Claude Desktop or a local Codex task. The **Agent Monitor Panel** desktop shortcut reopens the panel.

If you already have a self-contained Windows build, extract the whole package and run **PanelSetup.exe**. The runtime is included. The ZIP in GitHub’s Code menu contains source files.

The panel detects local providers on first launch. Switch between **Claude Code**, **Codex** and **Both** in **Settings → Agents**. It follows local coding sessions on the current PC. Regular Claude and ChatGPT chats and remote-only sessions are outside its scope.

## Sessions and requests

**Waiting on you** moves to the top when an agent asks a question, needs approval, requests input, offers a plan for review or reports an error. Each request appears once and returns to Sessions when work resumes.

![Dark theme in List and Compact layouts with questions, approvals, plan reviews, input requests, errors, active work, completed turns and paused sessions](docs/sessions.png)

| Widget | What you can see |
| --- | --- |
| Sessions | The latest state of each session, its provider and the age of the last event. |
| Waiting on you | Requests you can open in the originating app. |
| Status counts | How many sessions are working, need you or have finished a turn. Multiple background commands in one session count once. |
| Usage limits | Reported plan percentages and time until each reset. |
| Usage history | A 24-hour usage chart when readings are available, or recent Claude output token samples. |
| Token usage | Input including cached tokens and output for the latest reported sample. |
| Recent activity | The last five status changes since launch. The same session can appear more than once. Requests stay in Waiting when a session widget is present. |

**Working** continues while known background tasks are running, even if an agent has already replied. **Done** means the latest turn finished with no known background tasks. Click **×** on a Done card to clear that turn without closing the conversation. New activity brings the session back automatically.

<details>
<summary>How fresh is the status?</summary>

The panel checks local data about once a second. New log files can take several seconds to appear. On restart, it looks back up to 16 MiB per active Claude transcript for background task events. Missing events, older launches, interrupted logs and scheduled work can leave the displayed status incomplete. Check the original app if a status looks surprising.

A Done card has no extra dismissal timer. It remains while its session is available to the panel. Finished Codex and hook-only records age out after six hours. A live Claude Desktop session can remain visible longer.

</details>

## Usage limits

**Detailed** gives a single limit the full width, shows two limits for one agent side by side, and switches to one column per agent when you track both. **Rings** offers a circular view. Blue means less than 50% used, yellow means 50–89%, and red means 90% or more.

![Four usage examples showing paired Claude bars, a single weekly Codex bar, separate columns for both agents, and rings with reset times](docs/limits.png)

- **Claude Code** — Open the usage circle in Claude Desktop’s sidebar for a few seconds. The panel reads the five-hour and all-models weekly meters through Windows accessibility when exposed. You can minimize Claude afterward. Reopen the circle to refresh both meters or after switching accounts.
- **Codex** — The panel reads reported rate-limit events from local sessions. A provider with only a weekly limit gets one gauge.
- **Token counts** — These are separate from plan limits. The panel never estimates a plan percentage from token totals.

Claude Desktop readings depend on English accessibility labels and can be disabled under **Settings → Agents**. Cached readings are scoped to the current Claude Desktop process. The panel can also read a local Agent Monitor snapshot. Expired limits disappear.

## Customize the panel

Click the gear to open Settings beside the panel. Drag the heading to move the panel, click the pin to keep both windows on top, and drag an edge or corner to resize. The panel grows vertically to fit new content and scrolls if it reaches the available screen height. Double-click an edge or corner to restore the starting size.

![The Widgets settings window beside a pinned panel showing a question, active and finished sessions, counts and plan limits](docs/preview.png)

- **Widgets** — Add a widget below the active list, drag its entire row to reorder it, or click **×** to remove it. You can also focus a row and press Up or Down. Press Esc to cancel a drag.
- **When empty** — Choose Show or Collapse for Sessions and Waiting on you. Choose Hide to remove Waiting on you completely until a request arrives. Click any widget heading to fold it manually.
- **Display** — Choose a light or dark theme, an accent color, List, Compact or Cards, a session count and a gauge style. Titles, current actions, finished turns, previews and sounds are optional.
- **Agents** — Follow one provider or both. Changing the filter leaves any installed hooks connected.

<details>
<summary>See all three settings tabs</summary>

![Widgets, Display and Agents tabs with reordering, empty-state controls, accent colors, session layouts, gauges and provider selection](docs/settings.png)

</details>

## Optional hooks

This is a custom WPF panel using the session model and optional Windows hook handler from [paveler/agent-monitor](https://github.com/paveler/agent-monitor). If you opt in and the handler is missing, setup downloads the unsigned [Windows 0.1.0 portable release](https://github.com/paveler/agent-monitor/releases/tag/win-v0.1.0) from GitHub. It verifies the SHA-256 digest in `setup/Install.cs` before running the connection command. It leaves a different installed version in place.

The handler registers events in `%USERPROFILE%\.claude\settings.json` or `%USERPROFILE%\.codex\hooks.json` and makes a backup of an existing configuration. Review new hooks in Codex settings before relying on them. Start a new session after connecting. If you skipped hooks, close the panel and rerun setup later. With the verified handler installed, **Agents** also offers a Codex connection button when needed.

## Privacy and storage

- The panel reads local Claude metadata and recent project events under `%USERPROFILE%\.claude`, plus local Codex session logs and the thread index under `%USERPROFILE%\.codex`. It does not send your activity to the repository owner.
- Local absolute paths set in `CLAUDE_CONFIG_DIR` or `CODEX_HOME` override the respective default. Restart the panel after changing them. Automatic hook setup and shared Agent Monitor data are skipped for a custom location.
- The panel and its preferences live in `%LOCALAPPDATA%\AgentMonitor`. Optional hook records can include session titles, paths and short message excerpts. People sharing a Windows login can see the same local activity. Hide titles and previews before screen sharing.
- The panel opens the app when you click a session. The original app handles your responses and approvals.

## Build and test

With the .NET 10 SDK installed, run these commands in PowerShell from the repository root. Neither command installs hooks or opens the panel.

```powershell
.\Setup.cmd --build-only
.\tests\Smoke.cmd
```

The tests create synthetic profiles and cover provider selection, background jobs, pending requests, clearing finished turns, saved layouts and usage data. The build produces self-contained Windows x64 executables in `build\`. Keep `PanelSetup.exe`, `ClaudePanel.exe` and `LICENSE` together. Rebuild with a patched .NET 10 SDK to update the bundled runtime.

## Update or remove

Close the panel and run **Setup.cmd** from a new copy to update. A changed executable is backed up, and the layout remains in place.

Closing the panel leaves optional hooks installed. To disconnect, copy any `.agentmonitor-backup` files you want to keep first. The upstream disconnect command refreshes its fixed backup. In PowerShell run only the line for each provider you connected.

```powershell
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','claude' -WindowStyle Hidden -Wait
Start-Process -FilePath "$env:LOCALAPPDATA\AgentMonitor\bin\agent-monitor.exe" -ArgumentList '--disconnect','codex' -WindowStyle Hidden -Wait
```

To remove just the panel, close it and remove the desktop shortcut and `ClaudePanel.exe` from `%LOCALAPPDATA%\AgentMonitor`. Its settings and cached readings are `panel-settings.json`, `panel-position.txt` and `panel-usage.json`. The folder may contain data used by other Agent Monitor installations.

## License

[MIT](LICENSE). Includes adaptations of the upstream Agent Monitor session handling and links.
