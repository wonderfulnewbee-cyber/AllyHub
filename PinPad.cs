using System;
using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace AllyHub
{
    internal sealed class PinPad : UserControl
    {
        private const string Layout = @"
<Grid xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
      xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'
      KeyboardNavigation.TabNavigation='Cycle' KeyboardNavigation.DirectionalNavigation='Cycle'>
    <Grid.Background>
        <LinearGradientBrush StartPoint='0,0' EndPoint='1,1'>
            <GradientStop Color='#1B2734' Offset='0'/>
            <GradientStop Color='#10171F' Offset='.52'/>
            <GradientStop Color='#101317' Offset='1'/>
        </LinearGradientBrush>
    </Grid.Background>
    <Grid.Resources>
        <Style x:Key='KeyButton' TargetType='Button'>
            <Setter Property='Margin' Value='4'/>
            <Setter Property='FontSize' Value='26'/>
            <Setter Property='Foreground' Value='#F4F7FA'/>
            <Setter Property='Background' Value='#232D37'/>
            <Setter Property='BorderBrush' Value='Transparent'/>
            <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
            <Setter Property='Template'>
                <Setter.Value><ControlTemplate TargetType='Button'>
                    <Border x:Name='frame' CornerRadius='7' BorderThickness='2'
                            Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'>
                        <ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='frame' Property='Background' Value='#33414F'/>
                        </Trigger>
                        <Trigger Property='IsKeyboardFocused' Value='True'>
                            <Setter TargetName='frame' Property='BorderBrush' Value='{DynamicResource PinFocus}'/>
                        </Trigger>
                        <Trigger Property='IsPressed' Value='True'>
                            <Setter TargetName='frame' Property='Background' Value='#425363'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value>
            </Setter>
        </Style>
    </Grid.Resources>
    <Grid Width='816' Height='344' VerticalAlignment='Center' HorizontalAlignment='Center'>
        <Grid.ColumnDefinitions>
            <ColumnDefinition Width='350'/><ColumnDefinition Width='92'/><ColumnDefinition/>
        </Grid.ColumnDefinitions>
        <StackPanel Grid.Column='0' VerticalAlignment='Center'>
            <Path Data='M8,11 L8,8 A4,4 0 0 1 16,8 L16,11 M6,11 L18,11 L18,20 L6,20 Z M12,14 L12,17'
                  Stretch='Uniform' Width='32' Height='40' HorizontalAlignment='Left' Stroke='#E6EFF7'
                  StrokeThickness='2' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
            <TextBlock x:Name='Heading' Foreground='#FAFBFC' FontSize='34' FontWeight='SemiBold' Margin='0,23,0,0'/>
            <TextBlock x:Name='Message' FontSize='17' Foreground='#BBC8D5' Margin='0,10,0,0'
                       MinHeight='45' TextWrapping='Wrap'/>
            <UniformGrid x:Name='Slots' Columns='6' Rows='1' Height='28' Width='202'
                         HorizontalAlignment='Left' Margin='0,21,0,0'/>
        </StackPanel>
        <Border Grid.Column='1' Width='1' Height='274' Background='#36424F' HorizontalAlignment='Center'/>
        <UniformGrid Grid.Column='2' x:Name='Keys' Columns='3' Rows='4' Height='294' VerticalAlignment='Center'/>
    </Grid>
</Grid>";

        private readonly UserStore store;
        private readonly bool create;
        private readonly Action success;
        private readonly Action cancel;
        private readonly TextBlock heading;
        private readonly TextBlock message;
        private readonly Border[] slots = new Border[6];
        private readonly Ellipse[] dots = new Ellipse[6];
        private readonly char[] input = new char[6];
        private readonly char[] first = new char[6];
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Button firstButton;
        private readonly Brush accent;
        private static readonly Brush SlotBorder = new SolidColorBrush(Color.FromRgb(128, 147, 162));
        private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(190, 203, 215));
        private static readonly Brush ErrorColor = new SolidColorBrush(Color.FromRgb(255, 143, 140));
        private int count;
        private bool confirming;
        private bool finished;

        public PinPad(UserStore store, bool create, Action success, Action cancel)
        {
            this.store = store;
            this.create = create;
            this.success = success;
            this.cancel = cancel;
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Grid layout = (Grid)XamlReader.Parse(Layout);
            string theme = store.GetOption("theme", "red");
            accent = new SolidColorBrush(theme == "blue" ? Color.FromRgb(141, 210, 249) :
                theme == "gold" ? Color.FromRgb(245, 202, 132) : Color.FromRgb(248, 112, 109));
            layout.Resources["PinFocus"] = accent;
            Content = layout;
            heading = (TextBlock)layout.FindName("Heading");
            message = (TextBlock)layout.FindName("Message");
            UniformGrid row = (UniformGrid)layout.FindName("Slots");
            for (int i = 0; i < slots.Length; i++)
            {
                dots[i] = new Ellipse { Width = 9, Height = 9, Fill = accent };
                slots[i] = new Border { Width = 21, Height = 21, CornerRadius = new CornerRadius(11),
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left,
                    BorderThickness = new Thickness(1.5), Child = dots[i] };
                row.Children.Add(slots[i]);
            }
            UniformGrid keys = (UniformGrid)layout.FindName("Keys");
            foreach (string label in new string[] { "1","2","3","4","5","6","7","8","9","返回","0","删除" })
            {
                Button key = new Button { Content = label, Style = (Style)layout.Resources["KeyButton"] };
                if (label.Length > 1)
                {
                    key.FontSize = 17;
                    key.Background = Brushes.Transparent;
                }
                AutomationProperties.SetName(key, label);
                key.Click += ButtonClick;
                keys.Children.Add(key);
            }
            firstButton = (Button)keys.Children[0];
            timer.Interval = TimeSpan.FromMilliseconds(250);
            timer.Tick += (s, e) => UpdateWait();
            Unloaded += (s, e) => ClearSensitive();
            Prompt();
            DrawSlots();
            if (store.RetrySeconds > 0) UpdateWait();
        }

        public void FocusFirst() { firstButton.Focus(); }

        private void DrawSlots()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                dots[i].Visibility = i < count ? Visibility.Visible : Visibility.Hidden;
                slots[i].BorderBrush = i <= count ? accent : SlotBorder;
            }
        }

        private void Prompt()
        {
            heading.Text = create ? (confirming ? "确认 PIN 码" : "设置 PIN 码") : "解锁隐藏游戏库";
            message.Text = create ? (confirming ? "再次输入刚才的 6 位数字" : "选择一个 6 位数字 PIN 码") : "输入你的 6 位数字 PIN 码";
            message.Foreground = Muted;
        }

        public void ClearSensitive()
        {
            timer.Stop();
            Array.Clear(first, 0, first.Length);
            Array.Clear(input, 0, input.Length);
            confirming = false;
            count = 0;
            DrawSlots();
            Prompt();
        }

        private void Close(Action callback)
        {
            if (finished) return;
            finished = true;
            ClearSensitive();
            callback();
        }

        private void Error(string text) { message.Text = text; message.Foreground = ErrorColor; }

        private void UpdateWait()
        {
            int seconds = store.RetrySeconds;
            if (seconds > 0)
            {
                Error("尝试次数过多，" + seconds + " 秒后可重试");
                if (!timer.IsEnabled) timer.Start();
            }
            else { timer.Stop(); Prompt(); }
        }

        private void DeleteDigit()
        {
            if (count == 0) return;
            input[--count] = '\0';
            DrawSlots();
        }

        private void ButtonClick(object sender, RoutedEventArgs e)
        {
            string label = (string)((Button)sender).Content;
            if (label == "返回") Close(cancel);
            else if (label == "删除") DeleteDigit();
            else AddDigit(label[0]);
        }

        public bool HandleKey(Key key)
        {
            if (key >= Key.D0 && key <= Key.D9) AddDigit((char)('0' + key - Key.D0));
            else if (key >= Key.NumPad0 && key <= Key.NumPad9) AddDigit((char)('0' + key - Key.NumPad0));
            else if (key == Key.Back || key == Key.Delete) DeleteDigit();
            else if (key == Key.Escape) Close(cancel);
            else return false;
            return true;
        }

        private void AddDigit(char digit)
        {
            if (finished) return;
            if (store.RetrySeconds > 0) { UpdateWait(); return; }
            timer.Stop();
            if (count == 0) Prompt();
            input[count++] = digit;
            DrawSlots();
            if (count < input.Length) return;

            if (create && !confirming)
            {
                Array.Copy(input, first, input.Length);
                Array.Clear(input, 0, input.Length);
                count = 0;
                confirming = true;
                DrawSlots();
                Prompt();
                return;
            }
            if (create)
            {
                int difference = 0;
                for (int i = 0; i < input.Length; i++) difference |= input[i] ^ first[i];
                if (difference != 0)
                {
                    ClearSensitive();
                    Error("两次输入不同，请重新设置");
                    return;
                }
            }
            bool accepted;
            try
            {
                if (create) { store.SetPin(new string(input)); accepted = true; }
                else accepted = store.VerifyPin(new string(input));
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is CryptographicException)) throw;
                ClearSensitive();
                Error("无法读写本地资料，请检查磁盘权限后重试");
                return;
            }
            if (accepted) { Close(success); return; }
            ClearSensitive();
            if (store.RetrySeconds > 0) UpdateWait();
            else Error("PIN 码有误，请重试");
        }
    }
}
