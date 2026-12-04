#if ALLYHUB_WINDOW_CHECK
using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace AllyHub
{
    internal static class GameWindowChecks
    {
        private sealed class FixtureWindow : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        private static Process StartFixture(string exe)
        {
            // This executable is compiled and copied by this test in its private temporary directory.
            return Process.Start(new ProcessStartInfo(exe) {
                WorkingDirectory = Path.GetDirectoryName(exe),
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }

        private static void WaitUntil(Func<bool> check, int seconds, string reason)
        {
            var elapsed = Stopwatch.StartNew();
            while (elapsed.Elapsed.TotalSeconds < seconds)
            {
                Application.DoEvents();
                if (check()) return;
                Thread.Sleep(25);
            }
            throw new Exception(reason);
        }

        private static void RunFixture(string exe)
        {
            if (Path.GetFileName(exe) == "bootstrap.exe")
            {
                using (Process child = StartFixture(Path.Combine(Path.GetDirectoryName(exe),"child.exe"))) { }
                return;
            }
            WaitUntil(() => File.Exists(exe + ".show"), 12, "fixture window never requested");
            using (var form = new FixtureWindow {
                Text = "Ally Hub QA child", StartPosition = FormStartPosition.Manual,
                Location = new System.Drawing.Point(SystemInformation.VirtualScreen.Right + 32, SystemInformation.VirtualScreen.Bottom + 32)
            })
            using (var timer = new System.Windows.Forms.Timer { Interval=80 })
            {
                if (Path.GetFileName(exe) == "minimized.exe") form.WindowState = FormWindowState.Minimized;
                var life = Stopwatch.StartNew();
                timer.Tick += delegate {
                    if (File.Exists(exe + ".close") || life.Elapsed.TotalSeconds > 20) form.Close();
                };
                form.Shown += delegate { File.WriteAllText(exe + ".hwnd", form.Handle.ToInt64().ToString()); timer.Start(); };
                Application.Run(form);
            }
        }

        private static void CheckCase(string testExe, string folder, IntPtr hub, IntPtr other, string mode)
        {
            string dir = Directory.CreateDirectory(Path.Combine(folder,mode)).FullName;
            bool bootstrap = mode == "bootstrap", switched = mode == "switch", steam = mode == "steam";
            string exe = Path.Combine(dir,mode + ".exe");
            File.Copy(testExe,exe);
            string target = bootstrap ? Path.Combine(dir,"child.exe") : exe;
            if (bootstrap) File.Copy(testExe,target);
            IntPtr simulated = hub;
            Func<IntPtr> foreground = () => simulated;
            // Exercise the real process and window observer, with an isolated foreground decision.
            Process fixture = StartFixture(exe);
            PlaySession session = steam
                ? new PlaySession(new Game { Id="4294967101", IsSteam=true, InstallDir=dir },null)
                : new PlaySession(Catalog.Local(exe),fixture);
            try
            {
                session.BeginHandoff(hub);
                int deniedRequests = 0;
                Action observe = delegate {
                    if (mode == "denied") session.ObserveWindow(foreground,delegate { deniedRequests++; return false; });
                    else session.ObserveWindow(foreground,delegate(IntPtr requested) { simulated=requested; return true; });
                };
                if (switched)
                {
                    simulated = other;
                }
                var delay = Stopwatch.StartNew();
                WaitUntil(delegate {
                    observe();
                    if (session.HasEnded()) throw new Exception("lost pending launch: " + mode);
                    return delay.ElapsedMilliseconds >= 500;
                },3,"delay");
                File.WriteAllBytes(target + ".show",new byte[0]);
                WaitUntil(() => File.Exists(target + ".hwnd"),5,"no game window: " + mode);
                var hwnd = new IntPtr(Int64.Parse(File.ReadAllText(target + ".hwnd")));
                WaitUntil(delegate {
                    observe();
                    if (session.HasEnded()) throw new Exception("lost game window: " + mode);
                    if (mode == "denied") return session.ForegroundDenied;
                    return foreground() == (switched ? other : hwnd);
                },5,"foreground did not match the requested owner: " + mode);
                if (switched)
                {
                    simulated = hub;
                    var hold = Stopwatch.StartNew();
                    WaitUntil(delegate {
                        observe();
                        if (foreground() != hub) throw new Exception("foreground was stolen after switching back");
                        return hold.ElapsedMilliseconds >= 700;
                    },3,"alternate foreground observation");
                }
                File.WriteAllBytes(target + ".close",new byte[0]);
                WaitUntil(delegate { observe(); return session.HasEnded(); },13,"game exit not detected: " + mode);
                if (mode == "denied" && deniedRequests != 1) throw new Exception("repeated activation after a refusal");
                Console.WriteLine("PASS " + mode + " game-window and session check");
            }
            finally
            {
                session.Dispose(); File.WriteAllBytes(target + ".show",new byte[0]); File.WriteAllBytes(target + ".close",new byte[0]);
                if (steam) { fixture.WaitForExit(3000); fixture.Dispose(); }
            }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (args.Length == 0) { RunFixture(exe); return 0; }
                using (var hub = new Form { Text="Ally Hub QA launcher" })
                using (var other = new Form { Text="Ally Hub QA other app" })
                {
                    Console.WriteLine("Testing real HWND/PID discovery with simulated foreground arbitration.");
                    foreach (string mode in new[] {"direct","bootstrap","minimized","switch","steam","denied"})
                        CheckCase(exe,args[0],hub.Handle,other.Handle,mode);
                }
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
#endif
