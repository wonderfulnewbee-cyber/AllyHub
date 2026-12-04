using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace AllyHub
{
    internal static class Glass
    {
        private const int Width = 512, Height = 288, Pad = 12;
        private const double Scale = Width / 1280.0;
        private static ImageSource lastArtwork;
        private static BitmapSource blurred;
        private static bool visible;

        public static void Prepare(ImageSource artwork, Brush leftShade = null, Brush topShade = null, Brush bottomShade = null)
        {
            visible = artwork != null && artwork.Width > 0 && artwork.Height > 0;
            if (!visible || ReferenceEquals(lastArtwork, artwork)) return;

            // Match the hero Image's centered UniformToFill crop in source DIPs.
            double scale = Math.Max(Width / artwork.Width, Height / artwork.Height);
            double sourceWidth = Width / scale, sourceHeight = Height / scale;
            var fill = new ImageBrush(artwork) {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect((artwork.Width - sourceWidth) / 2, (artwork.Height - sourceHeight) / 2, sourceWidth, sourceHeight),
                ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(Pad, Pad, Width, Height),
                TileMode = TileMode.FlipXY, Stretch = Stretch.Fill
            };
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(fill, null, new Rect(0, 0, Width + 2 * Pad, Height + 2 * Pad));
                dc.DrawRectangle(leftShade, null, new Rect(Pad, Pad, Width, Height));
                dc.DrawRectangle(topShade, null, new Rect(Pad, Pad, Width, 143 * Scale));
                dc.DrawRectangle(bottomShade, null, new Rect(Pad, Pad + 434 * Scale, Width, 286 * Scale));
            }
            // The mirrored margin supplies real edge colors to the blur kernel.
            visual.Effect = new BlurEffect { KernelType = KernelType.Gaussian, Radius = 4.8, RenderingBias = RenderingBias.Quality };
            var rendered = new RenderTargetBitmap(Width + 2 * Pad, Height + 2 * Pad, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(visual);
            rendered.Freeze();
            var crop = new CroppedBitmap(rendered, new Int32Rect(Pad, Pad, Width, Height));
            crop.Freeze();
            blurred = crop;
            lastArtwork = artwork;
        }

        private static Color Tint(Color color, double intensity, byte alpha)
        {
            return Color.FromArgb(alpha, (byte)(color.R * intensity), (byte)(color.G * intensity), (byte)(color.B * intensity));
        }

        public static Brush Surface(double x, double y, double w, double h, string accent, bool neutral, string density)
        {
            if (w <= 0 || h <= 0) return Brushes.Transparent;
            var bounds = new Rect(0, 0, w, h);
            bool hasArt = visible && blurred != null;
            int tintStrength = density == "dense" ? 62 : density == "balanced" ? 32 : 0;
            var layers = new DrawingGroup();
            using (var dc = layers.Open())
            {
                if (hasArt)
                {
                    var crop = new ImageBrush(blurred) {
                        ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(x * Scale, y * Scale, w * Scale, h * Scale),
                        Stretch = Stretch.Fill, Opacity = 0.69
                    };
                    dc.DrawRectangle(crop, null, bounds);
                }
                var tint = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                if (neutral)
                {
                    tint.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(111+tintStrength), 15, 18, 23), 0));
                    tint.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(116+tintStrength), 10, 13, 19), 0.48));
                    tint.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(123+tintStrength), 9, 11, 15), 1));
                }
                else
                {
                    Color hue = String.IsNullOrEmpty(accent) ? Color.FromRgb(199, 56, 63) : (Color)ColorConverter.ConvertFromString(accent);
                    tint.GradientStops.Add(new GradientStop(Tint(hue, 0.96, (byte)(132+tintStrength)), 0));
                    tint.GradientStops.Add(new GradientStop(Tint(hue, 0.70, (byte)(139+tintStrength)), 0.5));
                    tint.GradientStops.Add(new GradientStop(Tint(hue, 0.48, (byte)(152+tintStrength)), 1));
                }
                dc.DrawRectangle(tint, null, bounds);

                // The sheen is confined to the glass surface; its edge follows the host border.
                var sheen = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.18, 1) };
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(27, 244, 248, 255), 0));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(5, 244, 248, 255), 0.35));
                sheen.GradientStops.Add(new GradientStop(Color.FromArgb(0, 244, 248, 255), 0.70));
                dc.DrawRectangle(sheen, null, bounds);
            }
            var brush = new DrawingBrush(layers) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds, Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }
    }
}
