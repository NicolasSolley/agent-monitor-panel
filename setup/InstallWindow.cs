using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

internal sealed partial class InstallWindow : Window {
    readonly string home, local, desktop, sourceExe;
    bool busy;

    internal InstallWindow(string home, string local, string desktop, string sourceExe) {
        this.home = home;
        this.local = local;
        this.desktop = desktop;
        this.sourceExe = sourceExe;
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeChanged += (_, e) => {
            if (!IsLoaded || !e.HeightChanged || e.NewSize.Height <= e.PreviousSize.Height) return;
            var area = SystemParameters.WorkArea;
            if (area.Contains(Left, Top) && Top + ActualHeight > area.Bottom)
                Top = Math.Max(area.Top, area.Bottom - ActualHeight);
        };
        if (File.Exists(Path.Combine(local, Install.AppName))) {
            Intro.Text = "Update Agent Monitor Panel for this Windows account. Your layout and settings will stay the same.";
            ShortcutNote.Text = "Close the running panel before updating.";
            Start.Content = "Update & open";
        }
        Claude.Visibility = Offer("claude", "CLAUDE_CONFIG_DIR");
        Codex.Visibility = Offer("codex", "CODEX_HOME");
        if (Claude.Visibility != Visibility.Visible && Codex.Visibility != Visibility.Visible)
            Alerts.Visibility = Visibility.Collapsed;
        if (!File.Exists(Path.Combine(local, "bin", "agent-monitor.exe")))
            Download.Text = "Helper download\n" + Install.Url;
        else Download.Visibility = Visibility.Collapsed;
        Alerts.Collapsed += (_, _) => {
            Claude.IsChecked = Codex.IsChecked = false;
        };
        Closing += (_, e) => e.Cancel = busy;
        PreviewKeyDown += (_, e) => { if (!busy && e.Key == Key.Escape) Close(); };
    }

    Visibility Offer(string agent, string variable) {
        try {
            if (Install.CanOffer(home, local, agent, Environment.GetEnvironmentVariable(variable)))
                return Visibility.Visible;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            ShowNotice("Couldn't check " + agent + " alerts. Local monitoring is still available.");
        }
        return Visibility.Collapsed;
    }

    void ShowNotice(string text) {
        Notice.Text = text;
        Notice.Visibility = Visibility.Visible;
    }

    async void RunSetup(object sender, RoutedEventArgs e) {
        if (busy) return;
        var label = Start.Content;
        var messages = new List<string>();
        try {
            if (Mutex.TryOpenExisting(Install.PanelMutex, out var running)) {
                running.Dispose();
                ShowNotice("Close Agent Monitor Panel and try again.");
                return;
            }
            busy = true;
            Start.IsEnabled = Alerts.IsEnabled = false;
            Start.Content = "Installing…";
            Notice.Visibility = Visibility.Collapsed;
            string exe = await Task.Run(() => Install.InstallFiles(sourceExe, local));
            // Shell links need the UI thread's STA apartment.
            try { Install.Shortcut(desktop, exe); }
            catch (Exception ex) { messages.Add("Couldn't add the desktop shortcut. " + ex.Message + "\nOpen the panel from " + exe); }

            foreach (var (box, agent, name) in new[] { (Claude, "claude", "Claude Code"), (Codex, "codex", "Codex") }) {
                if (!Alerts.IsExpanded || box.Visibility != Visibility.Visible || box.IsChecked != true) continue;
                Start.Content = "Connecting " + name + "…";
                try {
                    await Task.Run(() => Install.Connect(home, local, agent));
                    messages.Add(agent == "codex" ? "Review the hooks in Codex Settings, then start a new task."
                                                  : "Start a new Claude Code session to use alerts.");
                } catch (Exception ex) { messages.Add(name + " alerts couldn't connect. " + ex.Message); }
            }

            if (messages.Count != 0)
                MessageBox.Show(this, string.Join("\n\n", messages), "Agent Monitor Panel", MessageBoxButton.OK);
            using var panel = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = local })
                ?? throw new IOException("Could not open the panel.");
            busy = false;
            Close();
        } catch (Exception ex) {
            busy = false;
            Start.IsEnabled = Alerts.IsEnabled = true;
            Start.Content = label;
            ShowNotice("Setup couldn't finish. " + ex.Message);
        }
    }
}
