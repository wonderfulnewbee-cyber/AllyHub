using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("1.0.0")]
[assembly: System.Reflection.AssemblyProduct("Ally Hub")]
namespace AllyHub
{
    internal static class Program
    {
        [STAThread]
        private static int Main()
        {
            bool primary;
            using (var mutex = new Mutex(true, @"Local\AllyHub-Desktop-v1", out primary))
            using (var restore = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\AllyHub-Show-v1"))
            {
                if (!primary) { restore.Set(); return 0; }
                try
                {
                    var app = new Application();
                    string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AllyHub");
                    var window = new Shell(new UserStore(folder), Catalog.ScanSteam, true);
                    var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                    timer.Tick += delegate { if (restore.WaitOne(0)) window.ShowHomeWindow(); };
                    timer.Start();
                    return app.Run(window);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("启动失败。请检查用户数据和运行环境。\n" + ex.Message,
                                    "Ally Hub", MessageBoxButton.OK, MessageBoxImage.Error);
                    return 1;
                }
            }
        }
    }
}
