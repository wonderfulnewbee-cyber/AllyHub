using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace AllyHub
{
    internal sealed class Game
    {
        public string Id, Name, Executable, InstallDir, CoverPath, WideCoverPath, HeroPath;
        public bool IsSteam;
    }

    internal static class Catalog
    {
        public static List<Game> ScanSteam()
        {
            string root = RegistryString(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
            if (!Directory.Exists(root))
                root = RegistryString(Registry.LocalMachine, @"Software\WOW6432Node\Valve\Steam", "InstallPath");
            if (!Directory.Exists(root))
                root = RegistryString(Registry.LocalMachine, @"Software\Valve\Steam", "InstallPath");
            if (!Directory.Exists(root))
                root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
            return ScanSteamAt(root);
        }

        private static string RegistryString(RegistryKey hive, string key, string name)
        {
            try
            {
                using (RegistryKey item = hive.OpenSubKey(key))
                    return item == null ? null : Convert.ToString(item.GetValue(name), CultureInfo.InvariantCulture);
            }
            catch (Exception ex) { if (!Unavailable(ex)) throw; return null; }
        }

        internal static bool Unavailable(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException ||
                   ex is ArgumentException || ex is NotSupportedException;
        }

        public static List<Game> ScanSteamAt(string steamRoot)
        {
            var games = new List<Game>();
            if (!Directory.Exists(steamRoot)) return games;
            steamRoot = Path.GetFullPath(steamRoot);
            var libraries = new List<string> { steamRoot };
            var seenRoots = new HashSet<string>(libraries, StringComparer.OrdinalIgnoreCase);
            foreach (string location in new[] { "steamapps", "config" })
            {
                var config = Vdf.Read(Path.Combine(steamRoot, location, "libraryfolders.vdf"));
                var folders = Vdf.Section(config, "libraryfolders");
                if (folders == null) continue;
                foreach (var pair in folders)
                {
                    uint index;
                    if (!UInt32.TryParse(pair.Key, NumberStyles.None, CultureInfo.InvariantCulture, out index)) continue;
                    var section = pair.Value as Dictionary<string, object>;
                    string path = section == null ? pair.Value as string : Vdf.Value(section, "path");
                    if (!Directory.Exists(path) || !Path.IsPathRooted(path)) continue;
                    path = Path.GetFullPath(path);
                    if (seenRoots.Add(path)) libraries.Add(path);
                }
            }

            string cache = Path.Combine(steamRoot, "appcache", "librarycache");
            var seenApps = new HashSet<string>();
            foreach (string library in libraries)
            {
                string apps = Path.Combine(library, "steamapps");
                foreach (string file in Entries(apps, "appmanifest_*.acf", false))
                {
                    try
                    {
                        Game game = ReadGame(file, apps);
                        if (game == null || !seenApps.Add(game.Id)) continue;
                        FindArt(game, cache);
                        games.Add(game);
                    }
                    catch (Exception ex) { if (!Unavailable(ex)) throw; }
                }
            }
            games.Sort(delegate(Game left, Game right) {
                int order = StringComparer.CurrentCultureIgnoreCase.Compare(left.Name, right.Name);
                return order == 0 ? StringComparer.Ordinal.Compare(left.Id, right.Id) : order;
            });
            return games;
        }

        private static Game ReadGame(string manifest, string apps)
        {
            var state = Vdf.Section(Vdf.Read(manifest), "AppState");
            string id = Vdf.Value(state, "appid");
            string name = Vdf.Value(state, "name");
            string folder = Vdf.Value(state, "installdir");
            if (!SteamId(id) || id == "228980" || String.IsNullOrWhiteSpace(name) ||
                String.IsNullOrWhiteSpace(folder) || Path.IsPathRooted(folder) || folder.IndexOf(':') >= 0 ||
                !String.Equals(Path.GetFileName(manifest), "appmanifest_" + id + ".acf",
                               StringComparison.OrdinalIgnoreCase)) return null;
            string common = Path.GetFullPath(Path.Combine(apps, "common")) + Path.DirectorySeparatorChar;
            string install = Path.GetFullPath(Path.Combine(common, folder)).TrimEnd('\\', '/');
            if (!install.StartsWith(common, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(install)) return null;
            uint flags;
            if (UInt32.TryParse(Vdf.Value(state, "StateFlags"), out flags) && (flags & 4) == 0)
            {
                long bytes;
                if ((flags & 2049) != 0 || !Int64.TryParse(Vdf.Value(state, "SizeOnDisk"), out bytes) || bytes <= 0)
                    return null;
            }
            return new Game { Id = id, Name = name.Trim(), InstallDir = install, IsSteam = true };
        }

        private static bool SteamId(string id)
        {
            uint number;
            return UInt32.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                   number > 0 && number.ToString(CultureInfo.InvariantCulture) == id;
        }

        private static string[] Entries(string path, string pattern, bool directories)
        {
            if (!Directory.Exists(path)) return new string[0];
            try { return directories ? Directory.GetDirectories(path, pattern) : Directory.GetFiles(path, pattern); }
            catch (Exception ex) { if (!Unavailable(ex)) throw; return new string[0]; }
        }

        private static void FindArt(Game game, string cache)
        {
            if (!Directory.Exists(cache)) return;
            string app = Path.Combine(cache, game.Id);
            var folders = new List<string> { app };
            folders.AddRange(Entries(app, "*", true));
            // Current Steam clients keep each artwork asset under its content hash.
            var files = new List<string>();
            foreach (string folder in folders) files.AddRange(Entries(folder, "*", false));
            files.AddRange(Entries(cache, game.Id + "_*", false));
            string[] covers = { "library_600x900_2x", "library_600x900", "library_capsule_2x", "library_capsule" };
            string[] heroes = { "library_hero_2x", "library_hero", "library_header", "header" };
            game.CoverPath = Artwork(files, game.Id, covers);
            game.WideCoverPath = Artwork(files, game.Id, new[] { "library_header_2x", "library_header", "header", "capsule_616x353", "capsule_467x181", "capsule_231x87" });
            game.HeroPath = Artwork(files, game.Id, heroes);
        }

        private static string Artwork(List<string> files, string id, string[] names)
        {
            string best = null;
            int bestRank = Int32.MaxValue;
            foreach (string file in files)
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                if (extension != ".jpg" && extension != ".jpeg" && extension != ".png") continue;
                string stem = Path.GetFileNameWithoutExtension(file);
                if (stem.StartsWith(id + "_", StringComparison.Ordinal)) stem = stem.Substring(id.Length + 1);
                for (int i = 0; i < names.Length; i++)
                {
                    bool exact = stem.Equals(names[i], StringComparison.OrdinalIgnoreCase);
                    if (!exact && !stem.StartsWith(names[i] + "_", StringComparison.OrdinalIgnoreCase)) continue;
                    int rank = i * 2 + (exact ? 0 : 1);
                    if (rank < bestRank) { bestRank = rank; best = file; }
                }
            }
            return best;
        }

        public static Game Local(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                path = Path.GetFullPath(path);
                if (!Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase)) return null;
                return new Game { Id = "local:" + path.ToUpperInvariant(), Name = Path.GetFileNameWithoutExtension(path),
                    InstallDir = Path.GetDirectoryName(path), Executable = path };
            }
            catch (Exception ex) { if (!Unavailable(ex)) throw; return null; }
        }

        public static PlaySession Launch(Game game)
        {
            if (game == null) throw new ArgumentNullException("game");
            if (game.IsSteam)
            {
                if (!SteamId(game.Id)) throw new ArgumentException("无效的 Steam 游戏编号。");
                using (Process handler = Process.Start(new ProcessStartInfo("steam://rungameid/" + game.Id)
                                                       { UseShellExecute = true }))
                {
                    // The URI handler can be Steam itself and never represents game exit.
                }
                return new PlaySession(game, null);
            }
            Game local = Local(game.Executable);
            if (local == null) throw new FileNotFoundException("找不到游戏的 EXE 文件。", game.Executable);
            var info = new ProcessStartInfo(local.Executable) { WorkingDirectory = local.InstallDir, UseShellExecute = true };
            Process process = Process.Start(info);
            if (process == null) throw new InvalidOperationException("Windows 未返回游戏进程。");
            return new PlaySession(local, process);
        }
    }

    // Text KeyValues, used by Steam's local manifest and library list files.
    internal sealed class Vdf
    {
        private readonly string source;
        private int pos;

        private Vdf(string source) { this.source = source; }

        public static Dictionary<string, object> Read(string path)
        {
            try
            {
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8, true))
                {
                    if (stream.Length > 16 * 1024 * 1024) return null;
                    return new Vdf(reader.ReadToEnd()).Block(0);
                }
            }
            catch (FormatException) { return null; }
            catch (Exception ex) { if (!Catalog.Unavailable(ex)) throw; return null; }
        }

        public static Dictionary<string, object> Section(Dictionary<string, object> obj, string key)
        {
            object item;
            return obj != null && obj.TryGetValue(key, out item) ? item as Dictionary<string, object> : null;
        }

        public static string Value(Dictionary<string, object> obj, string key)
        {
            object item;
            return obj != null && obj.TryGetValue(key, out item) ? item as string : null;
        }

        private Dictionary<string, object> Block(int depth)
        {
            if (depth > 64) throw new FormatException();
            var obj = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            while (true)
            {
                Skip();
                if (pos == source.Length) { if (depth > 0) throw new FormatException(); return obj; }
                if (source[pos] == '}') { if (depth == 0) throw new FormatException(); pos++; return obj; }
                string key = Atom();
                Skip();
                if (pos < source.Length && source[pos] == '{') { pos++; obj[key] = Block(depth + 1); }
                else obj[key] = Atom();
            }
        }

        private void Skip()
        {
            while (pos < source.Length)
            {
                if (Char.IsWhiteSpace(source[pos])) { pos++; continue; }
                if (pos + 1 >= source.Length || source[pos] != '/' || source[pos + 1] != '/') return;
                while (pos < source.Length && source[pos] != '\n') pos++;
            }
        }

        private string Atom()
        {
            if (pos == source.Length || source[pos] == '{' || source[pos] == '}') throw new FormatException();
            if (source[pos] != '"')
            {
                int start = pos++;
                while (pos < source.Length && !Char.IsWhiteSpace(source[pos]) &&
                       source[pos] != '{' && source[pos] != '}' && source[pos] != '"') pos++;
                return source.Substring(start, pos - start);
            }
            pos++;
            var token = new StringBuilder();
            while (pos < source.Length)
            {
                char c = source[pos++];
                if (c == '"') return token.ToString();
                if (c == '\\' && pos < source.Length && (source[pos] == '\\' || source[pos] == '"')) c = source[pos++];
                token.Append(c);
            }
            throw new FormatException();
        }
    }

    internal sealed class PlaySession : IDisposable
    {
        private readonly Game game;
        private Process local;
        private Process windowProcess;
        private IntPtr gameWindow, launchWindow;
        private readonly string installPrefix;
        private readonly int hubPid;
        private readonly uint desktopSession;
        private readonly StringBuilder imagePath = new StringBuilder(32768);
        private TimeSpan nextWindowScan;
        private TimeSpan? localExit;
        private TimeSpan nextChildScan;
        private bool pendingChild;
        private bool requestedRestore;
        private readonly Stopwatch timer = Stopwatch.StartNew();
        private TimeSpan lastRunning, nextProcessScan;
        private bool ended;
        public bool Started { get; private set; }
        public bool TimedOut { get; private set; }
        public bool ForegroundDenied { get; private set; }

        internal PlaySession(Game game, Process process)
        {
            this.game = game;
            local = process;
            using (var hub = Process.GetCurrentProcess()) { hubPid = hub.Id; desktopSession = (uint)hub.SessionId; }
            if (!String.IsNullOrEmpty(game.InstallDir))
                installPrefix = game.InstallDir.TrimEnd('\\','/') + Path.DirectorySeparatorChar;
            Started = process != null;
        }

        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        private delegate bool EnumWindowProc(IntPtr hwnd, IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowProc callback, IntPtr data);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int command);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll", EntryPoint="GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
        [DllImport("kernel32.dll")] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint process);
        [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint pid, out uint session);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        private struct ProcessEntry
        {
            public uint size, usage, pid;
            public UIntPtr heap;
            public uint module, threads, parent;
            public int priority;
            public uint flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] public string exe;
        }

        public void BeginHandoff(IntPtr hubWindow) { launchWindow = hubWindow; }
        public void CancelHandoff() { launchWindow = IntPtr.Zero; }

        private static int OwnerPid(IntPtr hwnd)
        {
            int id;
            return GetWindowThreadProcessId(hwnd, out id) != 0 ? id : 0;
        }

        private static bool Running(Process process)
        {
            if (process == null) return false;
            try { return !process.HasExited; }
            catch (InvalidOperationException) { return false; }
            catch (Win32Exception) { return false; }
        }

        private static Dictionary<uint,uint> ParentProcesses()
        {
            var parents = new Dictionary<uint,uint>();
            IntPtr snapshot = CreateToolhelp32Snapshot(2, 0); // TH32CS_SNAPPROCESS
            if (snapshot == new IntPtr(-1)) return parents;
            try
            {
                var entry = new ProcessEntry { size=(uint)Marshal.SizeOf(typeof(ProcessEntry)) };
                if (Process32First(snapshot,ref entry))
                    do { parents[entry.pid] = entry.parent; } while (Process32Next(snapshot,ref entry));
            }
            finally { CloseHandle(snapshot); }
            return parents;
        }

        private static bool DescendsFrom(int pid, int launcher, Dictionary<uint,uint> parents)
        {
            uint current = (uint)pid;
            for (int i = 0; i < 32 && parents.TryGetValue(current, out current); i++)
                if (current == launcher) return true;
            return false;
        }

        private bool InstalledProcess(int pid)
        {
            uint session;
            if (installPrefix == null || pid == hubPid || !ProcessIdToSessionId((uint)pid,out session) ||
                session != desktopSession) return false;
            IntPtr handle = OpenProcess(0x1000,false,pid);
            if (handle == IntPtr.Zero) return false;
            try
            {
                int length = imagePath.Capacity;
                imagePath.Length = 0;
                return QueryFullProcessImageName(handle,0,imagePath,ref length) &&
                    imagePath.ToString().StartsWith(installPrefix,StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseHandle(handle); }
        }

        private bool HasLiveChild()
        {
            var parents = ParentProcesses();
            foreach (uint pid in parents.Keys)
                if (DescendsFrom((int)pid, local.Id, parents) && InstalledProcess((int)pid)) return true;
            return false;
        }

        private void FindWindow()
        {
            Dictionary<uint,uint> parents = null;
            int rootPid = local == null ? 0 : local.Id;
            EnumWindows(delegate(IntPtr hwnd, IntPtr unused) {
                int cloaked;
                const int Owner=4, ExStyle=-20, ToolWindow=0x80, DwmCloaked=14;
                if (!IsWindowVisible(hwnd) || GetWindow(hwnd,Owner) != IntPtr.Zero ||
                    (GetWindowLong(hwnd,ExStyle) & ToolWindow) != 0 ||
                    (DwmGetWindowAttribute(hwnd,DwmCloaked,out cloaked,sizeof(int)) == 0 && cloaked != 0)) return true;
                int pid = OwnerPid(hwnd);
                if (pid == 0) return true;
                if (pid != rootPid)
                {
                    if (!InstalledProcess(pid)) return true;
                    if (rootPid != 0)
                    {
                        if (parents == null) parents = ParentProcesses();
                        if (!DescendsFrom(pid,rootPid,parents)) return true;
                    }
                }
                Process candidate = null;
                try
                {
                    candidate = Process.GetProcessById(pid);
                    if (candidate.HasExited || (rootPid != 0 && pid != rootPid && candidate.StartTime < local.StartTime)) return true;
                    if (windowProcess != null) windowProcess.Dispose();
                    windowProcess = candidate; candidate = null; gameWindow = hwnd;
                    return false;
                }
                catch (Exception ex)
                {
                    if (!(ex is Win32Exception || ex is InvalidOperationException || ex is ArgumentException)) throw;
                    return true;
                }
                finally { if (candidate != null) candidate.Dispose(); }
            }, IntPtr.Zero);
        }

        public void ObserveWindow()
        {
            ObserveWindow(GetForegroundWindow, SetForegroundWindow);
        }

        internal void ObserveWindow(Func<IntPtr> foregroundWindow, Func<IntPtr,bool> activate)
        {
            ForegroundDenied = false;
            if (ended) return;
            IntPtr foreground = foregroundWindow();
            if (timer.Elapsed > TimeSpan.FromSeconds(120) ||
                (foreground != launchWindow && foreground != IntPtr.Zero)) CancelHandoff();
            if (!Running(windowProcess) || OwnerPid(gameWindow) != windowProcess.Id ||
                !IsWindowVisible(gameWindow))
            {
                gameWindow = IntPtr.Zero;
                if (timer.Elapsed < nextWindowScan) return;
                // A bootstrap can exit before its game creates a window. Keep that search bounded.
                if (timer.Elapsed > TimeSpan.FromSeconds(120) && (local == null || Running(local))) return;
                nextWindowScan = timer.Elapsed + TimeSpan.FromMilliseconds(350);
                FindWindow();
            }
            if (gameWindow != IntPtr.Zero && launchWindow != IntPtr.Zero)
            {
                if (OwnerPid(gameWindow) != windowProcess.Id || !IsWindowVisible(gameWindow) ||
                    foregroundWindow() != launchWindow) return;
                if (IsIconic(gameWindow))
                {
                    if (!requestedRestore)
                    {
                        requestedRestore = true;
                        // Restore asynchronously without activating; recheck foreground ownership before handoff.
                        if (!ShowWindowAsync(gameWindow,4)) { CancelHandoff(); ForegroundDenied=true; }
                    }
                    return;
                }
                CancelHandoff();
                ForegroundDenied = !activate(gameWindow);
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);

        private bool GameProcessRunning()
        {
            if (installPrefix == null) return false;
            Process[] all = Process.GetProcesses();
            bool found = false;
            foreach (var p in all)
            {
                using (p)
                    if (!found) found = InstalledProcess(p.Id);
            }
            return found;
        }

        private bool SteamRunning()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam\Apps\" + game.Id))
                {
                    uint running;
                    if (key != null && UInt32.TryParse(Convert.ToString(key.GetValue("Running")), out running) && running != 0)
                        return true;
                }
            }
            catch (Exception ex) { if (!Catalog.Unavailable(ex)) throw; }
            if (timer.Elapsed < nextProcessScan) return false;
            nextProcessScan = timer.Elapsed + TimeSpan.FromSeconds(2);
            try { return GameProcessRunning(); }
            catch (Win32Exception) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        public bool HasEnded()
        {
            if (ended) return true;
            bool visibleProcessRunning = Running(windowProcess);
            if (local != null)
            {
                try
                {
                    if (visibleProcessRunning) return false;
                    if (!local.HasExited && (windowProcess == null || windowProcess.Id == local.Id)) return false;
                    // Once the bootstrap exits, wait only for a live descendant in this installation.
                    if (!localExit.HasValue) localExit = timer.Elapsed;
                    if (timer.Elapsed >= nextChildScan)
                    {
                        pendingChild = HasLiveChild();
                        nextChildScan = timer.Elapsed + TimeSpan.FromSeconds(1);
                    }
                    if (pendingChild)
                    {
                        if (timer.Elapsed - localExit.Value < TimeSpan.FromSeconds(120)) return false;
                        TimedOut = true;
                    }
                }
                catch (Win32Exception) { TimedOut = true; }
                catch (InvalidOperationException) { TimedOut = true; }
            }
            else if (visibleProcessRunning || SteamRunning())
            {
                Started = true;
                lastRunning = timer.Elapsed;
                return false;
            }
            else if (!Started)
            {
                if (timer.Elapsed < TimeSpan.FromSeconds(120)) return false;
                TimedOut = true;
            }
            else if (timer.Elapsed - lastRunning < TimeSpan.FromSeconds(6)) return false;
            Dispose();
            return true;
        }

        public void Dispose()
        {
            ended = true;
            if (windowProcess != null) { windowProcess.Dispose(); windowProcess = null; }
            if (local != null) { local.Dispose(); local = null; }
        }
    }
}
