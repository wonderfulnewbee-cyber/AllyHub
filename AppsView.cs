using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private List<WindowsApp> windowsApps;
        private bool appsLoading, appsReadFailed;
        private string selectedApp;
        private static readonly SemaphoreSlim IconWorkers = new SemaphoreSlim(3);

        private static void PostToUi(Dispatcher dispatcher, Action action)
        {
            if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(action);
        }

        private async void ReadWindowsApps()
        {
            if (appsLoading) return;
            appsLoading = true;
            appsReadFailed = false;
            List<WindowsApp> entries;
            try { entries = await Task.Run(() => WindowsApps.Scan()).ConfigureAwait(false); }
            catch { entries = null; }
            PostToUi(Dispatcher, delegate
            {
                if (closing) return;
                appsLoading = false;
                appsReadFailed = entries == null;
                if (entries != null) windowsApps = entries;
                if (screen != Screen.Apps || pin != null) return;
                bool editing = searchBox != null && searchBox.IsKeyboardFocused;
                string draft = searchBox == null ? query : searchBox.Text;
                Draw();
                if (searchBox == null) return;
                searchBox.Text = draft;
                if (editing)
                {
                    var field = searchBox;
                    Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate
                    {
                        if (screen == Screen.Apps && IsActive && searchBox == field)
                        { field.Focus(); field.CaretIndex = field.Text.Length; }
                    }));
                }
            });
        }

        private List<WindowsApp> PublicApps()
        {
            var source = windowsApps ?? new List<WindowsApp>();
            var hidden = games.Where(g => store.IsHidden(g.Id)).ToList();
            var names = new HashSet<string>(hidden.Select(g => g.Name).Where(n => !String.IsNullOrWhiteSpace(n)),
                                            StringComparer.OrdinalIgnoreCase);
            foreach (string path in store.LocalPaths())
                if (store.IsHidden("local:" + path.ToUpperInvariant()))
                    names.Add(Path.GetFileNameWithoutExtension(path));
            var result = new List<WindowsApp>();
            foreach (var app in source)
            {
                if (String.IsNullOrWhiteSpace(app.Name)) continue;
                if (query.Length > 0 && app.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                if (!String.IsNullOrWhiteSpace(app.TargetPath) && store.IsHidden("local:" + app.TargetPath.ToUpperInvariant())) continue;
                if (names.Any(name => app.Name.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0)) continue;
                if (!String.IsNullOrWhiteSpace(app.Arguments) && hidden.Any(g =>
                    (!String.IsNullOrEmpty(g.Executable) && app.Arguments.IndexOf(g.Executable, StringComparison.OrdinalIgnoreCase) >= 0) ||
                    (!String.IsNullOrEmpty(g.InstallDir) && g.IsSteam && app.Arguments.IndexOf(g.InstallDir, StringComparison.OrdinalIgnoreCase) >= 0))) continue;
                result.Add(app);
            }
            return result;
        }

        private static FrameworkElement AppIcon(WindowsApp app, double size)
        {
            var box = new Grid { Width = size, Height = size };
            var fallback = new TextBlock { Text = "\uE71D", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = size * 0.64, Foreground = Paint("#B7BFC7"), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center };
            var picture = new Image { Stretch = Stretch.Uniform };
            box.Children.Add(fallback); box.Children.Add(picture);
            SetAppIcon(app, picture, fallback);
            return box;
        }

        private static async void SetAppIcon(WindowsApp app, Image picture, TextBlock fallback)
        {
            // Icons come from the Shell, so limit concurrent extraction during long scroll gestures.
            await IconWorkers.WaitAsync().ConfigureAwait(false);
            BitmapSource source;
            try { source = await Task.Run(() => WindowsApps.Icon(app)).ConfigureAwait(false); }
            catch { source = null; }
            finally { IconWorkers.Release(); }
            if (source == null) return;
            PostToUi(picture.Dispatcher, delegate
            {
                picture.Source = source; fallback.Visibility = Visibility.Hidden;
            });
        }

        private void DrawApps()
        {
            Put(board, Label("Windows 应用", 40, true), 51, 98, 545, 67);
            DrawSearch(true);
            var refresh = LibraryAction("Apps.Refresh", appsLoading ? "正在刷新…" : "刷新", delegate
            {
                ReadWindowsApps(); Draw();
            }, 748, 104, 108, 47);
            refresh.IsEnabled = !appsLoading;
            Divider(51, 181, 1180, 1);
            if (windowsApps == null && !appsReadFailed && !appsLoading) ReadWindowsApps();
            if (scanning || windowsApps == null)
            {
                string message = appsReadFailed ? "无法读取应用列表，请刷新重试" : "正在读取本机应用…";
                Put(board, Label(message, 21, false, "#C2C7CD"), 58, 245, 900, 55);
                first = refresh.IsEnabled ? refresh : null;
                return;
            }

            var apps = PublicApps();
            if (apps.Count == 0)
            {
                Put(board, Label(query.Length > 0 ? "没有找到匹配的应用" : "没有发现可打开的应用", 24, true), 58, 245, 950, 55);
                first = query.Length == 0 ? refresh : LibraryAction("Apps.ClearSearch", "清除搜索", delegate { query = ""; Draw(); },
                                                                    58, 325, 150, 48, true);
                return;
            }

            Divider(526, 207, 1, 428);
            var largeIcon = new Grid();
            Put(board, largeIcon, 62, 223, 105, 105);
            var info = new StackPanel();
            var title = Label("", 34, true);
            title.TextWrapping = TextWrapping.Wrap;
            title.MaxHeight = 85;
            info.Children.Add(title);
            var kind = Label("", 17, false, "#B8BFC7");
            kind.Margin = new Thickness(0, 5, 0, 0);
            info.Children.Add(kind);
            var launch = ActionButton("打开应用", delegate { OpenWindowsApp(selectedApp); }, true);
            AutomationProperties.SetAutomationId(launch, "Apps.Open");
            launch.Width = 159; launch.Height = 50; launch.Margin = new Thickness(0, 23, 0, 0);
            launch.HorizontalAlignment = HorizontalAlignment.Left;
            info.Children.Add(launch);
            var hint = Label("在 Windows 窗口中打开", 15, false, "#ACB6C2");
            hint.Margin = new Thickness(0, 12, 0, 0);
            info.Children.Add(hint);
            Put(board, info, 62, 347, 438, 282);

            int initial = Math.Max(0, apps.FindIndex(a => a.Id == selectedApp));
            selectedApp = apps[initial].Id;
            Button highlighted = null;
            Action<Button, WindowsApp> select = delegate(Button button, WindowsApp app)
            {
                if (highlighted != null && !ReferenceEquals(highlighted, button))
                {
                    highlighted.Background = Brushes.Transparent;
                    highlighted.BorderBrush = Brushes.Transparent;
                }
                highlighted = button;
                button.Background = Paint("#34383E");
                button.BorderBrush = Paint("#8398A9");
                if (selectedApp == app.Id && largeIcon.Children.Count > 0) return;
                selectedApp = app.Id;
                title.Text = app.Name; title.ToolTip = app.Name;
                kind.Text = app.Packaged ? "Windows 应用" : "桌面应用";
                largeIcon.Children.Clear(); largeIcon.Children.Add(AppIcon(app, 99));
            };
            var shelf = new ScrollShelf(apps.Count, 1, 645, 70, 0, 5, 442, delegate(int index)
            {
                var app = apps[index];
                var row = QuietAction(app.Name, delegate { OpenWindowsApp(app.Id); });
                AutomationProperties.SetAutomationId(row, "Apps.Item." + index);
                var face = new DockPanel { Margin = new Thickness(10, 0, 10, 0) };
                var icon = AppIcon(app, 40);
                FocusLens(row, icon, 1.12);
                DockPanel.SetDock(icon, Dock.Left); face.Children.Add(icon);
                var source = Label(app.Packaged ? "Windows 应用" : "桌面应用", 14, false, "#B9C1CB");
                DockPanel.SetDock(source, Dock.Right); face.Children.Add(source);
                var caption = Label(app.Name, 18, true); caption.Margin = new Thickness(16, 0, 14, 0);
                face.Children.Add(caption);
                row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                row.Content = new Border { BorderBrush = Paint("#2B9BA1A9"), BorderThickness = new Thickness(0, 0, 0, 1),
                    Padding = new Thickness(0, 6, 0, 6), Child = face };
                row.GotKeyboardFocus += delegate { select(row, app); };
                row.MouseEnter += delegate { select(row, app); };
                if (app.Id == selectedApp) select(row, app);
                return row;
            });
            AutomationProperties.SetAutomationId(shelf, "Apps.Scroll");
            Put(board, shelf, 558, 202, 673, 442);
            first = shelf.SelectIndex(initial);
        }

        private void OpenWindowsApp(string id)
        {
            if (screen != Screen.Apps || pin != null || scanning) return;
            var entry = PublicApps().Find(a => a.Id == id);
            if (entry == null) { Draw(); return; }
            WindowsApps.Launch(entry);
        }
    }
}
