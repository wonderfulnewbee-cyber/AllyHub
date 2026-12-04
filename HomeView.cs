using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private Game HomeGame()
        {
            var visible = PublicGames();
            return visible.FirstOrDefault(g => g.Id == homeId) ??
                visible.OrderByDescending(g => store.LastPlayed(g.Id)).FirstOrDefault();
        }

        private void DrawHome()
        {
            Game hero = HomeGame();
            bool empty = hero == null;
            double y = empty ? 225 : 132;
            var heading = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            var platform = Label("",15,true,"#E4E1DF");
            if (!empty)
            {
                var line = new StackPanel { Orientation=Orientation.Horizontal };
                line.Children.Add(new Border { Width=23, Height=2, Margin=new Thickness(0,1,12,0),
                    Background=(Brush)Resources["FocusAccent"] });
                line.Children.Add(platform);
                heading.Children.Add(line);
            }
            var title = Label("",empty ? 61 : 60,true,"#FFFDF9");
            title.FontFamily = new FontFamily("Segoe UI Semibold, Microsoft YaHei UI");
            title.TextWrapping = TextWrapping.Wrap;
            title.Margin = new Thickness(-2,empty ? 0 : 8,0,0);
            title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            var info = Label("",18,false,"#D0CECE");
            info.Margin = new Thickness(0,9,0,0);
            heading.Children.Add(title); heading.Children.Add(info);
            // Bottom alignment keeps the action row close to both one-line and two-line titles.
            var headingBox = new Grid();
            heading.VerticalAlignment=VerticalAlignment.Bottom;
            headingBox.Children.Add(heading);
            Put(board,headingBox,52,y,674,empty ? 112 : 177);

            first = empty ? ActionButton("添加本地游戏",AddLocalGame,true)
                          : ActionButton("启动游戏",delegate { LaunchGame(HomeGame()); },true);
            first.Content = IconLabel(empty ? "plus" : "play",empty ? "添加本地游戏" : "启动游戏",19,true,"#FFFFFF");
            AutomationProperties.SetAutomationId(first,"Home.Play");
            first.Tag = hero;
            double actionY = empty ? 366 : 339;
            FrostButton(first,52,actionY,empty ? 199 : 174,54,true);
            var more = empty ? ActionButton("扫描 Steam",delegate { Scan(); Toast("正在扫描 Steam 游戏库。"); })
                             : ActionButton("游戏详情",delegate { Inspect(HomeGame()); });
            more.Content = empty ? IconLabel("scan","扫描 Steam",16,false,"#F2F0F0") : (FrameworkElement)Label("游戏详情",17,false,"#F2F0F0");
            AutomationProperties.SetAutomationId(more,"Home.More");
            FrostButton(more,empty ? 264 : 239,actionY,empty ? 155 : 120,54,false);

            Action<Game> show = delegate(Game game)
            {
                if (game == null)
                {
                    title.Text="你的游戏库";
                    title.LineHeight=76;
                    info.Text="扫描已安装的 Steam 游戏，或手动添加本地游戏。";
                    return;
                }
                first.Tag=game;
                platform.Text = game.IsSteam ? "Steam" : "本地游戏";
                title.Text=game.Name;
                title.FontSize = game.Name.Length > 30 ? 40 : game.Name.Length > 14 ? 49 : 60;
                title.LineHeight = Math.Ceiling(title.FontSize*1.23);
                title.MaxHeight = 2*title.LineHeight+1;
                DateTime played=store.LastPlayed(game.Id);
                info.Text = played == DateTime.MinValue ? "已安装，可启动" : "上次游玩  " + played.ToLocalTime().ToString("M 月 d 日  HH:mm");
            };
            show(hero);
            if (!empty)
            {
                var recent = PublicGames().Where(g => store.LastPlayed(g.Id) != DateTime.MinValue)
                    .OrderByDescending(g => store.LastPlayed(g.Id)).Take(5).ToList();
                bool played = recent.Count > 0;
                if (!played) recent=PublicGames().Take(5).ToList();
                var all=ActionButton("全部游戏",delegate { Go(Screen.Library); });
                var shelfTitle = new StackPanel { Orientation=Orientation.Horizontal };
                shelfTitle.Children.Add(Label(played ? "最近游玩" : "已安装游戏",21,true));
                var arrow = LineIcon("next",16,Brushes.White);
                arrow.Margin = new Thickness(10,3,0,0); shelfTitle.Children.Add(arrow);
                all.Content=shelfTitle; all.ToolTip="查看全部游戏";
                all.HorizontalContentAlignment=HorizontalAlignment.Left;
                all.Padding=new Thickness(7,0,4,0);
                all.Background=Brushes.Transparent; all.BorderBrush=Brushes.Transparent;
                Put(board,all,44,446,165,45);
                for (int i=0;i<recent.Count;i++)
                {
                    var game=recent[i];
                    var card=GameButton(game,delegate { Inspect(game); });
                    card.GotKeyboardFocus += delegate
                    {
                        if (screen != Screen.Home || pin != null || first.Tag == game || store.IsHidden(game.Id)) return;
                        homeId=game.Id;
                        show(game);
                        UpdateScene(game);
                    };
                    Put(board,card,52+i*198,499,184,102);
                }
            }
            else if (store.GetOption("art","on") == "on")
            {
                var credit=Label("土星背影  /  卡西尼号，2006",14,false,"#C1C0C1");
                credit.TextAlignment=TextAlignment.Right;
                Put(board,credit,807,556,418,25);
            }
            Put(board,new Border { Background=Paint("#35C9C7C5"),IsHitTestVisible=false },52,625,1176,1);
            Put(board,PadHints(true),52,651,590,38);
        }
    }
}
