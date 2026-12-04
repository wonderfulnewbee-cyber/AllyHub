#if ALLYHUB_UI_SMOKE
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private void CheckContinuousCollection(string parent)
        {
            var isolated = new Shell(new UserStore(Path.Combine(parent, "collections")), () => new List<Game>());
            try { isolated.ExerciseCollection(); }
            finally { isolated.Close(); }
        }

        private void ExerciseCollection()
        {
            for (int i = 0; i < 95; i++)
                games.Add(new Game { Id = "scroll-" + i, Name = "Scroll Fixture " + i, IsSteam = true });
            Game secret = games[92];
            secret.Executable = @"C:\AllyFixture\Secret\SecretEntry.exe";
            store.SetPin("294873"); store.Hide(secret.Id);
            Go(Screen.Library);
            LayoutForCheck();
            var shelf = Visuals(board).OfType<ScrollShelf>().Single();
            Expect(shelf.ScrollableHeight > 1600 && shelf.PanningMode == PanningMode.VerticalOnly, "one physical scroll surface");
            Expect(Visuals(shelf).OfType<Button>().Count(b => b.Tag is Game) < 40, "entire catalog was eagerly realized");
            var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, -120) { RoutedEvent = Mouse.MouseWheelEvent };
            var underPointer = Visuals(shelf).OfType<Button>().First(b => b.Tag is Game);
            underPointer.RaiseEvent(wheel);
            LayoutForCheck();
            Expect(wheel.Handled && shelf.VerticalOffset > 0, "wheel input did not scroll the view: " + wheel.Handled + " / " + shelf.VerticalOffset);
            shelf.ScrollToEnd(); LayoutForCheck();
            Expect(shelf.VerticalOffset > 0 && PresentedText(board).Contains("Scroll Fixture 94"), "last item not reachable by scrolling");
            NoPrivateGame(secret);
            var firstCell = shelf.SelectIndex(0);
            LayoutForCheck();
            Expect(shelf.MoveFrom(firstCell, FocusNavigationDirection.Down), "D-pad row transition rejected");
            var target = shelf.SelectIndex(93); LayoutForCheck();
            Expect(target.Tag == games[94] && shelf.VerticalOffset > 0, "selection did not scroll into view");
            ClickNamed(board, "Scroll Fixture 94");
            Expect(screen == Screen.Detail && detail == games[94], "scrolled game's details");
            Back(); LayoutForCheck();
            Expect(first != null && first.Tag == games[94] && Visuals(board).OfType<ScrollShelf>().Single().VerticalOffset > 0,
                   "detail back did not restore scrolled selection");
            windowsApps = new List<WindowsApp> {
                new WindowsApp { Id = "safe", Name = "Fixture Messaging" },
                new WindowsApp { Id = "alias", Name = secret.Name + " helper" },
                new WindowsApp { Id = "path", Name = "Renamed game", TargetPath = secret.Executable }
            };
            store.Hide("local:" + secret.Executable.ToUpperInvariant());
            Go(Screen.Apps); LayoutForCheck();
            Expect(PublicApps().Count == 1 && PublicApps()[0].Id == "safe", "private shortcut surfaced in apps");
            NoPrivateGame(secret);
            searchBox.Text = "not found"; ApplySearch();
            Expect(PublicApps().Count == 0 && PresentedText(board).Contains("没有找到匹配的应用"), "app search");
            Go(Screen.VaultAdd);
            Expect(pin != null && !unlocked && screen != Screen.VaultAdd, "direct add route bypassed PIN");
            EnterPinForCheck("294873");
            ClickNamed(board, "添加游戏");
            Expect(screen == Screen.VaultAdd && unlocked && !LibraryResults().Contains(secret), "vault picker was not scoped to public titles");
            searchBox.Text = "Scroll Fixture 94"; ApplySearch(); ClickNamed(board, "Scroll Fixture 94");
            Expect(screen == Screen.Vault && unlocked && store.IsHidden(games[94].Id), "add from vault did not persist");
            ClickNamed(board, "锁定并退出");
            Go(Screen.Library);
            Expect(!LibraryResults().Contains(games[94]), "newly private title remained in public results");
            Console.WriteLine("PASS continuous library scrolling, virtual rows, D-pad target, detail return and private app filtering.");
        }
    }
}
#endif
