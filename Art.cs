using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AllyHub
{
    internal static class Art
    {
        private static readonly Dictionary<string, BitmapSource> cache = new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<string> insertionOrder = new Queue<string>();
        private static long cachedBytes;
        private static BitmapSource saturn;
        private static readonly CornerRadius tileCorners = new CornerRadius(8);
        private static readonly string[,] colors = {
            { "#242128", "#4C3540" }, { "#192730", "#344E5E" }, { "#272333", "#4C415B" },
            { "#1D2828", "#354E4A" }, { "#2B2523", "#584439" }, { "#202733", "#39485E" }
        };

        private static Color ColorFrom(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        public static ImageSource Hero(Game g, bool useGameArt)
        {
            if (useGameArt && g != null)
            {
                var hero = FromFile(g.HeroPath, 1920, false);
                if (hero != null) return hero;
            }
            if (saturn == null)
            {
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("AllyHub.PIA08329.jpg"))
                {
                    // This crop of the 2766 × 1364 Cassini mosaic leaves the left side clear for the game title.
                    var original = Decode(source, 2766);
                    saturn = new CroppedBitmap(original, new Int32Rect(62, 210, 1920, 1080));
                    saturn.Freeze();
                }
            }
            return saturn;
        }

        private static BitmapSource Decode(Stream stream, int maxEdge)
        {
            var header = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0];
            int width = header.PixelWidth, height = header.PixelHeight;
            if (width <= 0 || height <= 0 || width > 16384 || height > 16384 || (long)width * height > 36000000)
                return null;
            stream.Position = 0;
            var result = new BitmapImage();
            result.BeginInit();
            result.StreamSource = stream;
            result.CacheOption = BitmapCacheOption.OnLoad;
            if (width >= height && width > maxEdge) result.DecodePixelWidth = maxEdge;
            if (height > width && height > maxEdge) result.DecodePixelHeight = maxEdge;
            result.EndInit();
            result.Freeze();
            return result;
        }

        private static long BitmapBytes(BitmapSource source)
        {
            return source == null ? 0 : (long)source.PixelWidth * source.PixelHeight * Math.Max(4, (source.Format.BitsPerPixel + 7) / 8);
        }

        private static BitmapSource FromFile(string path, int maxEdge, bool exeIcon)
        {
            if (String.IsNullOrWhiteSpace(path)) return null;
            try
            {
                Uri uri;
                if (!Uri.TryCreate(path, UriKind.Absolute, out uri) || !uri.IsFile || uri.IsUnc ||
                    (exeIcon && !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))) return null;
                FileInfo file = new FileInfo(path);
                long limit = exeIcon ? 512L * 1024 * 1024 : 24L * 1024 * 1024;
                if (!file.Exists || file.Length <= 0 || file.Length > limit) return null;
                string key = file.FullName + "|" + file.LastWriteTimeUtc.Ticks + "|" + file.Length + "|" + maxEdge;
                BitmapSource result;
                if (cache.TryGetValue(key, out result)) return result;
                if (exeIcon)
                {
                    using (var icon = System.Drawing.Icon.ExtractAssociatedIcon(path))
                    {
                        if (icon == null) return null;
                        result = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                        result.Freeze();
                    }
                }
                else
                {
                    using (var source = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        result = Decode(source, maxEdge);
                }
                cache.Add(key, result);
                insertionOrder.Enqueue(key);
                cachedBytes += BitmapBytes(result);
                while (cache.Count > 64 || cachedBytes > 32L * 1024 * 1024)
                {
                    string oldest = insertionOrder.Dequeue();
                    cachedBytes -= BitmapBytes(cache[oldest]);
                    cache.Remove(oldest);
                }
                return result;
            }
            catch (Exception ex)
            {
                if (ex is IOException || ex is UnauthorizedAccessException || ex is SecurityException ||
                    ex is ArgumentException || ex is FormatException || ex is NotSupportedException ||
                    ex is ExternalException || ex is InvalidOperationException) return null;
                throw;
            }
        }

        public static BitmapSource Cover(Game g)
        {
            return g == null ? null : FromFile(g.CoverPath, 640, false) ?? FromFile(g.HeroPath, 640, false);
        }

        public static FrameworkElement Tile(Game g, bool caption = true, Button focusOwner = null)
        {
            string title = g.Name ?? "";
            var tile = new Grid { ClipToBounds = true, SnapsToDevicePixels = true };
            var art = FromFile(g.WideCoverPath, 640, false) ?? Cover(g);
            if (art != null && art.PixelWidth < art.PixelHeight)
            {
                var banner = FromFile(g.HeroPath, 640, false);
                if (banner != null && banner.PixelWidth > banner.PixelHeight) art = banner;
            }
            if (art != null)
            {
                bool portrait = art.PixelWidth < art.PixelHeight;
                if (portrait) tile.Children.Add(new Border { CornerRadius = tileCorners, Background = new SolidColorBrush(ColorFrom("#18191D")) });
                var cover = new Border { CornerRadius = tileCorners,
                    Background = new ImageBrush(art) { Stretch = portrait ? Stretch.Uniform : Stretch.UniformToFill } };
                tile.Children.Add(cover);
                if (focusOwner != null) Shell.FocusLens(focusOwner, cover, 1.12);
            }
            else
            {
                uint hash = 2166136261;
                foreach (char c in g.Id ?? title) hash = unchecked((hash ^ c) * 16777619);
                int palette = (int)(hash % (uint)colors.GetLength(0));
                var field = new DrawingGroup();
                using (var dc = field.Open())
                {
                    dc.DrawRectangle(new LinearGradientBrush(ColorFrom(colors[palette, 0]), ColorFrom(colors[palette, 1]), 22),
                        null, new Rect(0, 0, 180, 108));
                    // The two chamfered shapes echo the angles of the Ally Hub mark.
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(15, 225, 229, 235)), null,
                        Geometry.Parse("M44,108 L140,0 163,0 68,108 Z"));
                    dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(10, 225, 229, 235)), null,
                        Geometry.Parse("M84,108 L166,14 180,30 180,43 122,108 Z"));
                }
                field.Freeze();
                tile.Children.Add(new Border { CornerRadius = tileCorners, Background = new DrawingBrush(field) { Stretch = Stretch.Fill } });
                var icon = g.IsSteam ? null : FromFile(g.Executable, 48, true);
                if (icon != null)
                    tile.Children.Add(new Image { Source = icon, Stretch = Stretch.Uniform,
                        Width = 40, Height = 40, Margin = new Thickness(0, 0, 0, caption ? 19 : 0) });
            }
            if (!caption) return tile;
            var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(0, 6, 8, 14), 0.55));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(145, 6, 8, 14), 0.85));
            shade.GradientStops.Add(new GradientStop(Color.FromArgb(209, 6, 8, 14), 1.0));
            tile.Children.Add(new Border { CornerRadius = tileCorners, Background = shade });
            tile.Children.Add(new TextBlock { Text = title, FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI"),
                FontWeight = FontWeights.SemiBold, FontSize = 15, Foreground = Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(11, 0, 10, 8), VerticalAlignment = VerticalAlignment.Bottom });
            return tile;
        }

        public static FrameworkElement Logo()
        {
            var mark = new DrawingGroup();
            using (var draw = mark.Open())
            {
                draw.DrawGeometry(new SolidColorBrush(ColorFrom("#D92D36")), null,
                    Geometry.Parse("M0,30 L14,13 22,22 17,28 14,24 9,30 Z M17,10 L25,1 33,11 26,19 Z"));
                draw.DrawGeometry(new LinearGradientBrush(Colors.White, ColorFrom("#B4BFCE"), 90), null,
                    Geometry.Parse("M20,30 L34,14 48,30 38,30 34,25 30,30 Z"));
            }
            mark.Freeze();
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(new Image { Source = new DrawingImage(mark), Width = 42, Height = 29, Stretch = Stretch.Uniform });
            row.Children.Add(new TextBlock { Text = "Ally Hub", Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI"),
                FontSize = 26, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 2) });
            return new Viewbox { Child = row, Stretch = Stretch.Uniform, StretchDirection = System.Windows.Controls.StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 180, MaxHeight = 48 };
        }
    }
}
