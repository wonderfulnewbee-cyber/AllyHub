#if ALLYHUB_UI_SMOKE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32;

namespace AllyHub
{
    internal static class UiSmoke
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length != 2) { Console.Error.WriteLine("Use ui-check.ps1 to compile the inert game fixture and run."); return 2; }
            string profile = Path.Combine(Path.GetTempPath(), "AllyHubUiSmoke-" + Guid.NewGuid().ToString("N"));
            Shell window = null;
            try
            {
                new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                // No desktop window, installed Steam game or real user profile participates.
                window = new Shell(new UserStore(profile), () => new List<Game>());
                window.CheckUi(Path.GetFullPath(args[0]), profile);
                window.CheckGameProcesses(profile, args[1]);
                Console.WriteLine("PASS native WPF navigation, PIN, public filtering, session relock and desktop return.");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                if (window != null) window.Close();
                if (Directory.Exists(profile)) Directory.Delete(profile, true);
            }
        }
    }

    internal sealed partial class Shell
    {
        // Intercept only OS presentation in this test build. ShowHomeWindow and its selection logic still execute.
        private int showRequests, activationRequests;
        public new void Show() { showRequests++; }
        public new bool Activate() { activationRequests++; return false; }

        private static void Expect(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException("UI smoke check failed: " + label);
        }

        private void LayoutForCheck()
        {
            stage.Measure(new Size(1280, 720));
            stage.Arrange(new Rect(0, 0, 1280, 720));
            stage.UpdateLayout();
        }

        private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var node in Visuals(VisualTreeHelper.GetChild(root, i)))
                    yield return node;
        }

        private string PresentedText(FrameworkElement root)
        {
            LayoutForCheck();
            var words = new List<string>();
            foreach (var node in Visuals(root))
            {
                words.Add(AutomationProperties.GetName(node));
                words.Add(AutomationProperties.GetHelpText(node));
                var block = node as TextBlock;
                if (block != null) words.Add(block.Text);
                var field = node as TextBox;
                if (field != null) words.Add(field.Text);
                var element = node as FrameworkElement;
                if (element != null) words.Add(element.ToolTip as string);
                var content = node as ContentControl;
                if (content != null) words.Add(content.Content as string);
            }
            return String.Join("\n", words.Where(s => !String.IsNullOrEmpty(s)));
        }

        private void NoPrivateGame(Game secret)
        {
            string words = PresentedText(stage);
            Expect(!words.Contains(secret.Name) && !words.Contains(secret.Id), "private metadata visible on " + screen);
            Expect(!Visuals(stage).OfType<Button>().Any(b => b.Tag == secret), "private game actionable on " + screen);
        }

        private void ClickNamed(FrameworkElement root, string name)
        {
            LayoutForCheck();
            var button = Visuals(root).OfType<Button>().FirstOrDefault(b =>
                b.IsEnabled && String.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));
            Expect(button != null, "button missing: " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        }

        private void EnterPinForCheck(string digits)
        {
            foreach (char digit in digits)
            {
                Expect(pin != null, "PIN overlay closed too early");
                Expect(pin.HandleKey((Key)((int)Key.NumPad0 + digit - '0')), "number key ignored");
            }
        }

        private void OpenPrivateGame(Game secret)
        {
            Go(Screen.Vault);
            Expect(pin != null && !board.IsEnabled && !unlocked, "vault did not gate access");
            foreach (char digit in "503824") ClickNamed(pin, digit.ToString());
            Expect(unlocked && screen == Screen.Vault && board.IsEnabled && pin == null, "vault did not open");
            Expect(PresentedText(board).Contains(secret.Name), "vault omitted hidden title");
            ClickNamed(board, secret.Name);
            Expect(screen == Screen.Detail && detail == secret && PresentedText(board).Contains(secret.Name),
                "hidden game detail inaccessible after authentication");
        }

        private void SavePreview(string directory, string name)
        {
            LayoutForCheck();
            var bitmap = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(stage);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            Directory.CreateDirectory(directory);
            string output = Path.Combine(directory, name + ".png");
            using (var stream = File.Create(output)) encoder.Save(stream);
            Console.WriteLine("Rendered 1280 x 720 fixture preview: " + output);
        }

        private void CheckHomeAction(Game game, string name)
        {
            LayoutForCheck();
            CheckRemovedControls();
            Expect(first != null && first.Tag == game && AutomationProperties.GetName(first) == name &&
                AutomationProperties.GetAutomationId(first) == "Home.Play" &&
                Visuals(first).OfType<System.Windows.Shapes.Path>().Any(path => path.Data != null && path.ActualWidth > 0),
                "incorrect primary home action or missing icon: " + name);
            Expect(!PresentedText(stage).Contains("桌面") &&
                !Visuals(stage).Any(e => AutomationProperties.GetAutomationId(e) == "Home.Desktop"),
                "home still presents a desktop action or hint");
            var primary = first;
            HandlePad(PadAction.Back);
            Expect(screen == Screen.Home && HomeGame() == game && first == primary && !manualDesktop &&
                WindowState != WindowState.Minimized, "B on home changed the page, selection or window");
        }

        private void CheckRemovedControls()
        {
            string words = PresentedText(stage);
            foreach (string removed in new[] { "奥创", "Armoury", "运行模式", "档位", "静音", "性能", "增强", "待接入" })
                Expect(words.IndexOf(removed, StringComparison.OrdinalIgnoreCase) < 0,
                    screen + " still presents a removed device control: " + removed);
            Expect(!Visuals(stage).Any(e => AutomationProperties.GetAutomationId(e) == "Home.Modes"),
                "removed controls still occupy the home shelf");
        }

        private void FocusHomeTile(Game game)
        {
            LayoutForCheck();
            var tile = Visuals(board).OfType<Button>().Single(b => b != first && b.Tag == game);
            tile.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, null, tile) {
                RoutedEvent = Keyboard.GotKeyboardFocusEvent
            });
            Expect(HomeGame() == game && first.Tag == game && sceneImage.Source == Art.Hero(game, true),
                "focusing a shelf tile did not select its game, artwork and launch action");
        }

        internal void CheckUi(string output, string directory)
        {
            CheckContinuousCollection(directory);
            windowsApps = new List<WindowsApp>();
            // Fabricated fixtures for this test only. No installed game or executable is required.
            Go(Screen.Home);
            CheckHomeAction(null, "添加本地游戏");
            SavePreview(output, "home-empty");
            string[] titles = { "烬海行纪", "山脊拉力", "远星航线", "潮界", "林深", "沙原" };
            Color[] colors = { Colors.IndianRed, Colors.SteelBlue, Colors.DarkCyan,
                Colors.DarkSlateBlue, Colors.SeaGreen, Colors.DarkGoldenrod };
            for (int i = 0; i < titles.Length; i++)
            {
                string cover = SolidFixtureArt(directory, "cover-" + i + ".png", colors[i]);
                games.Add(new Game { Id = "fixture-game-" + i, Name = titles[i], IsSteam = i % 2 == 0,
                    CoverPath = cover, HeroPath = cover });
            }
            Game standard = games[0];
            Game secret = new Game { Id = "fixture-private-849", Name = "隐匿样例霜弦", IsSteam = true };
            games.Add(secret);
            foreach (Game g in games.AsEnumerable().Reverse()) store.MarkPlayed(g.Id);
            store.MarkPlayed(secret.Id); // A hidden most-recent title must never become the public hero.
            store.ToggleFavorite(standard.Id);
            store.ToggleFavorite(secret.Id);
            Go(Screen.Library);

            ClickNamed(board, secret.Name);
            Expect(detail == secret && homeId == secret.Id, "selected candidate did not become current");
            Expect(!PresentedText(board).Contains("隐藏游戏"), "public detail still offers a private action");
            Go(Screen.Settings);
            ClickNamed(board, "隐私");
            ClickNamed(board, "设置密码并打开");
            Expect(pin != null && !board.IsEnabled, "first vault access skipped enrollment");
            EnterPinForCheck("503");
            pin.HandleKey(Key.Escape);
            Expect(pin == null && board.IsEnabled && !store.HasPin && !store.IsHidden(secret.Id), "enrollment cancel changed data");
            ClickNamed(board, "设置密码并打开");
            EnterPinForCheck("503824");
            EnterPinForCheck("503825");
            Expect(!store.HasPin && PresentedText(pin).Contains("两次输入不同"), "confirmation mismatch ignored");
            EnterPinForCheck("503824");
            EnterPinForCheck("503824");
            Expect(screen == Screen.Vault && unlocked && pin == null, "enrollment did not open the vault");
            ClickNamed(board, "添加游戏");
            Expect(screen == Screen.VaultAdd && unlocked, "vault picker did not open");
            ClickNamed(board, secret.Name);
            Expect(screen == Screen.Vault && unlocked && store.IsHidden(secret.Id), "private addition not completed");
            Expect(new UserStore(directory).IsHidden(secret.Id), "visibility change not committed to disk");
            ClickNamed(board, "锁定并退出");
            NoPrivateGame(secret);
            ClearToast();

            homeId = secret.Id;  // Simulate an old selection from before the hide.
            for (int i = 0; i < TabPages.Length; i++)
            {
                Screen publicPage = TabPages[i];
                ClickNamed(board, TabNames[i]);
                Expect(screen == publicPage && !unlocked, "wrong navigation destination");
                NoPrivateGame(secret);
                if (publicPage == Screen.Settings)
                {
                    CheckRemovedControls();
                    foreach (string section in new[] { "启动与返回", "隐私", "关于", "外观" })
                    {
                        ClickNamed(board, section);
                        CheckRemovedControls();
                    }
                    SavePreview(output, "settings");
                    continue;
                }
                if (publicPage == Screen.Apps) continue;
                Expect(PresentedText(board).Contains(standard.Name), "missing public fixture on " + publicPage);
                Inspect(secret);
                Expect(detail == null && screen == publicPage, "unguarded private detail lookup");
                LaunchGame(secret); // Invalid fixture Steam ID also prevents any external process launch.
                Expect(play == null && notification == null && screen == publicPage, "locked game launch reached the launcher");
                if (publicPage != Screen.Home)
                    Expect(!LibraryResults().Contains(secret), "hidden title included in result count");
                if (publicPage == Screen.Home)
                {
                    Expect(HomeGame() != null && HomeGame() != secret, "stale hidden home selection");
                    CheckHomeAction(standard, "启动游戏");
                    Expect(PresentedText(board).Contains("上次游玩"), "missing last-played timestamp on home");
                    SavePreview(output, "home-fixture");
                    FocusHomeTile(games[1]);
                    ClickNamed(board, "游戏详情");
                    Expect(screen == Screen.Detail && detail == games[1], "shelf focus and details action disagree");
                    Back();
                    FocusHomeTile(standard);
                    CheckRenderedGlass(directory, standard, secret);
                }
                if (publicPage == Screen.Library) SavePreview(output, "library-fixture");
            }
            Go(Screen.Library);
            Expect(searchBox != null, "missing library search");
            ClickNamed(board, "本地游戏");
            Expect(!LibraryResults().Any(g => g.IsSteam) && LibraryResults().Count > 0, "local library filter ignored");
            ClickNamed(board, "Steam");
            Expect(LibraryResults().All(g => g.IsSteam) && !LibraryResults().Contains(secret), "Steam filter leaked hidden title");
            ClickNamed(board, "全部游戏");
            searchBox.Text = "烬海";
            ClickNamed(board, "搜索");
            Expect(PresentedText(board).Contains(standard.Name), "matching public search result missing");
            searchBox.Text = "霜弦";
            ClickNamed(board, "搜索");
            NoPrivateGame(secret);
            Expect(!PresentedText(board).Contains(standard.Name), "search filter not applied");

            Go(Screen.Settings);
            ClickNamed(board, "隐私");
            ClickNamed(board, "解锁隐藏库");
            Expect(pin != null && !board.IsEnabled, "locked vault bypassed PIN overlay");
            EnterPinForCheck("999999");
            Expect(pin != null && !unlocked && PresentedText(pin).Contains("PIN 码有误"), "bad PIN accepted or error missing");
            HandlePad(PadAction.Back);
            Expect(screen == Screen.Settings && pin == null && board.IsEnabled && !unlocked, "gamepad cancel failed");
            OpenPrivateGame(secret);
            Back();
            Expect(screen == Screen.Vault && unlocked, "private detail back lost vault session");
            ClickNamed(board, "收藏");
            Expect(screen == Screen.Favorites && !unlocked, "moving to a public tab left the vault unlocked");
            NoPrivateGame(secret);
            OpenPrivateGame(secret);
            Back();
            ClickNamed(board, secret.Name);
            OnDeactivated(EventArgs.Empty);
            Expect(!unlocked && detail == null && screen == Screen.Settings, "deactivation did not relock detail");
            NoPrivateGame(secret);
            OpenPrivateGame(secret);
            SessionChanged(this, new SessionSwitchEventArgs(SessionSwitchReason.SessionLock));
            Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate {}));
            Expect(!unlocked && detail == null && screen == Screen.Settings, "Windows session lock did not relock");
            NoPrivateGame(secret);
            OpenPrivateGame(secret);
            ClickNamed(board, "移回公开游戏库");
            Expect(screen == Screen.Vault && !store.IsHidden(secret.Id), "unhide did not update the private library");
            ClickNamed(board, "添加游戏");
            ClickNamed(board, secret.Name);
            Expect(screen == Screen.Vault && unlocked && pin == null && store.IsHidden(secret.Id),
                "adding the game again did not return to the unlocked vault");
            ClickNamed(board, secret.Name);
            ClickNamed(board, "设置");
            ClickNamed(board, "启动与返回");
            SavePreview(output, "settings-desktop");
            ClickNamed(board, "返回 Windows 桌面");
            Expect(manualDesktop && WindowState == WindowState.Minimized && screen == Screen.Home &&
                !unlocked && detail == null && play == null, "desktop return did not minimize and relock");
            NoPrivateGame(secret);
        }

        internal void CheckGameProcesses(string profileDir, string builtFixture)
        {
            string directory = Path.Combine(profileDir, "games");
            Directory.CreateDirectory(directory);
            Game[] fixtures = new Game[2];
            for (int i = 0; i < fixtures.Length; i++)
            {
                string copy = Path.Combine(directory, i == 0 ? "PublicFlightFixture.exe" : "HiddenOrchidFixture.exe");
                File.Copy(builtFixture, copy);
                fixtures[i] = Catalog.Local(copy);
                Expect(fixtures[i] != null, "valid fixture EXE was not recognized as a local game");
                games.Add(fixtures[i]);
            }
            store.Hide(fixtures[1].Id);
            CheckOneGameProcess(fixtures[0], false, false);
            CheckOneGameProcess(fixtures[1], true, false);
            CheckOneGameProcess(fixtures[0], false, true);
            Console.WriteLine("PASS actual local child start/exit, public reselection, private return filtering and manual desktop override.");
        }

        private void CheckOneGameProcess(Game game, bool hidden, bool returnManually)
        {
            WindowState = WindowState.Maximized;
            string ready = game.Executable + ".ready";
            string exit = game.Executable + ".exit";
            File.Delete(ready);
            File.Delete(exit);
            int initialShows = showRequests, initialActivations = activationRequests;
            if (hidden) OpenPrivateGame(game);
            else { Go(Screen.Library); Inspect(game); }
            ClickNamed(board, "启动游戏");
            try
            {
                Expect(play != null && play.Started && activeGame == game && recorded, "no active real child session");
                Expect(store.LastPlayed(game.Id) != DateTime.MinValue, "child launch was not recorded");
                if (hidden)
                {
                    Expect(!unlocked && screen == Screen.Home && detail == null, "private launch did not lock immediately");
                    NoPrivateGame(game);
                }
                var timer = Stopwatch.StartNew();
                while (!File.Exists(ready) && timer.ElapsedMilliseconds < 5000) Thread.Sleep(20);
                Expect(File.Exists(ready), "fixture executable did not report running");
                if (returnManually) Desktop();
            }
            finally
            {
                File.WriteAllBytes(exit, new byte[0]);
                var timer = Stopwatch.StartNew();
                while (play != null && timer.ElapsedMilliseconds < 5000) { PollSession(); Thread.Sleep(20); }
            }
            Expect(play == null && activeGame == null, "local game exit not detected");
            if (returnManually)
            {
                Expect(manualDesktop && WindowState == WindowState.Minimized && showRequests == initialShows &&
                    activationRequests == initialActivations, "manual desktop choice was ignored on child exit");
                return;
            }
            Expect(screen == Screen.Home && !manualDesktop && WindowState != WindowState.Minimized &&
                showRequests == initialShows && activationRequests == initialActivations,
                "a background game exit stole focus or failed to restore home selection");
            Expect(first != null && first.Tag == HomeGame(), "home focus target does not match selection");
            if (hidden)
            {
                Expect(!unlocked && homeId != game.Id && HomeGame() != game, "private game restored as public hero");
                NoPrivateGame(game);
            }
            else Expect(homeId == game.Id && HomeGame() == game && PresentedText(board).Contains(game.Name),
                "exited public game was not reselected on home");
        }
    }
}
#endif

#if ALLYHUB_PROCESS_FIXTURE
namespace AllyHub
{
    internal static class ProcessFixture
    {
        private static void Main()
        {
            string path = System.Reflection.Assembly.GetExecutingAssembly().Location;
            System.IO.File.WriteAllBytes(path + ".ready", new byte[0]);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!System.IO.File.Exists(path + ".exit") && timer.ElapsedMilliseconds < 10000)
                System.Threading.Thread.Sleep(20);
        }
    }
}
#endif
