using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private static readonly Screen[] TabPages = { Screen.Home, Screen.Library, Screen.Favorites, Screen.Recent, Screen.Apps, Screen.Settings };
        private static readonly string[] TabNames = { "首页", "游戏库", "收藏", "最近", "应用", "设置" };
        private Style actionStyle;
        private readonly List<Action> refreshGlass = new List<Action>();
        private Image sceneImage;
        private ImageSource lastWideArtwork, framedWideArtwork;
        private Brush sceneLeftShade, sceneTopShade, sceneBottomShade;

        private static SolidColorBrush Paint(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze(); return b;
        }

        private string Accent()
        {
            switch (store.GetOption("theme","red"))
            { case "blue": return "#4084B3"; case "gold": return "#AC762D"; default: return "#C7383F"; }
        }

        private void InitStyle()
        {
            const string xaml =
              "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>" +
              "<Setter Property='FocusVisualStyle' Value='{x:Null}' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'/>" +
              "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>" +
              "<Grid xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><Border x:Name='frame' CornerRadius='8' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' Padding='{TemplateBinding Padding}'>" +
              "<ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/></Border>" +
              "<Border x:Name='focusRing' CornerRadius='8' IsHitTestVisible='False' BorderBrush='{DynamicResource FocusAccent}' BorderThickness='2' Opacity='0'/></Grid>" +
              "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='frame' Property='BorderBrush' Value='#C1CED1D6'/></Trigger>" +
              "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='focusRing' Property='Opacity' Value='1'/></Trigger>" +
              "<Trigger Property='IsPressed' Value='True'><Setter TargetName='frame' Property='Opacity' Value='0.76'/></Trigger>" +
              "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='frame' Property='Opacity' Value='0.58'/></Trigger>" +
              "</ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";
            actionStyle = (Style)XamlReader.Parse(xaml);
        }

        private TextBlock Label(string text, double size, bool bold = false, string color = "#FFFFFF")
        {
            return new TextBlock {
                Text = text ?? "", FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = Paint(color), VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis };
        }

        private static void Put(Canvas canvas, FrameworkElement element, double x, double y, double width, double height)
        {
            element.Width = width; element.Height = height;
            Canvas.SetLeft(element, x); Canvas.SetTop(element, y); canvas.Children.Add(element);
        }

        private Border PanelBox(string color = "#DB141820", double radius = 12)
        {
            return new Border { Background = Paint(color), CornerRadius = new CornerRadius(radius),
                BorderBrush = Paint("#354B505C"), BorderThickness = new Thickness(1) };
        }

        private Button ActionButton(string text, Action click, bool primary = false)
        {
            var button = new Button {
                Content = text, Style = actionStyle, Padding = new Thickness(7,1,7,2), Foreground = Brushes.White,
                Background = primary ? AccentSurface() : (Brush)Paint("#A7212327"),
                BorderBrush = primary ? (Brush)Resources["FocusAccent"] : Paint("#485D6067"),
                FontSize = 17, FontWeight = FontWeights.SemiBold, Cursor = Cursors.Hand,
                HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(button, text);
            button.Click += delegate { Guard(click); };
            return button;
        }

        private Brush AccentSurface()
        {
            string theme = store.GetOption("theme", "red");
            if (theme == "blue") return Gradient("#A961A4BA", "#85234E75", 90);
            if (theme == "gold") return Gradient("#AACA9448", "#885F4129", 90);
            return Gradient("#AADA5764", "#88791C32", 90);
        }

        private void FrostButton(Button button, double x, double y, double width, double height, bool accent)
        {
            Action update = delegate { button.Background = GlassBrush(x,y,width,height,!accent); };
            update(); refreshGlass.Add(update);
            button.BorderBrush = accent ? Paint("#94EEF0F5") : Paint("#56C1C4C8");
            Put(board,button,x,y,width,height);
        }

        private Border FrostPanel(double x, double y, double width, double height, double radius)
        {
            Border panel = PanelBox("#00000000",radius);
            Action update = delegate { panel.Background = GlassBrush(x,y,width,height,true); };
            update(); refreshGlass.Add(update);
            panel.BorderBrush = Gradient("#62D2D4D6","#249A9DA3",80);
            Put(board,panel,x,y,width,height);
            return panel;
        }

        private Brush GlassBrush(double x, double y, double width, double height, bool neutral)
        {
            return Glass.Surface(x, y, width, height, Accent(), neutral, store.GetOption("glass", "clear"));
        }

        private Button GameButton(Game game, Action click)
        {
            Button b = ActionButton(game.Name, click);
            b.Content = Art.Tile(game, true, b); b.Padding = new Thickness(0); b.Tag = game;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.VerticalContentAlignment = VerticalAlignment.Stretch;
            return b;
        }

        private static LinearGradientBrush Gradient(string from, string to, double angle)
        {
            var brush = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(from),
                (Color)ColorConverter.ConvertFromString(to), angle);
            brush.Freeze(); return brush;
        }

        private void DetailBackground(Game g)
        {
            board.Background = Gradient("#1B1C22", ThemeBase(),90);
            sceneImage = new Image { Stretch=Stretch.UniformToFill, IsHitTestVisible=false };
            Put(board,sceneImage,0,0,1280,720);
            var scrim = new LinearGradientBrush();
            scrim.StartPoint = new Point(0,0); scrim.EndPoint = new Point(1,0);
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(207,10,11,14),0));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(158,10,11,14),0.29));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(16,10,11,14),0.66));
            scrim.GradientStops.Add(new GradientStop(Color.FromArgb(0,10,11,14),1));
            scrim.Freeze();
            sceneLeftShade = scrim;
            Put(board,new Border { Background=sceneLeftShade, IsHitTestVisible=false },0,0,1280,720);
            var topShade = new LinearGradientBrush { StartPoint=new Point(0,0), EndPoint=new Point(0,1) };
            topShade.GradientStops.Add(new GradientStop(Color.FromArgb(177,7,9,12),0));
            topShade.GradientStops.Add(new GradientStop(Color.FromArgb(164,7,9,12),0.43));
            topShade.GradientStops.Add(new GradientStop(Color.FromArgb(0,7,9,12),1));
            topShade.Freeze();
            sceneTopShade = topShade;
            sceneBottomShade = Gradient("#000A0B0E","#DE090A0D",90);
            Put(board,new Border { Background=sceneTopShade, IsHitTestVisible=false },0,0,1280,143);
            Put(board,new Border { Background=sceneBottomShade, IsHitTestVisible=false },0,434,1280,286);
            UpdateScene(g);
        }

        private void UpdateScene(Game game)
        {
            var art = artworkReady && store.GetOption("art","on") == "on" ? Art.Hero(game,true) : null;
            var source = FrameWideArtwork(art);
            if (ReferenceEquals(sceneImage.Source,source) && source != null) return;
            sceneImage.Source = source;
            Glass.Prepare(source, sceneLeftShade, sceneTopShade, sceneBottomShade);
            foreach (var update in refreshGlass) update();
        }

        private ImageSource FrameWideArtwork(ImageSource art)
        {
            if (art == null || art.Height <= 0 || art.Width / art.Height < 2.5) return art;
            if (ReferenceEquals(lastWideArtwork, art)) return framedWideArtwork;
            var frame = new Rect(0,0,1280,720);
            var mask = new LinearGradientBrush { MappingMode=BrushMappingMode.Absolute,
                StartPoint=new Point(0,0), EndPoint=new Point(0,1500 * art.Height / art.Width) };
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(36,255,255,255),0));
            mask.GradientStops.Add(new GradientStop(Color.FromArgb(160,255,255,255),0.17));
            mask.GradientStops.Add(new GradientStop(Colors.White,0.37));
            mask.GradientStops.Add(new GradientStop(Colors.White,0.64));
            mask.GradientStops.Add(new GradientStop(Colors.Transparent,1));
            var image = new DrawingGroup { ClipGeometry=new RectangleGeometry(frame), OpacityMask=mask };
            image.Children.Add(new ImageDrawing(art,new Rect(-220,0,1500,1500 * art.Height / art.Width)));
            var composition = new DrawingGroup();
            composition.Children.Add(new GeometryDrawing(Paint(ThemeBase()),null,new RectangleGeometry(frame)));
            composition.Children.Add(image);
            var result = new DrawingImage(composition); result.Freeze();
            lastWideArtwork=art;
            framedWideArtwork=result;
            return result;
        }

        private string ThemeBase()
        {
            switch (store.GetOption("theme", "red"))
            {
                case "blue": return "#101722";
                case "gold": return "#18140F";
                default: return "#161219";
            }
        }

        private void Draw()
        {
            if (pin != null || closing) return;
            first = null; clock = null; searchBox = null; sceneImage = null;
            lastWideArtwork = framedWideArtwork = null;
            refreshGlass.Clear();
            board.Children.Clear();
            string theme = store.GetOption("theme","red");
            Resources["FocusAccent"] = Paint(theme == "blue" ? "#9AE0FF" : theme == "gold" ? "#FFD592" : "#FF8C8E");
            if (screen == Screen.Home || screen == Screen.Detail) DetailBackground(screen == Screen.Detail ? detail : HomeGame());
            else
            {
                Glass.Prepare(null);
                board.Background = Gradient("#202124",ThemeBase(),90);
            }
            Header();
            switch(screen)
            {
                case Screen.Home: DrawHome(); break;
                case Screen.Settings: DrawSettings(); break;
                case Screen.Apps: DrawApps(); break;
                case Screen.Detail: DrawDetail(); break;
                default: DrawLibrary(); break;
            }
            if (screen != Screen.Home)
                Put(board,PadHints(false),44,674,680,31);
            var target = first;
            if (target != null && IsActive)
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate {
                    if (ReferenceEquals(target, first) && target.IsVisible && pin == null && IsActive)
                        target.Focus();
                }));
        }

        private void Header()
        {
            var rail = FrostPanel(322,22,636,52,13);
            AutomationProperties.SetAutomationId(rail,"Top.Glass");
            Put(board,Art.Logo(),43,22,160,43);
            string[] icons = { "home", "library", "heart", "recent", "apps", "settings" };
            Screen active = screen == Screen.Detail ? detailBack : screen;
            if (active == Screen.Vault || active == Screen.VaultAdd) active = Screen.Settings;
            for(int i=0; i<TabPages.Length; i++)
            {
                Screen dest = TabPages[i];
                var b = ActionButton(TabNames[i],delegate { Go(dest); });
                bool selected = dest == active;
                var content = IconLabel(icons[i], TabNames[i],16,selected,selected ? "#FFFFFF" : "#DDDDE0");
                b.Content = content;
                FocusLens(b, content.Children[0], 1.42);
                b.Resources["FocusAccent"] = Brushes.Transparent;
                b.BorderBrush = Brushes.Transparent;
                b.Background = Brushes.Transparent;
                double x = 328 + i*104;
                Put(board,b,x,27,104,42);
                if (selected)
                    Put(board,new Border { Background=(Brush)Resources["FocusAccent"], CornerRadius=new CornerRadius(1),
                        IsHitTestVisible=false },x+42,66,20,2);
            }
            DrawPowerStatus();
        }

        private void DrawPowerStatus()
        {
            var face = new Canvas { IsHitTestVisible=false };
            var shell = new Border { BorderThickness=new Thickness(1), BorderBrush=Paint("#D6E2E9"),
                Background=Paint("#E3161820"),CornerRadius=new CornerRadius(5) };
            Put(face,shell,0,0,55,23);
            batteryFill = new Border { Background=(Brush)Resources["FocusAccent"],Opacity=0.30,CornerRadius=new CornerRadius(2) };
            Put(face,batteryFill,3,3,0,17);
            batteryPercent = Label("",13,true);
            batteryPercent.TextAlignment=TextAlignment.Center;
            Put(face,batteryPercent,0,0,55,23);
            Put(face,new Border { Background=Paint("#D6E2E9"),CornerRadius=new CornerRadius(1) },56,7,2,9);
            battery = face; Put(board,face,1092,37,59,23);
            chargeIndicator = LineIcon("bolt",16,(Brush)Resources["FocusAccent"]);
            Put(board,chargeIndicator,1156,40,16,16);
            clock = Label("",16,false,"#F7F7FB");
            clock.TextAlignment=TextAlignment.Right;
            Put(board,clock,1178,34,54,29);
            UpdatePowerStatus();
        }

        private void UpdatePowerStatus()
        {
            clock.Text = DateTime.Now.ToString("HH:mm",CultureInfo.InvariantCulture);
            var status = Device.ReadBattery();
            battery.Visibility = status.HasValue ? Visibility.Visible : Visibility.Hidden;
            chargeIndicator.Visibility = status.HasValue && status.Value.Charging ? Visibility.Visible : Visibility.Hidden;
            if (!status.HasValue) return;
            batteryPercent.Text = status.Value.Percent.ToString(CultureInfo.InvariantCulture) + "%";
            batteryFill.Width = 49 * status.Value.Percent / 100.0;
        }

        private FrameworkElement LineIcon(string name, double size, Brush ink)
        {
            string path;
            switch(name)
            {
                case "home": path="M2.5,10.5 L12,3 21.5,10.5 M5,9 L5,20 10,20 10,14 14,14 14,20 19,20 19,9"; break;
                case "library": path="M3.5,4.5 H7.5 V20 H3.5 Z M10.5,4.5 H14.5 V20 H10.5 Z M16.5,5.5 L20,4.5 23,19.5 19.5,20 Z"; break;
                case "heart": path="M12,20 L4.4,12.4 C-1,6.8 6.3,-0.1 12,6.9 C17.7,-0.1 25,6.8 19.6,12.4 Z"; break;
                case "recent": path="M3,5 V10 H8 M3.4,9 A9,9 0 1 1 3.7,16 M12,7 V12 L15.5,14"; break;
                case "settings": path="M3,7 H7 M13,7 H21 M3,17 H13 M19,17 H21 M13,7 A3,3 0 1 1 7,7 A3,3 0 1 1 13,7 M19,17 A3,3 0 1 1 13,17 A3,3 0 1 1 19,17"; break;
                case "apps": path="M4,4 H10 V10 H4 Z M14,4 H20 V10 H14 Z M4,14 H10 V20 H4 Z M14,14 H20 V20 H14 Z"; break;
                case "bolt": path="M14,1 L5.5,13 H11 L10,23 19,10 H13 Z"; break;
                case "play": path="M7,4.5 L19,12 7,19.5 Z"; break;
                case "plus": path="M12,4 V20 M4,12 H20"; break;
                case "scan": path="M3,5 V10 H8 M3.5,9 A9,9 0 1 1 4,16"; break;
                default: path="M8,5 L15,12 8,19"; break;
            }
            var glyph = new System.Windows.Shapes.Path { Data=Geometry.Parse(path), Stroke=ink, StrokeThickness=1.65,
                StrokeStartLineCap=PenLineCap.Round, StrokeEndLineCap=PenLineCap.Round, StrokeLineJoin=PenLineJoin.Round };
            if (name == "bolt") glyph.Fill = ink;
            var glyphBox = new Canvas { Width=24,Height=24 }; glyphBox.Children.Add(glyph);
            return new Viewbox { Width=size,Height=size,Child=glyphBox, VerticalAlignment=VerticalAlignment.Center };
        }

        private StackPanel IconLabel(string icon, string text, double size, bool bold, string color)
        {
            var content = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            content.Children.Add(LineIcon(icon,size+2,Paint(color)));
            var caption = Label(text,size,bold,color); caption.Margin=new Thickness(9,0,0,1);
            content.Children.Add(caption); return content;
        }

        internal static void FocusLens(Button button, UIElement artwork, double factor)
        {
            var scale = new ScaleTransform(1,1);
            artwork.RenderTransformOrigin = new Point(0.5,0.5);
            artwork.RenderTransform = scale;
            button.IsKeyboardFocusedChanged += delegate
            {
                double target = button.IsKeyboardFocused ? factor : 1;
                Duration duration = TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? 145 : 0);
                var animation = new DoubleAnimation(target,duration) { EasingFunction=new CubicEase { EasingMode=EasingMode.EaseOut } };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,animation);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty,animation);
            };
        }

        private FrameworkElement PadHints(bool atHome)
        {
            var row = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center,
                IsHitTestVisible=false };
            AddHint(row,"LB / RB","切换页面");
            AddHint(row,"A","确认");
            if (!atHome) AddHint(row,"B","返回");
            return row;
        }

        private void AddHint(StackPanel row, string key, string caption)
        {
            var letter=Label(key,12,true,"#EAEBEC");
            letter.TextAlignment=TextAlignment.Center;
            var cap=new Border { Height=22,MinWidth=22,Padding=key.Length==1 ? new Thickness(0) : new Thickness(5,0,5,0),
                BorderThickness=new Thickness(1),BorderBrush=Paint("#AEBDC0C5"),
                CornerRadius=new CornerRadius(key.Length==1 ? 11 : 4),Child=letter };
            row.Children.Add(cap);
            var label=Label(caption,14,false,"#DCDBDB");
            label.Margin=new Thickness(7,0,23,1); row.Children.Add(label);
        }

        private void Toast(string message)
        {
            ClearToast();
            var text = Label(message,17,true);
            text.TextWrapping = TextWrapping.Wrap;
            notification = PanelBox("#F4222831",10);
            notification.Padding = new Thickness(18,9,18,9); notification.Child = text;
            notification.MaxWidth = 785; notification.HorizontalAlignment=HorizontalAlignment.Center;
            notification.VerticalAlignment=VerticalAlignment.Bottom; notification.Margin=new Thickness(0,0,0,12);
            notification.IsHitTestVisible=false;
            stage.Children.Add(notification);
            toastTimer.Stop(); toastTimer.Start();
        }

        private void ClearToast()
        {
            if (notification == null) return;
            stage.Children.Remove(notification); notification=null;
        }
    }
}
