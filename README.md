# Agent Monitor Panel

Keep Claude Code and Codex in view while their windows are minimized. Pin a small panel above your work, see which session needs you, and click its card to return to the right app.

**Windows 10 (2004 or later) and 11 · x64 · .NET 10 · WPF · MIT**

[Get started](#get-started) · [Sessions](#sessions-and-requests) · [Widgets](#widgets) · [Usage](#usage-limits) · [Customize](#customize-the-panel) · [Build](#build-and-test)

![Two dark glass panels on Windows. List shows active Codex and Claude tasks with titles. Compact shows the same tasks and a pending approval above both providers’ usage limits.](docs/desktop.png)

**List** (left) keeps task names visible. **Compact** (right) fits a pending approval and both working sessions into the same space. Switch layouts in **Settings → Display → Session layout**.

*Screenshots show the running Windows app with sample sessions and usage data.*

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
| ![List with an approval, a plan review, a question and two sessions](docs/sessions.png) | ![Compact rows for input, approval, questions, plan review, an error, working, done and paused](docs/compact.png) |

**Working** continues while known background tasks are running, even if an agent has already replied. **Done** means the latest turn finished with no known background tasks. Click **×** on a Done card to clear that turn without closing the conversation. New activity brings the session back automatically.

## Widgets

| Cards, requests, counts and limits | Usage history, tokens and activity |
| :---: | :---: |
| ![Cards layout with a question, an approval, working and finished sessions, status counts and usage limits](docs/tracking.png) | ![The panel showing Claude output tokens, Codex usage history, token counts and recent activity](docs/activity.png) |

| Widget | What you can see |
| --- | --- |
| Sessions | The latest state of each session, its provider and the age of the last event. |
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
| ![Claude five-hour and weekly limits side by side](docs/limits.png) | ![A single full-width weekly Codex limit](docs/weekly.png) |
| **Two providers** | **Rings** |
| ![Claude and Codex in separate columns](docs/columns.png) | ![Codex rings with reset times](docs/rings.png) |

- **Claude Code** — Open the usage circle in Claude Desktop’s sidebar for a few seconds. The panel reads the five-hour and all-models weekly meters through Windows accessibility when exposed. You can minimize Claude afterward. Reopen the circle to refresh both meters or after switching accounts.
- **Codex** — Each gauge uses the latest valid reading for that window from local chats and their background workers. Workers share the plan and do not add session cards. If Codex reports only a weekly limit, you see one gauge. The percentage can lag the account page until Codex writes another usage event.
- **Token counts** — These are separate from plan limits. The panel never estimates a plan percentage from token totals.

Claude Desktop readings depend on English accessibility labels and can be disabled under **Settings → Agents**. Cached readings are scoped to the current Claude Desktop process. The panel can also read a local Agent Monitor snapshot. Expired limits disappear.

## Customize the panel

Click the gear to open Settings beside the panel. Hover over a setting or widget name for a short explanation.

![Two working sessions and detailed plan limits separated by a line with widget headings turned off](docs/hidden-titles.png)

**Display → Hide widget titles** removes the heading, count and fold arrow above each widget. Divider lines, agent labels and session names stay visible. The panel fits its contents automatically and remembers any height you choose for this view separately. Empty widgets set to collapse disappear until activity returns. Turn the switch off to restore your saved folds and height.

Drag the panel by its top bar. It stays inside the available work area and can sit flush against a corner. Move your pointer to another monitor to take the panel there. Click the pin to keep both windows on top and drag an edge or corner to resize. The panel grows vertically to fit new content and scrolls if it reaches the available screen height. Double-click an edge or corner to restore the starting size.

![Widgets settings beside a borderless glass panel with a question, an approval, active and finished sessions and plan limits](docs/preview.png)

**To match the opening screenshot**, select **Both** in Agents. In Widgets, arrange **Waiting on you**, **Sessions** and **Usage limits** in that order. Set **Waiting on you** to **Hide** when empty. In Display, choose **Dark**, **Square** and **Detailed** gauges. Turn on **Hide window borders** and **Frosted glass**.

- **Widgets** — Add a widget below the active list, drag its entire row to reorder it, or click **×** to remove it. You can also focus a row and press Up or Down. Press Esc to cancel a drag.
- **When empty** — Choose Show or Collapse for Sessions and Waiting on you. Choose Hide to remove Waiting on you completely until a request arrives. Click any widget heading to fold it manually.
- **Display** — Choose a light or dark theme, an accent color, rounded or square corners, and a session layout. You can also set a session count, change the gauges and turn on previews or sounds.
- **Window edges** — Choose **Rounded** or **Square** in Display. **Hide window borders** removes the outside line on both windows. You can still resize the panel from any edge or corner.
- **Frosted glass** — Turn this on in Display for a blurred background on the panel and its settings. It starts off. Windows 11 with transparency effects enabled is required. The panel keeps a solid background in high contrast or when the effect is unavailable.
- **Agents** — Follow one provider or both. Changing the filter leaves any installed hooks connected.

<details>
<summary>See Display and Agents settings</summary>

| Display | Agents |
| :---: | :---: |
| ![Display settings with the theme, corner shape, glass switch, accent palette, layouts and gauges](docs/settings.png) | ![Agent selection, local session information, optional hooks and usage data](docs/agents.png) |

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

The tests use local sample profiles to check provider selection, background work, pending requests, dismissals, screen edges, display settings and usage data. The build produces self-contained Windows x64 executables in `build\`. Keep `PanelSetup.exe`, `ClaudePanel.exe` and `LICENSE` together. Rebuild with a patched .NET 10 SDK to update the bundled runtime.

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
