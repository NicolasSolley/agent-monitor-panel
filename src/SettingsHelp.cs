using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

partial class PanelWindow {
    static string SettingDescription(string label)=>label switch {
        "Widgets"=>"Arrange widgets and choose how sessions, requests and usage limits appear.",
        "Display"=>"Set the window appearance and notification sound.",
        "Agents"=>"Choose which local coding sessions the panel follows.",
        "Sessions"=>"See the current status and agent for each session. Click a row to return to that conversation.",
        "Waiting on you"=>"Questions, approvals and problems appear here first, even if other work is still running.",
        "Status counts"=>"Count sessions that are working, need you or have finished their latest turn.",
        "Usage limits"=>"See how much of each reported plan limit you’ve used and when it resets.",
        "Usage history"=>"See recent limit readings or a chart of output tokens when limit history is unavailable.",
        "Token usage"=>"See the latest reported input and output token counts. Cached input is included.",
        "Recent activity"=>"Review the last five status changes since opening the panel. A session may appear more than once.",
        "Appearance"=>"Choose a light or dark background for both the panel and Settings.",
        "Collapse between updates"=>"Show updates for 10 seconds and keep requests open. If you collapse a request, the arrow pulses yellow. Blue means working, green means done and gray means idle.",
        "Corners"=>"Choose rounded or square outer corners for both windows. The cards inside stay the same.",
        "Hide window borders"=>"Remove the outline around both windows. You can still resize the panel from its edges and corners.",
        "Frosted glass"=>"Blur what’s behind both windows. This needs Windows 11 with transparency effects enabled.",
        "Accent color"=>"Choose a color for selected controls and the pin. Status and usage colors stay the same.",
        "Hide widget titles"=>"Hide widget headings, counts and fold arrows. Divider lines stay visible. Turn this off to restore your folds.",
        "Session layout"=>"List shows titles, Compact fits more sessions on screen, and Cards gives each session a background.",
        "Sessions to show"=>"Limit how many sessions appear before Show all. Requests that need you stay visible.",
        "Limit gauges"=>"Detailed shows bars and reset times. Rings puts the percentage inside a circle.",
        "Show session titles"=>"Show the conversation name when available. Turn this off for more privacy when sharing your screen.",
        "Show time since activity"=>"Show how long ago each session or request last updated. Recent activity always shows times.",
        "Show current action"=>"Show an extra line about what the agent is doing when available in List or Cards.",
        "Show finished turns in Sessions"=>"Keep completed turns in Sessions until you clear them or they age out. New work brings a session back.",
        "Question and reply previews"=>"Show short message excerpts in List or Cards. Turn this off to keep message text private.",
        "Sound when needed or done"=>"Play a Windows sound when a session needs attention or finishes a turn.",
        "Show sessions from"=>"Follow Claude Code, Codex or both on this computer. Changing the filter leaves existing connections in place.",
        "Read Claude Desktop usage"=>"Read Claude’s five-hour and weekly limits. While minimized, Claude’s usage menu can open briefly to refresh a missing meter.",
        "Connect Codex alerts…"=>"Set up local hooks so the panel can receive Codex approval requests and turn changes.",
        "Reset layout"=>"Restore the default widgets and appearance. Your choice of agents stays the same.",
        "Done"=>"Close Settings. Changes are saved as you make them.",
        "ON YOUR PANEL"=>"Drag any row to move it, or focus it and use the up and down arrow keys.",
        "ADD WIDGETS"=>"Add a section to the bottom of your panel, then drag it where you want it.",
        "WHEN EMPTY"=>"Choose what each section does when it has nothing to show.",
        "LAYOUT"=>"Adjust the appearance of the panel and Settings.",
        "Options ↓"=>"Jump down to widget headings, empty sections, session layouts and usage gauges.",
        "WIDGET OPTIONS"=>"Control the headings above the widgets on your panel.",
        "SESSIONS"=>"Choose how much information each session shows.",
        "USAGE"=>"Choose how to display usage limits and where to read them.",
        "NOTIFICATIONS"=>"Choose when the panel plays a sound.",
        "LOCAL SESSIONS"=>"Only local coding sessions for this Windows account are monitored.",
        "CODEX ALERTS"=>"Hooks can report requests for permission that the local session log may omit.",

        _=>""
    };
    static void Explain(FrameworkElement target,string description){
        if(!String.IsNullOrWhiteSpace(description))AutomationProperties.SetHelpText(target,description);
    }
    void ExplainLabel(TextBlock label,string description){
        if(String.IsNullOrWhiteSpace(description))return;
        // Keep the row clickable but restrict pointer help to the text.
        label.HorizontalAlignment=HorizontalAlignment.Left;
        label.VerticalAlignment=VerticalAlignment.Center;
        var copy=Para(description,12.5,Fg);
        copy.MaxWidth=238;
        copy.TextTrimming=TextTrimming.None;
        label.ToolTip=new ToolTip{
            Content=copy,Padding=new Thickness(10,7,10,8),Placement=PlacementMode.Mouse,
            Background=Paint(Light?"#FAFBFD":"#303036"),BorderBrush=Paint(Outline),
            BorderThickness=new Thickness(1),UseLayoutRounding=true
        };
        ToolTipService.SetInitialShowDelay(label,900);
        ToolTipService.SetShowDuration(label,12000);
        ToolTipService.SetBetweenShowDelay(label,0);
        Explain(label,description);
    }
    string EmptyDescription(string label)=>label switch {
        "Hide"=>"Remove the heading and its contents until something needs your attention.",
        "Collapse" when opt.HideWidgetTitles=>"With widget titles hidden, this section disappears until new activity arrives.",
        "Collapse"=>"Keep just the heading when empty. New activity opens the section automatically.",
        _=>"Leave the section visible with a short message when it’s empty."
    };
}
