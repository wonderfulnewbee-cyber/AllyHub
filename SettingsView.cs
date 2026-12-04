using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private string settingsFocus;

        private void DrawSettings()
        {
            Put(board, Label("设置", 34, true), 44, 102, 211, 55);
            Divider(279, 111, 1, 495);
            string[] panes = { "外观", "启动与返回", "隐私", "关于" };
            string[] glyphs = { "\uE771", "\uE80F", "\uE72E", "\uE946" };
            for (int i = 0; i < panes.Length; i++)
            {
                string name = panes[i];
                bool active = pane == name;
                var tab = QuietAction(name, delegate { pane = name; Draw(); });
                tab.HorizontalContentAlignment = HorizontalAlignment.Left;
                tab.Padding = new Thickness(19, 0, 5, 0);
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var glyph = Label(glyphs[i], 20, false, active ? "#FAFCFF" : "#B8C4CF");
                glyph.FontFamily = new FontFamily("Segoe MDL2 Assets");
                glyph.Margin = new Thickness(0, 0, 16, 0);
                row.Children.Add(glyph);
                row.Children.Add(Label(name, 19, active, active ? "#FAFCFF" : "#B8C4CF"));
                tab.Content = row;
                double top = 184 + 62 * i;
                if (active)
                {
                    tab.Background = Gradient("#2EB8C8D8", "#09B8C8D8", 0);
                    first = tab;
                }
                Put(board, tab, 43, top, 213, 53);
                if (active)
                    Put(board, new Border { Background = (Brush)Resources["FocusAccent"],
                        IsHitTestVisible = false, CornerRadius = new CornerRadius(2) }, 44, top + 13, 3, 27);
            }

            Put(board, Label(pane, 32, true), 327, 102, 882, 55);
            Divider(328, 174, 895, 1);
            if (pane == "外观") DrawAppearancePane();
            else if (pane == "启动与返回") DrawStartupPane();
            else if (pane == "关于") DrawAboutPane();
            else DrawPrivacyPane();
            settingsFocus = null;
        }

        private void SettingText(string text, double x, double y, double width, double height, double size = 17, bool heading = false)
        {
            var label = Label(text, size, heading, heading ? "#FFFFFF" : "#C0CAD6");
            label.TextWrapping = TextWrapping.Wrap;
            Put(board, label, x, y, width, height);
        }

        private void SaveSetting(string key, string value, string focus)
        {
            store.SetOption(key, value);
            settingsFocus = focus;
            Draw();
        }

        private Button SettingSwitch(string name, bool on, bool available, Action click)
        {
            string state = available ? (on ? "已开启" : "已关闭") : "无法读取";
            var button = QuietAction(name + "，" + state, click);
            button.IsEnabled = available;
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(Label(state, 16, false, "#CAD5DF"));
            var track = new Border { Width = 54, Height = 29, CornerRadius = new CornerRadius(15),
                Background = on ? Paint(Accent()) : Paint("#384453"), Margin = new Thickness(11, 0, 0, 0),
                BorderBrush = Paint("#527F8B98"), BorderThickness = new Thickness(1) };
            track.Child = new Ellipse { Fill = Brushes.White, Width = 17, Height = 17, Margin = new Thickness(5, 0, 5, 0),
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left };
            row.Children.Add(track);
            button.Content = row;
            return button;
        }

        private void DrawAppearancePane()
        {
            SettingText("主题", 328, 190, 700, 38, 23, true);
            string selected = store.GetOption("theme", "red");
            string[] keys = { "red", "blue", "gold" };
            string[] names = { "曜石红", "冷雾蓝", "琥珀金" };
            string[] colors = { "#CE464C", "#5A91B7", "#BB904B" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                bool active = selected == key;
                var choice = QuietAction(names[i] + (active ? "，当前主题" : ""), delegate { SaveSetting("theme", key, key); });
                choice.Padding = new Thickness(17, 0, 16, 0);
                choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                choice.Background = Paint(active ? "#342E3D4D" : "#1E5B6575");
                choice.BorderBrush = active ? (Brush)Resources["FocusAccent"] : Brushes.Transparent;
                var face = new DockPanel();
                var swatch = new Border { Width = 25, Height = 25, Background = Paint(colors[i]),
                    CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 15, 0), VerticalAlignment = VerticalAlignment.Center };
                DockPanel.SetDock(swatch, Dock.Left);
                face.Children.Add(swatch);
                if (active)
                {
                    var mark = Label("\uE73E", 16, true);
                    mark.FontFamily = new FontFamily("Segoe MDL2 Assets");
                    DockPanel.SetDock(mark, Dock.Right);
                    face.Children.Add(mark);
                }
                face.Children.Add(Label(names[i], 19, active));
                choice.Content = face;
                Put(board, choice, 328 + i * 240, 243, 224, 57);
                if (settingsFocus == key) first = choice;
            }
            Divider(328, 328, 895, 1);
            SettingText("毛玻璃透明度", 328, 345, 700, 38, 22, true);
            string density = store.GetOption("glass", "clear");
            string[] levels = { "clear", "balanced", "dense" };
            string[] captions = { "通透", "均衡", "浓雾" };
            for (int i = 0; i < levels.Length; i++)
            {
                string level = levels[i];
                bool active = density == level;
                var option = QuietAction(captions[i] + (active ? "，当前透明度" : ""),
                    delegate { SaveSetting("glass", level, level); });
                option.Content = captions[i];
                option.Background = Paint(active ? "#453E4A54" : "#2456636E");
                option.BorderBrush = active ? (Brush)Resources["FocusAccent"] : Brushes.Transparent;
                Put(board, option, 328 + i * 179, 396, 162, 53);
                if (settingsFocus == level) first = option;
            }
            Divider(328, 477, 895, 1);
            SettingText("游戏背景", 328, 500, 490, 38, 22, true);
            SettingText("在首页和详情页显示 Steam 游戏主图。", 328, 543, 656, 42);
            bool art = store.GetOption("art", "on") != "off";
            var toggle = SettingSwitch("游戏背景", art, true, delegate { SaveSetting("art", art ? "off" : "on", "art"); });
            Put(board, toggle, 1058, 500, 165, 52);
            if (settingsFocus == "art") first = toggle;
        }

        private void DrawStartupPane()
        {
            SettingText("登录 Windows 后启动 Ally Hub", 328, 205, 600, 38, 22, true);
            SettingText("此设置适用于当前 Windows 用户。", 328, 255, 640, 38);
            bool startup, readable = true;
            try { startup = Device.StartupEnabled(); }
            catch (Exception) { readable = false; startup = false; }
            var toggle = SettingSwitch("登录自启动", startup, readable, delegate
            {
                Device.SetStartup(!startup);
                settingsFocus = "startup";
                Draw();
            });
            Put(board, toggle, 1058, 211, 165, 52);
            if (settingsFocus == "startup") first = toggle;
            Divider(328, 322, 895, 1);
            SettingText("若掌机登录后先进入 Xbox 模式", 328, 350, 770, 39, 22, true);
            SettingText("打开 Xbox 模式设置，关闭「启动时进入 Xbox 模式」。也可在 Windows 设置的「游戏」下找到此页，部分版本称为「全屏体验」。",
                328, 401, 584, 79);
            Put(board, ActionButton("打开 Xbox 模式设置", Device.OpenGamingSettings), 985, 390, 238, 56);
            Divider(328, 499, 895, 1);
            Put(board, ActionButton("返回 Windows 桌面", Desktop), 328, 537, 198, 55);
            Put(board, QuietAction("退出 Ally Hub", Close), 540, 537, 180, 55);
        }

        private void DrawPrivacyPane()
        {
            var icon = Label("\uE72E", 40, false, "#BACADA");
            icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
            Put(board, icon, 328, 219, 70, 57);
            SettingText("隐藏游戏", 328, 300, 500, 42, 26, true);
            SettingText("用六位密码进入隐藏游戏库。在隐藏库内选择「添加游戏」。", 328, 356, 670, 66);
            Put(board, ActionButton(store.HasPin ? "解锁隐藏库" : "设置密码并打开", RequestVault, true), 328, 442, 211, 56);
        }

        private void DrawAboutPane()
        {
            Put(board,Art.Logo(),328,214,176,48);
            SettingText("掌机游戏与应用启动器", 328, 267, 500, 35);
            var version = typeof(Shell).Assembly.GetName().Version;
            string[] captions = { "应用版本", "支持平台", "默认壁纸来源" };
            string[] values = { version.ToString(3), "Windows 11 x64", "NASA / JPL-Caltech / Space Science Institute" };
            for (int i = 0; i < captions.Length; i++)
            {
                double top = 327 + 69 * i;
                Divider(328,top,895,1);
                Put(board,Label(captions[i],18,true),328,top+15,250,39);
                var value = Label(values[i],17,false,"#CDD3DE");
                value.TextAlignment=TextAlignment.Right;
                Put(board,value,630,top+15,593,39);
            }
        }
    }
}
