using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace AllyHub
{
    internal sealed class WindowsApp
    {
        public string Id, Name, ShortcutPath, TargetPath, Arguments, AppUserModelId;
        public bool Packaged { get { return !String.IsNullOrEmpty(AppUserModelId); } }
        internal DateTime ShortcutStamp;
        internal BitmapSource CachedIcon;
        internal bool IconChecked;
    }

    internal static class WindowsApps
    {
        private const string AppsFolder = @"shell:AppsFolder";

        public static List<WindowsApp> Scan()
        {
            var found = new List<WindowsApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var wsh = CreateCom("WScript.Shell");
            try
            {
                if (wsh != null)
                {
                    foreach (var folder in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms })
                    {
                        foreach (string path in Shortcuts(Environment.GetFolderPath(folder)))
                        {
                            WindowsApp app = ReadShortcut(wsh, path);
                            if (app != null && seen.Add(app.TargetPath + "\n" + app.Arguments))
                                found.Add(app);
                        }
                    }
                }
            }
            finally { Release(wsh); }

            ReadPackagedApps(found);
            return found.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                        .ThenBy(a => a.Id, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static IEnumerable<string> Shortcuts(string root)
        {
            if (!Directory.Exists(root)) yield break;
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string folder = pending.Pop();
                string[] files;
                try
                {
                    files = Directory.GetFiles(folder, "*.lnk");
                    foreach (var sub in new DirectoryInfo(folder).GetDirectories())
                        if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) pending.Push(sub.FullName);
                }
                catch (Exception ex) { if (!Unavailable(ex)) throw; continue; }
                foreach (string file in files) yield return file;
            }
        }

        private static object CreateCom(string progId)
        {
            Type type = Type.GetTypeFromProgID(progId);
            if (type == null) return null;
            try { return Activator.CreateInstance(type); }
            catch (COMException) { return null; }
        }

        private static bool Unavailable(Exception ex)
        {
            return ex is COMException || ex is IOException || ex is UnauthorizedAccessException ||
                   ex is SecurityException || ex is ArgumentException || ex is NotSupportedException ||
                   ex is Win32Exception;
        }

        private static void Release(object value)
        {
            if (value != null && Marshal.IsComObject(value)) Marshal.ReleaseComObject(value);
        }

        private static WindowsApp ReadShortcut(object wsh, string path)
        {
            dynamic link = null;
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists) return null;
                var stamp = info.LastWriteTimeUtc;
                string name = Path.GetFileNameWithoutExtension(path);
                link = ((dynamic)wsh).CreateShortcut(path);
                string target = Environment.ExpandEnvironmentVariables((string)link.TargetPath ?? "");
                if (!String.Equals(Path.GetExtension(target), ".exe", StringComparison.OrdinalIgnoreCase) ||
                    !Path.IsPathRooted(target) || target.StartsWith(@"\\", StringComparison.Ordinal) || !File.Exists(target)) return null;
                target = Path.GetFullPath(target);
                string args = ((string)link.Arguments ?? "").Trim();
                if (Omit(name, target, args)) return null;
                return new WindowsApp {
                    Id = "link:" + info.FullName, Name = name, TargetPath = target, Arguments = args,
                    ShortcutPath = info.FullName, ShortcutStamp = stamp
                };
            }
            catch (Exception ex) { if (!Unavailable(ex)) throw; return null; }
            finally { Release((object)link); }
        }

        private static bool Omit(string name, string target, string args)
        {
            string exe = Path.GetFileNameWithoutExtension(target);
            if (String.IsNullOrWhiteSpace(name) || name.StartsWith("卸载", StringComparison.Ordinal) ||
                name.StartsWith("uninstall", StringComparison.OrdinalIgnoreCase) ||
                exe.StartsWith("unins", StringComparison.OrdinalIgnoreCase) ||
                exe.Equals("AllyHub", StringComparison.OrdinalIgnoreCase)) return true;
            if (target.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                args.IndexOf("steam://", StringComparison.OrdinalIgnoreCase) >= 0 ||
                args.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0 ||
                args.IndexOf("-applaunch", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        private static void ReadPackagedApps(List<WindowsApp> found)
        {
            dynamic shell = CreateCom("Shell.Application"), folder = null, items = null;
            try
            {
                if (shell == null) return;
                folder = shell.NameSpace(AppsFolder);
                if (folder == null) return;
                items = folder.Items();
                int count = items.Count;
                for (int i = 0; i < count; i++)
                {
                    dynamic item = null;
                    try
                    {
                        item = items.Item(i);
                        string id = (string)item.Path, name = (string)item.Name;
                        // Desktop AppsFolder entries duplicate Start menu shortcuts and lack their target metadata.
                        if (String.IsNullOrWhiteSpace(id) || id.IndexOf('!') <= 0 ||
                            id.IndexOfAny(new [] { '\\', '/', ':' }) >= 0 || String.IsNullOrWhiteSpace(name)) continue;
                        found.Add(new WindowsApp { Id = "app:" + id, Name = name, AppUserModelId = id });
                    }
                    catch (Exception ex) { if (!Unavailable(ex)) throw; }
                    finally { Release((object)item); }
                }
            }
            catch (Exception ex) { if (!Unavailable(ex)) throw; }
            finally { Release((object)items); Release((object)folder); Release((object)shell); }
        }

        public static BitmapSource Icon(WindowsApp app)
        {
            if (app == null) return null;
            lock (app)
            {
                if (app.IconChecked) return app.CachedIcon;
                app.IconChecked = true;
                try
                {
                    app.CachedIcon = ShellIcon(app.Packaged ? AppsFolder + "\\" + app.AppUserModelId : app.ShortcutPath);
                }
                catch (Exception ex) { if (!Unavailable(ex)) throw; }
                return app.CachedIcon;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IconSize { public int Width, Height; }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(IconSize size, uint options, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr obj);

        private static BitmapSource ShellIcon(string path)
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            IShellItemImageFactory item = null;
            IntPtr bitmap = IntPtr.Zero;
            try
            {
                if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out item) < 0 || item == null) return null;
                // SIIGBF_ICONONLY requests the Windows app icon, without thumbnailing documents.
                if (item.GetImage(new IconSize { Width = 96, Height = 96 }, 4, out bitmap) < 0 || bitmap == IntPtr.Zero) return null;
                var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally { if (bitmap != IntPtr.Zero) DeleteObject(bitmap); Release(item); }
        }

        public static void Launch(WindowsApp app)
        {
            if (app == null) throw new ArgumentNullException("app");
            if (!app.Packaged)
            {
                var info = new FileInfo(app.ShortcutPath);
                if (!info.Exists || info.LastWriteTimeUtc != app.ShortcutStamp || !File.Exists(app.TargetPath))
                    throw new IOException("应用快捷方式已更改，请刷新应用列表。");
                using (Process.Start(new ProcessStartInfo(info.FullName) { UseShellExecute = true })) { }
                return;
            }
            dynamic shell = CreateCom("Shell.Application"), folder = null, item = null;
            try
            {
                if (shell != null) folder = shell.NameSpace(AppsFolder);
                if (folder != null) item = folder.ParseName(app.AppUserModelId);
                if (item == null) throw new FileNotFoundException("此应用已无法启动，请刷新应用列表。");
                item.InvokeVerb();
            }
            finally { Release((object)item); Release((object)folder); Release((object)shell); }
        }
    }
}
