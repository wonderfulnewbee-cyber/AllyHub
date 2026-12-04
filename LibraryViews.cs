using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private string vaultSelection;

        private void ApplySearch()
        {
            if (searchBox == null || screen == Screen.Vault || screen == Screen.Detail) return;
            query = searchBox.Text.Trim();
            Draw();
        }

        private List<Game> LibraryResults()
        {
            if (screen == Screen.Vault)
                return unlocked ? games.Where(g => store.IsHidden(g.Id)).ToList() : new List<Game>();
            if (screen == Screen.VaultAdd && !unlocked) return new List<Game>();
            IEnumerable<Game> result = PublicGames();
            if (screen == Screen.Favorites) result = result.Where(g => store.IsFavorite(g.Id));
            if (screen == Screen.Recent)
                result = result.Where(g => store.LastPlayed(g.Id) != DateTime.MinValue)
                               .OrderByDescending(g => store.LastPlayed(g.Id));
            if (screen == Screen.Library && filter != "全部游戏")
                result = result.Where(g => g.IsSteam == (filter == "Steam"));
            if (query.Length != 0)
                result = result.Where(g => g.Name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0);
            return result.ToList();
        }

        private void Divider(double x, double y, double w, double h)
        {
            Put(board, new Border { Background = Paint("#27D1D9E4"), IsHitTestVisible = false }, x, y, w, h);
        }

        private Button QuietAction(string text, Action action)
        {
            Button button = ActionButton(text, action);
            button.Background = Brushes.Transparent;
            button.BorderBrush = Brushes.Transparent;
            button.FontWeight = FontWeights.Normal;
            return button;
        }

        private Button LibraryAction(string id, string text, Action action, double x, double y,
                                     double w, double h, bool primary = false)
        {
            Button b = primary ? ActionButton(text, action, true) : QuietAction(text, action);
            AutomationProperties.SetAutomationId(b, id);
            Put(board, b, x, y, w, h);
            return b;
        }

        private void DrawSearch(bool apps = false)
        {
            // The entire search field and submit control share one surface.
            Put(board, new Border { Background = Paint("#79191F29"), CornerRadius = new CornerRadius(7),
                BorderBrush = Paint("#526B7788"), BorderThickness = new Thickness(1) }, 885, 104, 351, 47);
            var box = new TextBox { Text = query, MaxLength = 128, FontSize = 17,
                Foreground = Brushes.White, CaretBrush = Brushes.White, Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(14, 0, 4, 0), VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = apps ? "输入应用名称，按 Enter 搜索" : "输入游戏名称，按 Enter 搜索" };
            AutomationProperties.SetName(box, apps ? "应用名称" : "游戏名称");
            AutomationProperties.SetAutomationId(box, apps ? "Apps.Search" : "Library.Search");
            searchBox = box;
            Put(board, box, 887, 105, 271, 45);
            var hint = Label(apps ? "搜索应用" : "搜索游戏", 17, false, "#ACB6C2");
            hint.IsHitTestVisible = false;
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Put(board, hint, 904, 116, 236, 25);
            box.GotKeyboardFocus += delegate { box.BorderThickness = new Thickness(0, 0, 0, 2); box.BorderBrush = (Brush)Resources["FocusAccent"]; };
            box.LostKeyboardFocus += delegate { box.BorderThickness = new Thickness(0); };
            box.TextChanged += delegate { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden; };
            box.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { e.Handled = true; ApplySearch(); }
            };
            Divider(1158, 115, 1, 25);
            LibraryAction(apps ? "Apps.SubmitSearch" : "Library.SubmitSearch", "搜索", ApplySearch, 1160, 105, 75, 45);
        }

        private void DrawLibrary()
        {
            bool library = screen == Screen.Library, vault = screen == Screen.Vault, recent = screen == Screen.Recent;
            bool adding = screen == Screen.VaultAdd;
            if ((vault || adding) && !unlocked) return;
            var results = LibraryResults();
            string title = adding ? "添加游戏" : library ? "游戏库" : vault ? "隐藏游戏库" : recent ? "最近游玩" : "我的收藏";
            var heading = new StackPanel { Orientation = Orientation.Horizontal };
            heading.Children.Add(Label(title, 34, true));
            var total = Label(results.Count.ToString(CultureInfo.CurrentCulture) + " 款", 16, false, "#B0BDCA");
            total.Margin = new Thickness(16, 8, 0, 0);
            heading.Children.Add(total);
            Put(board, heading, 44, 98, 660, 55);

            if (vault)
            {
                first = LibraryAction("Vault.Add", "添加游戏", delegate { Go(Screen.VaultAdd); }, 915, 103, 153, 48, true);
                LibraryAction("Library.Lock", "锁定并退出", Back, 1092, 103, 144, 48);
            }
            else
            {
                DrawSearch();
                if (adding) LibraryAction("VaultAdd.Back", "返回隐藏库", Back, 687, 103, 165, 48);
            }

            double top = library ? 223 : 171;
            if (library)
            {
                string[] filters = { "全部游戏", "Steam", "本地游戏" };
                for (int i = 0; i < filters.Length; i++)
                {
                    string choice = filters[i];
                    double x = 44 + 116 * i;
                    Button button = LibraryAction("Library.Filter." + i, choice, delegate
                    {
                        filter = choice; Draw();
                    }, x, 159, 108, 45);
                    if (choice == filter)
                    {
                        first = button;
                        button.FontWeight = FontWeights.SemiBold;
                        Put(board, new Border { Background = (Brush)Resources["FocusAccent"], IsHitTestVisible = false },
                            x + 17, 202, 74, 3);
                    }
                    else button.Foreground = Paint("#AEC0CD");
                }
                LibraryAction("Library.Add", "＋  添加本地游戏", AddLocalGame, 928, 159, 172, 45);
                LibraryAction("Library.Refresh", scanning ? "正在刷新…" : "刷新游戏库", Scan, 1108, 159, 128, 45).IsEnabled = !scanning;
                Divider(44, 205, 1192, 1);
            }

            if (results.Count == 0)
            {
                string message;
                if (!vault && query.Length > 0) message = "没有找到匹配的游戏";
                else if (adding) message = "没有可添加的游戏";
                else if (vault) message = "隐藏游戏库为空";
                else if (recent) message = "还没有游玩记录";
                else if (screen == Screen.Favorites) message = "还没有收藏的游戏";
                else message = scanning ? "正在读取游戏库…" : "没有发现已安装的游戏";
                var symbol = Label(query.Length != 0 ? "\uE721" : vault ? "\uE72E" : recent ? "\uE81C" :
                                   screen == Screen.Favorites ? "\uE734" : "\uE8B7", 37, false, "#ABBDCC");
                symbol.FontFamily = new FontFamily("Segoe MDL2 Assets");
                symbol.TextAlignment = TextAlignment.Center;
                Put(board, symbol, 538, 283, 204, 54);
                var empty = Label(message, 26, true);
                empty.TextAlignment = TextAlignment.Center;
                Put(board, empty, 160, 351, 960, 46);
                if (!vault)
                {
                    bool searched = query.Length > 0;
                    string action = searched ? "清除搜索" : adding ? "返回隐藏库" : library ? "添加本地游戏" : "前往游戏库";
                    first = LibraryAction("Library.EmptyAction", action, delegate
                    {
                        if (searched) { query = ""; Draw(); }
                        else if (adding) Back();
                        else if (library) AddLocalGame();
                        else Go(Screen.Library);
                    }, 548, 411, 184, 48, true);
                }
                return;
            }

            bool posters = !recent && results.Any(HasPoster);
            int columns = recent ? 1 : posters ? 6 : 3;
            double width = recent ? 1187 : posters ? 180 : 383;
            double height = recent ? 102 : posters ? 331 : 189;
            int selected = Math.Max(0, results.FindIndex(g => g.Id == (vault ? vaultSelection : homeId)));
            var shelf = new ScrollShelf(results.Count, columns, width, height, recent ? 0 : 18, recent ? 6 : 19,
                647 - top, delegate(int index)
                {
                    Game item = results[index];
                    var button = QuietAction(item.Name, delegate
                    {
                        if (adding) { vaultSelection = item.Id; AddGameToVault(item); return; }
                        if (vault) vaultSelection = item.Id;
                        Inspect(item);
                    });
                    button.Tag = item;
                    button.Padding = new Thickness(0);
                    button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    button.VerticalContentAlignment = VerticalAlignment.Stretch;
                    AutomationProperties.SetAutomationId(button, "Library.Game." + index);
                    if (recent) button.Content = RecentRow(item, button);
                    else if (posters) button.Content = PosterTile(item, Art.Cover(item), button);
                    else button.Content = LibraryTile(item, button);
                    return button;
                });
            AutomationProperties.SetAutomationId(shelf, "Library.Scroll");
            Put(board, shelf, 40, top, 1208, 647 - top);
            first = shelf.SelectIndex(selected);
        }

        private static bool HasPoster(Game game)
        {
            if (String.IsNullOrWhiteSpace(game.CoverPath)) return false;
            BitmapSource cover = Art.Cover(game);
            return cover != null && cover.PixelHeight > cover.PixelWidth;
        }

        // Canvas keeps physical scroll distances and six-column focus positions stable. Only rows
        // near the viewport hold WPF buttons or decoded artwork, including while dragging the thumb.
        private sealed class ScrollShelf : ScrollViewer
        {
            private readonly int count, columns;
            private readonly double cellWidth, cellHeight, pitchX, pitchY, viewHeight;
            private readonly Func<int, Button> create;
            private readonly Dictionary<int, Button> cells = new Dictionary<int, Button>();
            private readonly Canvas canvas = new Canvas { Background = Brushes.Transparent };

            public ScrollShelf(int count, int columns, double width, double height, double gapX, double gapY,
                               double viewHeight, Func<int, Button> create)
            {
                this.count = count; this.columns = columns; this.create = create;
                cellWidth = width; cellHeight = height; pitchX = width + gapX; pitchY = height + gapY;
                this.viewHeight = viewHeight;
                Focusable = false;
                Background = Brushes.Transparent;
                PanningMode = PanningMode.VerticalOnly;
                CanContentScroll = false;
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                Resources[typeof(ScrollBar)] = ShelfScrollbar;
                canvas.Height = Math.Max(0, ((count + columns - 1) / columns) * pitchY - gapY + 10);
                Content = canvas;
                ScrollChanged += delegate { Populate(VerticalOffset); };
                Populate(0);
            }

            private Button Cell(int index)
            {
                Button b;
                if (cells.TryGetValue(index, out b)) return b;
                b = create(index);
                b.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    FocusNavigationDirection direction;
                    switch (e.Key) {
                        case Key.Down: direction = FocusNavigationDirection.Down; break;
                        case Key.Up: direction = FocusNavigationDirection.Up; break;
                        case Key.Left: direction = FocusNavigationDirection.Left; break;
                        case Key.Right: direction = FocusNavigationDirection.Right; break;
                        default: return;
                    }
                    if (MoveFrom(b, direction)) e.Handled = true;
                };
                cells.Add(index, b);
                Put(canvas, b, 4 + index % columns * pitchX, 5 + index / columns * pitchY, cellWidth, cellHeight);
                return b;
            }

            private void Populate(double offset)
            {
                int start = Math.Max(0, (int)(offset / pitchY) - 1) * columns;
                int end = Math.Min(count, ((int)((offset + viewHeight) / pitchY) + 2) * columns);
                foreach (var key in cells.Keys.Where(k => (k < start || k >= end) && !cells[k].IsKeyboardFocusWithin).ToArray())
                {
                    canvas.Children.Remove(cells[key]);
                    cells.Remove(key);
                }
                for (int i = start; i < end; i++) Cell(i);
            }

            public Button SelectIndex(int index)
            {
                if (index < 0 || index >= count) return null;
                double y = 5 + index / columns * pitchY;
                double target = VerticalOffset;
                if (y < target) target = Math.Max(0, y - 5);
                else if (y + cellHeight + 5 > target + viewHeight)
                    target = y + cellHeight + 5 - viewHeight;
                ScrollToVerticalOffset(target);
                Populate(target);
                return Cell(index);
            }

            public bool MoveFrom(Button current, FocusNavigationDirection direction)
            {
                var pair = cells.FirstOrDefault(kv => ReferenceEquals(kv.Value, current));
                if (pair.Value == null) return false;
                int index = pair.Key, target;
                switch (direction)
                {
                    case FocusNavigationDirection.Left:
                        if (index % columns == 0) return false;
                        target = index - 1; break;
                    case FocusNavigationDirection.Right:
                        if (index % columns == columns - 1) return false;
                        target = index + 1; break;
                    case FocusNavigationDirection.Up: target = index - columns; break;
                    case FocusNavigationDirection.Down:
                        if (index / columns == (count - 1) / columns) return false;
                        target = Math.Min(count - 1, index + columns); break;
                    default: return false;
                }
                if (target < 0 || target >= count) return false;
                var next = SelectIndex(target);
                UpdateLayout();
                next.Focus(); next.BringIntoView();
                return true;
            }
        }

        private static readonly Style ShelfScrollbar = (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
  <Setter Property='Width' Value='10'/><Setter Property='Focusable' Value='False'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
    <Grid Background='Transparent'><Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='Vertical'>
      <Track.DecreaseRepeatButton><RepeatButton Focusable='False' Opacity='0' Command='ScrollBar.PageUpCommand'/></Track.DecreaseRepeatButton>
      <Track.Thumb><Thumb MinHeight='28'><Thumb.Template><ControlTemplate TargetType='Thumb'>
        <Border Margin='3,0' CornerRadius='2' Background='#65717B'/>
      </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
      <Track.IncreaseRepeatButton><RepeatButton Focusable='False' Opacity='0' Command='ScrollBar.PageDownCommand'/></Track.IncreaseRepeatButton>
    </Track></Grid>
  </ControlTemplate></Setter.Value></Setter>
</Style>");

        private static bool MoveCollectionFocus(Button current, FocusNavigationDirection direction)
        {
            for (DependencyObject p = current; p != null; p = VisualTreeHelper.GetParent(p))
            {
                var shelf = p as ScrollShelf;
                if (shelf != null) return shelf.MoveFrom(current, direction);
            }
            return false;
        }

        private FrameworkElement PosterTile(Game item, BitmapSource cover, Button button)
        {
            var tile = new Grid();
            tile.RowDefinitions.Add(new RowDefinition { Height = new GridLength(270) });
            tile.RowDefinitions.Add(new RowDefinition());
            var field = new Grid { ClipToBounds = true };
            var matte = new Border { Background = Paint("#20232A"), CornerRadius = new CornerRadius(8) };
            field.Children.Add(matte);
            if (cover != null)
            {
                var artwork = new Border { CornerRadius = matte.CornerRadius,
                    Background = new ImageBrush(cover) { Stretch = Stretch.Uniform } };
                field.Children.Add(artwork);
                FocusLens(button, artwork, 1.10);
            }
            else
            {
                var fallback = Art.Tile(item, false, button);
                if (!String.IsNullOrEmpty(item.WideCoverPath))
                {
                    fallback.Height = 99;
                    fallback.VerticalAlignment = VerticalAlignment.Center;
                }
                field.Children.Add(fallback);
            }
            tile.Children.Add(field);

            var copy = new StackPanel { Margin = new Thickness(1, 7, 2, 0) };
            var name = Label(item.Name, 19, true);
            name.ToolTip = item.Name;
            copy.Children.Add(name);
            copy.Children.Add(Label(item.IsSteam ? "Steam" : "本地游戏", 14, false, "#AFBAC5"));
            Grid.SetRow(copy, 1);
            tile.Children.Add(copy);
            return tile;
        }

        private FrameworkElement LibraryTile(Game item, Button button)
        {
            var tile = new Grid();
            tile.RowDefinitions.Add(new RowDefinition());
            tile.RowDefinitions.Add(new RowDefinition { Height = new GridLength(39) });
            tile.Children.Add(Art.Tile(item, false, button));
            var caption = new DockPanel { Margin = new Thickness(1, 4, 2, 0) };
            var source = Label(item.IsSteam ? "Steam" : "本地游戏", 14, false, "#AFBAC5");
            source.Margin = new Thickness(14, 0, 0, 0);
            DockPanel.SetDock(source, Dock.Right);
            caption.Children.Add(source);
            caption.Children.Add(Label(item.Name, 19, true));
            Grid.SetRow(caption, 1);
            tile.Children.Add(caption);
            return tile;
        }

        private static string PlayedText(DateTime utc)
        {
            if (utc == DateTime.MinValue) return "";
            DateTime when = utc.ToLocalTime();
            string date = when.Date == DateTime.Today ? "今天" : when.Date == DateTime.Today.AddDays(-1) ? "昨天" :
                          when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return date + " " + when.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        private FrameworkElement RecentRow(Game item, Button button)
        {
            var row = new Grid { Margin = new Thickness(1, 5, 1, 5) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(169) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(Art.Tile(item, false, button));
            var copy = new StackPanel { Margin = new Thickness(24, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center };
            copy.Children.Add(Label(item.Name, 23, true));
            var source = Label(item.IsSteam ? "Steam" : "本地游戏", 16, false, "#ADBAC7");
            source.Margin = new Thickness(0, 5, 0, 0);
            copy.Children.Add(source);
            Grid.SetColumn(copy, 1);
            row.Children.Add(copy);
            var played = Label(PlayedText(store.LastPlayed(item.Id)), 17, false, "#BECBD6");
            played.Margin = new Thickness(0, 0, 23, 0);
            Grid.SetColumn(played, 2);
            row.Children.Add(played);
            return row;
        }

        private void DrawDetail()
        {
            Game game = detail;
            if (game == null || (store.IsHidden(game.Id) && !unlocked)) return;
            bool hidden = store.IsHidden(game.Id);
            LibraryAction("Detail.Back", "‹  返回", Back, 37, 102, 102, 46);
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            string source = game.IsSteam ? "Steam" : "本地游戏";
            string last = PlayedText(store.LastPlayed(game.Id));
            copy.Children.Add(Label(source + (last.Length == 0 ? "" : "     ·     上次游玩  " + last), 19, false, "#E0E7ED"));
            var name = Label(game.Name, 55, true);
            name.TextWrapping = TextWrapping.Wrap;
            name.MaxHeight = 143;
            name.ToolTip = game.Name;
            name.Margin = new Thickness(0, 6, 0, 0);
            copy.Children.Add(name);
            var titleSpace = new Grid();
            titleSpace.Children.Add(copy);
            Put(board, titleSpace, 52, 251, 952, 203);

            first = LibraryAction("Detail.Play", "启动游戏", delegate { LaunchGame(game); }, 52, 478, 202, 59, true);
            first.Background = GlassBrush(52, 478, 202, 59, false);
            // Secondary actions share a neutral glass treatment against light or dark hero art.
            if (hidden)
            {
                var unhide = LibraryAction("Detail.Unhide", "移回公开游戏库", delegate
                {
                    if (!unlocked || !store.IsHidden(game.Id)) return;
                    store.Unhide(game.Id); detail = null; screen = Screen.Vault; Draw(); Toast("已移回游戏库。");
                }, 267, 478, 205, 59);
                unhide.Background = GlassBrush(267, 478, 205, 59, true);
            }
            else
            {
                string favorite = store.IsFavorite(game.Id) ? "取消收藏" : "加入收藏";
                Button favoriteButton = null;
                favoriteButton = LibraryAction("Detail.Favorite", favorite, delegate
                {
                    store.ToggleFavorite(game.Id);
                    string updated = store.IsFavorite(game.Id) ? "取消收藏" : "加入收藏";
                    favoriteButton.Content = updated;
                    AutomationProperties.SetName(favoriteButton, updated);
                }, 267, 478, 138, 59);
                favoriteButton.Background = GlassBrush(267, 478, 138, 59, true);
            }
            string location = game.IsSteam ? game.InstallDir : game.Executable;
            if (!String.IsNullOrEmpty(location))
            {
                Divider(52, 582, 1176, 1);
                Put(board, Label(game.IsSteam ? "安装位置" : "启动程序", 16, false, "#B4C1CE"), 52, 602, 88, 28);
                var path = Label(location, 17, false, "#E1E7ED");
                path.ToolTip = location;
                Put(board, path, 153, 601, 1058, 31);
            }
        }
    }
}
