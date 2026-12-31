// All paths are under the disposable smoke profile. Never launch a file or connect a hook.
using System;
using System.IO;
using System.Linq;
using Json = System.Text.Json.JsonSerializer;

internal static class InstallSmoke {
    static void Expect(bool ok, string label) {
        if (!ok) throw new InvalidOperationException(label);
        Console.WriteLine("PASS  " + label);
    }

    public static void Check(string root) {
        Directory.CreateDirectory(root);
        string local = Path.Combine(root, "Local", "AgentMonitor");
        string source = Path.Combine(root, "AgentMonitorSetup (1).exe");
        string target = Path.Combine(local, "ClaudePanel.exe");
        byte[] first = { 0, 1, 255, 2 };
        byte[] second = { 7, 120, 0, 44, 3 };
        File.WriteAllBytes(source, first);
        string installed = Install.InstallFiles(source, local);
        Expect(installed == target && File.ReadAllBytes(target).SequenceEqual(first) &&
               Install.IsInstalled(target, local) && !Install.IsInstalled(source, local) &&
               !Install.IsInstalled(Path.Combine(root, "ClaudePanel.exe"), local),
               "Setup copies a renamed download and distinguishes the installed path");
        using (var license = new StreamReader(typeof(Install).Assembly.GetManifestResourceStream("Panel.License"))) {
            string notice = File.ReadAllText(Path.Combine(local, "AgentMonitor-Panel-LICENSE.txt"));
            Expect(notice.Contains("MIT License") && notice == license.ReadToEnd(),
                   "Setup writes the complete embedded license without a sidecar file");
        }

        string prefs = Path.Combine(local, "panel-settings.json");
        const string saved = "{\"Agent\":2}";
        File.WriteAllText(prefs, saved);
        Install.InstallFiles(source, local);
        Expect(!Directory.EnumerateFiles(local, "*.bak").Any(), "Unchanged setup skips the backup");
        File.WriteAllBytes(source, second);
        Install.InstallFiles(source, local);
        Install.InstallFiles(source, local);
        string backup = Directory.GetFiles(local, "*.bak").Single();
        Expect(File.ReadAllBytes(backup).SequenceEqual(first) && File.ReadAllBytes(target).SequenceEqual(second)
               && File.ReadAllText(prefs) == saved && !Directory.EnumerateFiles(local, "*.tmp").Any(),
               "Updating preserves settings and backs up the previous version exactly once");

        string desktop = Directory.CreateDirectory(Path.Combine(root, "Test desktop")).FullName;
        string shortcut = Path.Combine(desktop, "Agent Monitor Panel.lnk");
        Install.Shortcut(desktop, target);
        Install.Shortcut(desktop, target);
        Expect(File.Exists(shortcut), "Setup can recreate its shortcut on a Unicode desktop path");
        byte[] original = File.ReadAllBytes(shortcut);
        bool rejected = false;
        try { Install.Shortcut(desktop, source); }
        catch (IOException) { rejected = true; }
        Expect(rejected && File.ReadAllBytes(shortcut).SequenceEqual(original),
               "A same-name shortcut to a different program stays intact");

        foreach (string agent in new[] { "claude", "codex" }) CheckOffer(root, agent);
    }

    static void CheckOffer(string root, string agent) {
        string home = Path.Combine(root, agent);
        string local = Path.Combine(home, "local");
        string folder = Path.Combine(home, "." + agent);
        string config = Path.Combine(folder, agent == "codex" ? "hooks.json" : "settings.json");
        string binary = Path.Combine(local, "bin", "agent-monitor.exe");
        bool Offer(string path = null) => Install.CanOffer(home, local, agent, path);
        Expect(!Offer() && !Directory.Exists(home), agent + " detection leaves a missing profile alone");
        Directory.CreateDirectory(folder);
        string custom = Directory.CreateDirectory(Path.Combine(home, "custom")).FullName;
        Expect(Offer() && Offer(folder) && !Offer(custom) && !Offer("relative") && !File.Exists(config),
               agent + " alerts are offered only for the default folder");

        string Hooks(string provider) {
            string command = "\"" + binary + "\" --hook " + provider;
            var hook = new { type = "command", command };
            return Json.Serialize(new { hooks = new { Stop = new[] { new { hooks = new[] { hook } } } } });
        }
        string expected = Hooks(agent);
        File.WriteAllText(config, expected);
        Expect(Offer() && !File.Exists(binary), agent + " can restore a missing handler");
        Directory.CreateDirectory(Path.GetDirectoryName(binary));
        File.WriteAllText(binary, "test fixture");
        Expect(!Offer() && File.ReadAllText(config) == expected, agent + " setup leaves existing hooks alone");
        File.WriteAllText(config, Hooks(agent == "codex" ? "claude" : "codex"));
        Expect(Offer(), agent + " still offers alerts when only another provider has a hook");
    }
}
