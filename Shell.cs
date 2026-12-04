using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace AllyHub
{
    internal enum Screen { Home, Library, Favorites, Recent, Apps, Settings, Detail, Vault, VaultAdd }

    internal sealed partial class Shell : Window
    {
        private readonly UserStore store;
        private readonly Func<List<Game>> scanSteam;
        private bool artworkReady;
        private readonly Canvas board = new Canvas { Width = 1280, Height = 720, ClipToBounds = true };
        private readonly Grid stage = new Grid { Width = 1280, Height = 720 };
        private readonly PadReader pad = new PadReader();
        private readonly DispatcherTimer inputTimer = new DispatcherTimer();
        private readonly DispatcherTimer slowTimer = new DispatcherTimer();
        private readonly DispatcherTimer toastTimer = new DispatcherTimer();
        private readonly List<Game> games = new List<Game>();
        private Screen screen = Screen.Home, detailBack = Screen.Library;
        private bool unlocked, scanning, closing, manualDesktop;
        private Game detail, activeGame;
        private string homeId, filter = "全部游戏", query = "", pane = "外观";
        private PinPad pin;
        private TextBlock clock, batteryPercent;
        private FrameworkElement battery, chargeIndicator;
        private Border batteryFill;
        private Border notification;
        private Button first;
        private TextBox searchBox;
        private PlaySession play;
        private bool recorded;

        internal Shell(UserStore data, Func<List<Game>> scanner, bool deferArtwork = false)
        {
            store = data;
            scanSteam = scanner;
            artworkReady = !deferArtwork;
            Title = "Ally Hub";
            Background = Paint("#0D1015");
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            Foreground = Brushes.White;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            WindowState = WindowState.Maximized;
            UseLayoutRounding = true;
            stage.Children.Add(board);
            Content = new Viewbox { Stretch = Stretch.Uniform, Child = stage };
            InitStyle();
            Draw();
            ContentRendered += delegate
            {
                if (artworkReady || closing) return;
                artworkReady = true;
                if (sceneImage != null) UpdateScene(screen == Screen.Detail ? detail : HomeGame());
            };
            Loaded += delegate { Scan(); if (IsActive) inputTimer.Start(); slowTimer.Start(); };
            Deactivated += delegate { inputTimer.Stop(); pad.Poll(false); LockSensitive(); };
            Activated += delegate
            {
                if (play != null) play.CancelHandoff();
                if (IsLoaded) inputTimer.Start();
                if (first != null && Keyboard.FocusedElement == null) first.Focus();
            };
            SystemEvents.PowerModeChanged += PowerChanged;
            SystemEvents.SessionSwitch += SessionChanged;
            Closed += delegate
            {
                closing = true;
                inputTimer.Stop(); slowTimer.Stop(); toastTimer.Stop();
                SystemEvents.PowerModeChanged -= PowerChanged;
                SystemEvents.SessionSwitch -= SessionChanged;
                if (pin != null) pin.ClearSensitive();
                if (play != null) play.Dispose();
            };
            PreviewKeyDown += OnKey;
            inputTimer.Interval = TimeSpan.FromMilliseconds(32);
            inputTimer.Tick += delegate
            {
                var action = pad.Poll(IsActive && WindowState != WindowState.Minimized);
                if (action.HasValue) HandlePad(action.Value);
            };
            slowTimer.Interval = TimeSpan.FromSeconds(1);
            slowTimer.Tick += delegate
            {
                if (clock != null && IsActive) UpdatePowerStatus();
                if (play != null) Guard(PollSession);
            };
            toastTimer.Interval = TimeSpan.FromSeconds(4);
            toastTimer.Tick += delegate { toastTimer.Stop(); ClearToast(); };
        }

        private void PowerChanged(object sender, PowerModeChangedEventArgs e)
        { Dispatcher.BeginInvoke(new Action(LockSensitive)); }

        private void SessionChanged(object sender, SessionSwitchEventArgs e)
        { if (e.Reason == SessionSwitchReason.SessionLock) Dispatcher.BeginInvoke(new Action(LockSensitive)); }

        internal void ShowHomeWindow()
        {
            manualDesktop = false;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
            Show(); Activate();
            if (first != null && pin == null) first.Focus();
        }

        private async void Scan()
        {
            if (scanning) return;
            scanning = true;
            try
            {
                var imported = await Task.Run(scanSteam);
                if (closing) return;
                var merged = MergedCatalog(store, imported, store.LocalPaths());
                games.Clear();
                games.AddRange(merged);
                if (homeId != null)
                {
                    Game visible = RestoreCatalogSelection(store, games, homeId);
                    homeId = visible == null || store.IsHidden(visible.Id) ? null : visible.Id;
                }
                if (detail != null)
                {
                    detail = RestoreCatalogSelection(store, games, detail.Id);
                    if (detail != null && !unlocked && store.IsHidden(detail.Id)) detail = null;
                    if (detail == null)
                    {
                        ClosePin();
                        screen = unlocked ? Screen.Vault : Screen.Library;
                    }
                }
            }
            catch
            {
                if (!closing)
                {
                    games.Clear(); detail = null; homeId = null; ClosePin();
                    if (screen == Screen.Detail) screen = unlocked ? Screen.Vault : Screen.Library;
                    Toast("无法读取游戏库，请检查磁盘连接后刷新。");
                }
            }
            finally
            {
                scanning = false;
                if (!closing && pin == null) Draw();
            }
        }

        private IEnumerable<Game> PublicGames()
        { return games.Where(g => !store.IsHidden(g.Id)); }

        private void Go(Screen next)
        {
            bool privatePage = next == Screen.Vault || next == Screen.VaultAdd;
            if (privatePage && !unlocked) { RequestVault(); return; }
            if (!privatePage) unlocked = false;
            ClosePin();
            screen = next; detail = null; query = ""; filter = "全部游戏";
            Draw();
        }

        private void Inspect(Game game)
        {
            if (game == null || (store.IsHidden(game.Id) && !unlocked)) return;
            detailBack = screen;
            if (!store.IsHidden(game.Id)) homeId = game.Id;
            detail = game; screen = Screen.Detail; Draw();
        }

        private void Back()
        {
            if (pin != null) { ClosePin(); return; }
            if (screen == Screen.Detail)
            {
                bool wasPrivate = unlocked;
                screen = wasPrivate ? Screen.Vault : detailBack;
                detail = null; Draw(); return;
            }
            if (screen == Screen.VaultAdd) { Go(Screen.Vault); return; }
            if (screen == Screen.Vault) { pane = "隐私"; Go(Screen.Settings); return; }
            if (screen != Screen.Home) Go(Screen.Home);
        }

        private void Desktop()
        {
            if (play != null) play.CancelHandoff();
            Go(Screen.Home); manualDesktop = true;
            WindowState = WindowState.Minimized;
        }

        private void LockSensitive()
        {
            if (closing) return;
            bool wasPrivate = unlocked;
            if (pin != null) ClosePin();
            if (!wasPrivate) return;
            unlocked = false; detail = null; pane = "隐私"; Go(Screen.Settings);
        }

        private void RequestVault()
        {
            ShowPin(!store.HasPin, delegate { unlocked = true; Go(Screen.Vault); });
        }

        private void ShowPin(bool create, Action success)
        {
            ClearToast(); board.IsEnabled = false;
            pin = new PinPad(store, create, delegate { ClosePin(); Guard(success); }, ClosePin);
            stage.Children.Add(pin); pin.FocusFirst();
        }

        private void ClosePin()
        {
            if (pin == null) return;
            var old = pin; pin = null; old.ClearSensitive(); stage.Children.Remove(old);
            board.IsEnabled = true;
            if (first != null) first.Focus();
        }

        private void AddGameToVault(Game game)
        {
            if (!unlocked || screen != Screen.VaultAdd || !games.Contains(game) || store.IsHidden(game.Id)) return;
            store.Hide(game.Id);
            if (homeId == game.Id) homeId = null;
            Go(Screen.Vault);
            Toast("已移入隐藏游戏库。");
        }

        private void AddLocalGame()
        {
            if (scanning) { Toast("正在读取游戏库，请稍后再试。"); return; }
            var dialog = new OpenFileDialog { Filter = "Windows 程序 (*.exe)|*.exe", Title = "选择游戏主程序" };
            if (dialog.ShowDialog(this) != true) return;
            var g = Catalog.Local(dialog.FileName);
            if (g == null) { Toast("请选择有效的本地游戏 EXE。"); return; }
            store.AddLocal(dialog.FileName);
            var merged = MergedCatalog(store, games, store.LocalPaths());
            games.Clear(); games.AddRange(merged);
            string selected = store.CanonicalId(g.Id);
            if (store.IsHidden(selected)) { Draw(); Toast("导入检查完成。"); return; }
            var item = games.Find(x => store.CanonicalId(x.Id) == selected);
            if (item == null) { Draw(); Toast("导入检查完成。"); return; }
            homeId = item.Id; Go(Screen.Home); Toast("游戏已加入游戏库。");
        }

        private void LaunchGame(Game game)
        {
            if (game == null || (store.IsHidden(game.Id) && !unlocked)) return;
            if (play != null) { Toast("正在跟踪已启动的游戏。"); return; }
            bool hidden = store.IsHidden(game.Id);
            if (hidden) { unlocked = false; homeId = null; Go(Screen.Home); }
            else homeId = game.Id;
            try
            {
                IntPtr owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (PlaySession.GetForegroundWindow() != owner) owner = IntPtr.Zero;
                play = Catalog.Launch(game); activeGame = game; recorded = false; manualDesktop = false;
                play.BeginHandoff(owner);
                Toast("已发送启动请求。");
                PollSession();
            }
            catch
            {
                DropSession(); Toast("启动失败，请检查游戏或 Steam 是否可用。");
            }
        }

        private void DropSession()
        {
            if (play != null) play.Dispose();
            play = null; activeGame = null; recorded = false;
        }

        private void PollSession()
        {
            if (play == null) return;
            play.ObserveWindow();
            if (play.ForegroundDenied && IsActive) Toast("游戏窗口已打开，可在任务视图中切换。");
            bool ended = play.HasEnded();
            if (play.Started && !recorded)
            { recorded = true; store.MarkPlayed(activeGame.Id); }
            if (!ended) return;
            bool timeout = play.TimedOut;
            string playedId = activeGame.Id;
            DropSession();
            if (timeout) { if (IsActive) Toast("未确认游戏进程，请检查启动器。"); return; }
            if (!manualDesktop)
            {
                homeId = store.IsHidden(playedId) ? null : playedId;
                Go(Screen.Home);
                // Removing the game window normally uncovers the Hub beneath it. Respect an intervening Alt+Tab.
                IntPtr owner = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                if (owner != IntPtr.Zero && PlaySession.GetForegroundWindow() == owner) ShowHomeWindow();
            }
        }

        private void Guard(Action action)
        {
            try { action(); }
            catch (Exception ex) { Toast("操作未完成。" + (unlocked ? "" : ex.Message)); }
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (pin != null && pin.HandleKey(e.Key)) { e.Handled = true; return; }
            if (e.Key == Key.Escape || (e.Key == Key.Back && !(Keyboard.FocusedElement is TextBox)))
            { Back(); e.Handled = true; return; }
            if (Keyboard.FocusedElement is TextBox) return;
            if (e.Key == Key.Apps && pin == null) { HandlePad(PadAction.Menu); e.Handled = true; }
        }

        private void HandlePad(PadAction a)
        {
            if (a == PadAction.Back) { Back(); return; }
            if (a == PadAction.Accept)
            {
                var button = Keyboard.FocusedElement as Button;
                if (button != null && button.IsEnabled) button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else if (searchBox != null && searchBox.IsKeyboardFocused) ApplySearch();
                return;
            }
            if (a == PadAction.PreviousTab || a == PadAction.NextTab)
            {
                if (pin != null) return;
                int current = Array.IndexOf(TabPages, screen);
                Go(TabPages[(Math.Max(0,current) + (a == PadAction.NextTab ? 1 : TabPages.Length-1)) % TabPages.Length]);
                return;
            }
            if (a == PadAction.Menu)
            {
                if (pin != null || screen == Screen.VaultAdd) return;
                var b = Keyboard.FocusedElement as Button;
                if (b != null && b.Tag is Game && screen != Screen.Detail) Inspect((Game)b.Tag);
                else if (screen != Screen.Detail) Go(Screen.Settings);
                return;
            }
            FocusNavigationDirection d;
            switch (a)
            {
                case PadAction.Up: d = FocusNavigationDirection.Up; break;
                case PadAction.Down: d = FocusNavigationDirection.Down; break;
                case PadAction.Left: d = FocusNavigationDirection.Left; break;
                case PadAction.Right: d = FocusNavigationDirection.Right; break;
                default: return;
            }
            UIElement currentElement = Keyboard.FocusedElement as UIElement;
            if (MoveCollectionFocus(currentElement as Button, d)) return;
            if (currentElement != null) currentElement.MoveFocus(new TraversalRequest(d));
            else if (pin != null) pin.FocusFirst();
            else if (first != null) first.Focus();
        }
    }
}
