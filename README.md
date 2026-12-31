# Agent Monitor Panel

Keep a small Windows panel above your other apps while Claude Code or Codex works. See which sessions need your attention, click a row to return to the agent, and leave the main app minimized in between.

![Settings beside Agent Monitor with a pending question and two other sessions](docs/preview.png)

*Sample data. The gear opens settings for the panel.*

## Get started

1. On 64-bit Windows 10 or 11 with .NET Framework 4.8, clone the repository or choose **Code → Download ZIP** and extract it.
2. Run **Setup.cmd** in the extracted folder under your usual Windows account. Setup compiles the panel locally and installs it for the current user.
3. Press **Enter** at each optional connection prompt for read-only monitoring. Choose **Y** for a provider if you want additional live events such as permission requests. See [Optional hooks](#optional-hooks) before enabling them.
4. Start a Code session in Claude Desktop or a local Codex task. Look for **Working** in the panel. Use the **Agent Monitor Panel** desktop shortcut to reopen it.

On first launch the panel selects the provider it finds. If it finds both or neither, it watches both. Click **Settings → Agents** to choose **Claude Code**, **Codex**, or **Both**. That choice is saved. If you add a second provider later, check the selector.

The panel follows local coding sessions. Ordinary Claude and ChatGPT conversations and remote-only sessions are outside its scope. It needs no account login or API key. Each person runs setup once on their own PC.

## Reading the panel

| Widget | What it shows |
| --- | --- |
| Sessions | Current activity and optionally finished turns. A session awaiting input moves to Waiting on you until the request clears. |
| Waiting on you | Approvals, questions, plan reviews, requests for input and errors. Completed replies stay out of this list. |
| Status counts | Session counts for Working, Needs you and Done. A session running two background tasks counts as one working session. |
| Usage limits | One gauge per reported limit. Blue means below 50% used, yellow means 50% through 89%, and red means 90% or higher. Each gauge has a reset countdown underneath. |
| Usage history | Available local percentage history or recent Claude output token samples. |
| Token usage | The most recent reported input, including cache, and output counts. |
| Recent activity | Up to five recent status changes. Requests are omitted here when either session widget is present. |

**Working** can continue after Claude finishes a reply. The panel tracks background task IDs and completion notices separately. An unanswered request takes priority. **Done** means the latest turn finished with no known background tasks. The same conversation can continue, and the panel cannot verify that a whole project is complete.

The panel checks local data about once a second. New log files may take several seconds to appear. It reads a bounded part of recent logs and tracks new events while open. On restart, it looks back up to 16 MiB per active Claude transcript for background task events. Missing events, older launches, interrupted logs and scheduled tasks can leave the displayed state incomplete. Use the original app to confirm a surprising result.

## Plan limits

In Claude Desktop, open the usage circle in the sidebar for a few seconds. The panel reads the five-hour and all-models weekly meters through Windows accessibility when Claude exposes them. You can then minimize Claude. The sidebar may expose just one meter. Reopen the usage circle to refresh both. The reader recognizes English labels with weekday and time resets.

You can turn off **Read Claude Desktop usage** under **Settings → Agents**. The reader only observes the usage controls. It never clicks them, types, or signs in. Readings and reset times are cached in `panel-usage.json` under the current Windows user's AgentMonitor folder, scoped to the current Claude Desktop process. Reopen the usage circle after restarting Claude or switching accounts.

The panel can also use a local Agent Monitor snapshot or Codex rate-limit event. Only reported, unexpired windows appear. For example, an account with just a weekly limit gets one weekly gauge. Countdowns show when a limit resets. Token counts appear separately and never determine plan percentages.

## Customize

Drag the heading to move the panel. Click the pin to toggle always-on-top. Click a widget heading to fold or reopen it manually.

Drag any edge or corner to resize. The panel starts at regular width and grows vertically when new sessions or widgets appear. It remembers your preferred size and uses a scrollbar when the content exceeds the available screen height. Double-click an edge or corner to restore the starting size without changing your widgets.

Click the gear to open **Settings** beside the panel. It follows the panel and shares its pin. Changes apply immediately. Close Settings using the gear, **Done**, **×** or **Esc**. Hover over the panel title to see which agents are selected.

The Classic layout shows status first. While a request is pending, **Waiting on you** appears at the top. If your layout includes Sessions without a permanent Waiting widget, the request still gets its own temporary section. Once requests clear, your saved widget order returns.

- **Widgets → On your panel** lets you reorder sections. Drag anywhere on a row, or focus it and press Up or Down. The other rows move aside to show the new order. Press Esc to cancel a drag. Click **×** to remove a section and **+ Add** to bring it back.
- **Widgets → When empty** can automatically collapse **Sessions** and **Waiting on you**. Turn on **Hide Waiting on you when empty** to hide that entire section until a request arrives. Turn it off to restore its previous collapse preference. Reset layout keeps your agent selection.
- **Display** controls the theme, session style, row count, gauges, titles, current action, previews and sounds. Previews and sounds start off.
- **Display → Limit gauges** offers **Detailed** or **Rings**. Detailed gives a single limit the full width, places two limits for one agent side by side, and gives each agent a column when watching both.
- **Display → Accent color** starts with a neutral palette. Select a swatch or click the multicolor button to pick a custom color. The first swatch returns to neutral. Changes affect the controls and pin while preserving the provider, status and usage colors.
- **Agents** filters the display. Changing this filter leaves any installed hooks connected.

## Optional hooks

This is a custom WPF panel using the session model and optional Windows hook handler from [paveler/agent-monitor](https://github.com/paveler/agent-monitor). If you opt in and the handler is missing, setup downloads the unsigned [Windows 0.1.0 portable release](https://github.com/paveler/agent-monitor/releases/tag/win-v0.1.0) from GitHub. It verifies the SHA-256 digest in `setup/Install.cs` before running the connection command. It leaves a different installed version in place.

The handler registers events in `%USERPROFILE%\.claude\settings.json` or `%USERPROFILE%\.codex\hooks.json` and makes a backup of an existing configuration. Review new hooks in Codex settings before relying on them. Start a new session after connecting. If you skipped hooks, close the panel and rerun setup later. With the verified handler installed, **Agents** also offers a Codex connection button when needed.

## Privacy and storage

- The panel reads local Claude metadata and recent project events under `%USERPROFILE%\.claude`, plus local Codex session logs and the thread index under `%USERPROFILE%\.codex`. It does not send your activity to the repository owner.
- Local absolute paths set in `CLAUDE_CONFIG_DIR` or `CODEX_HOME` override the respective default. Restart the panel after changing them. Automatic hook setup and shared Agent Monitor data are skipped for a custom location.
- The panel and its preferences live in `%LOCALAPPDATA%\AgentMonitor`. Optional hook records can include session titles, paths and short message excerpts. People sharing a Windows login can see the same local activity. Hide titles and previews before screen sharing.
- The panel opens the app when you click a session. The original app handles your responses and approvals.

## Build and test

From PowerShell in this directory, run these commands for a local build and isolated checks. Neither command installs hooks or opens the panel.

```powershell
.\Setup.cmd --build-only
.\tests\Smoke.cmd
```

The tests create synthetic profiles and exercise provider selection, status changes, task tracking, pending requests and saved settings. Build output is under `build\`.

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
