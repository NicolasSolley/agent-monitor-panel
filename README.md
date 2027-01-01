<h1 align="center"><img src="docs/icon.png" width="48" height="48" alt=""><br>Agent Monitor Panel</h1>

<p align="center">Monitor Claude Code and OpenAI Codex<br>in an always-on-top Windows widget.</p>

<p align="center">
  <img src="docs/demo.gif" width="838" alt="Two working sessions collapse to a blue arrow. The panel opens when Claude asks a question while Codex keeps testing. Collapsing the unanswered question leaves a pulsing yellow arrow.">
</p>

<p align="center">
  <a href="https://github.com/NicolasSolley/agent-monitor-panel/releases/latest/download/AgentMonitorSetup.exe"><strong>Download for Windows x64</strong></a>
  <br><sub>Windows 10 or 11 · Unsigned</sub>
</p>

Install **Claude Code** or **Codex** separately. You only need one, and the panel doesn’t ask for an API key.

Open **AgentMonitorSetup.exe** and click **Install & open**. Start a local task in Codex or the **Code** tab in Claude Desktop. The panel picks it up automatically.

## Hide it during long tasks

Turn on **Settings → Display → Collapse between updates** to leave just a small arrow on your desktop while your agents work. Turn it off to keep the full panel visible.

<p align="center">
  <img src="docs/desktop-arrow.png" width="838" alt="A blue arrow in the top-right corner of a Windows desktop leaves the notes app clear. A magnified view shows the Working arrow.">
</p>

One arrow shows the status of all your sessions. Click it to open the panel, then click **the same spot** to collapse it again.

<p align="center">
  <img src="docs/arrow-states.gif" width="720" alt="Blue means working. Pulsing yellow means an agent needs you. Green means all visible sessions are done. Gray means idle.">
</p>

## Monitor multiple AI agents

When the panel is tucked away, new sessions and status changes bring it back for **10 seconds**. Questions, approvals and errors stay visible until you handle them or collapse the panel. If you collapse a pending request, the **yellow arrow pulses** even while another agent keeps working.

<p align="center">
  <img src="docs/desktop-1080p.png" width="838" alt="The panel opens in the same desktop corner for a Codex approval. Claude is still working, and a third task is done.">
</p>

Pin the panel over your work or a game. You can minimize Claude Code and Codex and still see what each agent is doing.

<p align="center">
  <img src="docs/adventure.jpg" width="838" alt="In a fullscreen game mockup, the pinned panel at the top right shows a Codex approval, active and completed sessions, and usage limits.">
</p>

## Questions and approvals

Click a request in **Waiting on you** to open the original app. Turn on sound alerts to hear when a session needs you or finishes.

If you skip a question in Codex and it stays on the panel, click **×** beside it. This hides just that question without sending a reply or approving anything.

<p align="center">
  <img src="docs/session-layouts.png" width="676" alt="The same four sessions side by side in Cards with a question preview and Compact with status counts and recent activity.">
</p>

## Track usage limits

See five-hour and weekly limits with reset times when available. In **Settings → Widgets**, choose bars or rings and add usage history or token counts.

<p align="center">
  <img src="docs/usage-layouts.png" width="676" alt="Side-by-side views of usage limits. Bars show Claude and Codex together. Rings show Claude alone with the latest token counts.">
</p>
