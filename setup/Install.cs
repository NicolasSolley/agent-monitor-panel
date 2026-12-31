// Install per user. The panel runs offline without any optional hooks.
#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;

internal static class Install {
    internal const string Url = "https://github.com/paveler/agent-monitor/releases/download/win-v0.1.0/AgentMonitor-0.1.0-portable.exe";
    const string Sha = "C9C31C44BD3B325CC4B01E0B3EFE54242B21AF9B5AA525EA678A1BBF0449AE76";
    internal const string PanelMutex = @"Local\AgentMonitor_Claude_Panel_v1";
    internal const string AppName = "ClaudePanel.exe";
    internal static bool IsInstalled(string sourceExe, string local) =>
        string.Equals(Path.GetFullPath(sourceExe), Path.GetFullPath(Path.Combine(local, AppName)),
                      StringComparison.OrdinalIgnoreCase);

    static string Hash(string path) {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    static void Verify(string file) {
        if (Hash(file) != Sha)
            throw new IOException("Unexpected Agent Monitor version. No hook was run. Use the Integrations menu of your installed version.");
    }

    static string Handler(string local) {
        var bin = Path.Combine(local, "bin");
        var file = Path.Combine(bin, "agent-monitor.exe");
        if (File.Exists(file)) {
            Verify(file);
            return file;
        }
        // Only reached for an explicitly requested connection. Never replace another installation.
        Directory.CreateDirectory(bin);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            using (var client = new HttpClient())
            using (var request = new HttpRequestMessage(HttpMethod.Get, Url)) {
                client.Timeout = TimeSpan.FromSeconds(45);
                request.Headers.UserAgent.ParseAdd("Agent-Monitor-Panel-Setup");
                using var response = client.Send(request);
                response.EnsureSuccessStatusCode();
                using var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                response.Content.ReadAsStream().CopyTo(output);
            }
            Verify(temp);
            File.Move(temp, file);
        } finally {
            if (File.Exists(temp)) File.Delete(temp);
        }
        return file;
    }

    static bool UsesDefaultFolder(string folder, string? custom) {
        if (String.IsNullOrWhiteSpace(custom)) return true;
        try {
            return Path.IsPathRooted(custom) &&
                String.Equals(Path.GetFullPath(custom).TrimEnd('\\','/'),folder,StringComparison.OrdinalIgnoreCase);
        } catch (ArgumentException) { return false; }
          catch (NotSupportedException) { return false; }
          catch (IOException) { return false; }
    }

    static string Config(string home, string agent) => agent switch {
        "claude" => Path.Combine(home, ".claude", "settings.json"),
        "codex" => Path.Combine(home, ".codex", "hooks.json"),
        _ => throw new ArgumentOutOfRangeException(nameof(agent))
    };

    static bool Registered(string config, string agent) {
        if (!File.Exists(config)) return false;
        string text = File.ReadAllText(config);
        return text.Contains("agent-monitor.exe", StringComparison.OrdinalIgnoreCase)
            && text.Contains("--hook " + agent, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool CanOffer(string home, string local, string agent, string? custom) {
        var config = Config(home, agent);
        var folder = Path.GetDirectoryName(config)!;
        if (!UsesDefaultFolder(folder, custom) || !Directory.Exists(folder)) return false;
        return !File.Exists(Path.Combine(local, "bin", "agent-monitor.exe")) || !Registered(config, agent);
    }

    // Called only for agents explicitly selected in the installer.
    internal static void Connect(string home, string local, string agent) {
        string env = agent == "codex" ? "CODEX_HOME" : "CLAUDE_CONFIG_DIR";
        var config = Config(home, agent);
        if (!CanOffer(home, local, agent, Environment.GetEnvironmentVariable(env))) return;
        var handler = Handler(local);
        if (Registered(config, agent)) return;
        // Preserve the last backup before the handler writes a new one.
        if (File.Exists(config + ".agentmonitor-backup")) {
            var copy = config + "." + Guid.NewGuid().ToString("N") + ".agentmonitor-backup";
            File.Copy(config + ".agentmonitor-backup", copy, false);
        }
        Verify(handler);
        var start = new ProcessStartInfo(handler,"--connect " + agent) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = local
        };
        using (var proc = Process.Start(start)) {
            if (proc == null || !proc.WaitForExit(15000) || proc.ExitCode != 0)
                throw new IOException("Unable to confirm connection. Check AgentMonitor\\app.log.");
        }
        if (!Registered(config, agent))
            throw new IOException("No matching hook was found after setup. Check " + config);
    }

    internal static string InstallFiles(string sourceExe, string local) {
        if (!File.Exists(sourceExe)) throw new FileNotFoundException("Could not find the installer.", sourceExe);
        Directory.CreateDirectory(local);
        string dest = Path.Combine(local,AppName);
        using (var license = typeof(Install).Assembly.GetManifestResourceStream("Panel.License")
                           ?? throw new IOException("Missing license file."))
        using (var output = File.Create(Path.Combine(local, "AgentMonitor-Panel-LICENSE.txt")))
            license.CopyTo(output);
        if (File.Exists(dest) && Hash(sourceExe)==Hash(dest)) return dest;
        string stage = Path.Combine(local,"panel-" + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            // Install the running bundle, including its runtime and license.
            File.Copy(sourceExe,stage,false);
            if (Hash(stage) != Hash(sourceExe)) throw new IOException("Copy verification failed. Please try again.");
            if (File.Exists(dest)) {
                string backup = dest + "." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
                File.Replace(stage,dest,backup);
            } else File.Move(stage,dest);
        } finally {
            if (File.Exists(stage)) File.Delete(stage);
        }
        return dest;
    }

    // WScript.Shell can lose characters outside the system code page in profile paths.
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
    internal class ShellLink {}

    // Methods must be declared in the native IShellLinkW vtable order.
    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellLinkW {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int count, IntPtr findData, uint flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder text, int count);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string text);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int count);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string path);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int count);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
        void GetHotkey(out ushort key);
        void SetHotkey(ushort key);
        void GetShowCmd(out int command);
        void SetShowCmd(int command);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int count, out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
        void Resolve(IntPtr window, uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string path);
    }

    internal static void Shortcut(string desktop,string exe) {
        if (!Directory.Exists(desktop)) throw new IOException("Desktop folder unavailable.");
        string file = Path.Combine(desktop,"Agent Monitor Panel.lnk");
        var link = (IShellLinkW)new ShellLink();
        try {
            var persist = (IPersistFile)link;
            if (File.Exists(file)) {
                persist.Load(file, 0);
                var target = new StringBuilder(32768);
                link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
                if (!String.Equals(target.ToString(),exe,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("An unrelated shortcut already has this name.");
            }
            string directory = Path.GetDirectoryName(exe) ?? throw new IOException("Missing panel folder.");
            link.SetPath(exe);
            link.SetWorkingDirectory(directory);
            link.SetDescription("Local Claude Code and Codex sessions");
            link.SetIconLocation(exe,0);
            persist.Save(file, true);
        } finally {
            Marshal.FinalReleaseComObject(link);
        }
    }
}
