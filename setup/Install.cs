// Install per user. The panel runs offline without any optional hooks.
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Security.Cryptography;
using System.Text;

internal static class Install {
    const string Url = "https://github.com/paveler/agent-monitor/releases/download/win-v0.1.0/AgentMonitor-0.1.0-portable.exe";
    const string Sha = "C9C31C44BD3B325CC4B01E0B3EFE54242B21AF9B5AA525EA678A1BBF0449AE76";
    const string AppName = "ClaudePanel.exe";
    static readonly string Root = AppContext.BaseDirectory;

    static bool Ask(string question) {
        Console.Write(question + " [y/N] ");
        string answer = (Console.ReadLine() ?? "").Trim();
        return answer.Equals("y", StringComparison.OrdinalIgnoreCase)
            || answer.Equals("yes", StringComparison.OrdinalIgnoreCase);
    }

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
            Console.WriteLine("Downloading the upstream handler from " + Url);
            using (var client = new HttpClient())
            using (var request = new HttpRequestMessage(HttpMethod.Get, Url)) {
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

    internal static void OfferHooks(string home, string local, string agent) {
        string label = agent == "codex" ? "Codex" : "Claude Code";
        string env = agent == "codex" ? "CODEX_HOME" : "CLAUDE_CONFIG_DIR";
        string folder = Path.Combine(home, "." + agent);
        string? custom = Environment.GetEnvironmentVariable(env);
        if (!UsesDefaultFolder(folder,custom)) {
            Console.WriteLine("Keeping " + label + " in read-only mode because " + env + " is customized.");
            return;
        }
        if (!Directory.Exists(folder)) return;
        var config = Path.Combine(folder, agent == "codex" ? "hooks.json" : "settings.json");
        var binary = Path.Combine(local, "bin", "agent-monitor.exe");
        bool existing = File.Exists(config) && File.ReadAllText(config).IndexOf("agent-monitor.exe",StringComparison.OrdinalIgnoreCase)>=0;
        if (existing && File.Exists(binary)) {
            Console.WriteLine(label + " already has Agent Monitor settings. Leaving them alone.");
            return;
        }
        Console.WriteLine();
        Console.WriteLine(label + " detected. Optional hooks report approvals and turn changes.");
        Console.WriteLine("They can save session titles, paths and message excerpts to this Windows profile.");
        if (!File.Exists(binary))
            Console.WriteLine("This downloads the unsigned paveler/agent-monitor Windows 0.1.0 handler from GitHub and checks its SHA-256.");
        if (existing) {
            if (Ask("Restore the missing Agent Monitor handler?")) Handler(local);
            return;
        }
        Console.WriteLine("The handler will add hooks to " + config + " and back up any existing file.");
        if (!Ask("Connect " + label + " alerts?")) return;
        var handler = Handler(local);
        // The upstream tool uses a fixed backup name. Preserve earlier backups across reconnects.
        if (File.Exists(config + ".agentmonitor-backup")) {
            var copy = config + "." + Guid.NewGuid().ToString("N") + ".agentmonitor-backup";
            File.Copy(config + ".agentmonitor-backup", copy, false);
            Console.WriteLine("Prior backup retained at " + copy);
        }
        Verify(handler);
        var start = new ProcessStartInfo(handler,"--connect " + agent) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = local
        };
        using (var proc = Process.Start(start)) {
            if (proc == null || !proc.WaitForExit(15000) || proc.ExitCode != 0)
                throw new IOException("Unable to confirm connection. Check AgentMonitor\\app.log.");
        }
        if (!File.Exists(config) || File.ReadAllText(config).IndexOf("--hook " + agent,StringComparison.OrdinalIgnoreCase)<0)
            throw new IOException("No matching hook was found after setup. Check " + config);
        Console.WriteLine(agent == "codex" ? "Review the new hooks in Codex Settings before they can run." : "Start a new Claude Code session to load the hooks.");
    }

    internal static string InstallFiles(string source, string local) {
        Directory.CreateDirectory(local);
        string dest = Path.Combine(local,AppName);
        string build = Path.Combine(source,AppName);
        if (File.Exists(dest) && Hash(build)==Hash(dest)) return dest;
        string stage = Path.Combine(local,"panel-" + Guid.NewGuid().ToString("N") + ".tmp");
        try {
            File.Copy(build,stage,false);
            if (File.Exists(dest)) {
                string backup = dest + "." + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff") + ".bak";
                File.Replace(stage,dest,backup);
                Console.WriteLine("Saved the previous panel at " + backup);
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
        Console.WriteLine("Desktop shortcut created.");
    }

    [STAThread] public static int Main() {
        try {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (String.IsNullOrEmpty(home) || String.IsNullOrEmpty(appData))
                throw new IOException("Windows could not determine the current user profile.");
            var local = Path.Combine(appData,"AgentMonitor");
            Console.WriteLine("Installing the display for this Windows user only.");
            var exe = InstallFiles(Root,local);
            Console.WriteLine("Panel installed at " + exe);
            var license = Path.Combine(Root,"LICENSE");
            if (File.Exists(license)) File.Copy(license,Path.Combine(local,"AgentMonitor-Panel-LICENSE.txt"),true);
            Console.WriteLine("Local sessions are detected automatically. Press Enter to skip optional hooks.");
            foreach (var agent in new[]{"claude","codex"}) {
                try {OfferHooks(home,local,agent);}
                catch (Exception ex) {Console.WriteLine("Optional " + agent + " connection skipped. " + ex.Message);}
            }
            try {Shortcut(desktop,exe);}
            catch(Exception ex) {Console.WriteLine("Could not create shortcut. " + ex.Message);}
            using var panel = Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,WorkingDirectory=local})
                ?? throw new IOException("Could not start the panel.");
            Console.WriteLine("Panel started. Press Enter to finish.");
            Console.ReadLine();
            return 0;
        } catch(Exception ex) {
            Console.Error.WriteLine(ex.Message);
            Console.Error.WriteLine("If the panel is already open, close it and try setup again.");
            return 1;
        }
    }
}
