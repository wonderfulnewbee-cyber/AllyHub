#if ALLYHUB_UI_SMOKE
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        private Int32Rect ScreenBounds(FrameworkElement element)
        {
            Rect bounds = element.TransformToAncestor(stage).TransformBounds(new Rect(element.RenderSize));
            bounds.Intersect(new Rect(0, 0, 1280, 720));
            Expect(!bounds.IsEmpty && bounds.Width >= 10 && bounds.Height >= 10, "control outside the rendered stage");
            return new Int32Rect((int)Math.Ceiling(bounds.X), (int)Math.Ceiling(bounds.Y),
                (int)Math.Floor(bounds.Right) - (int)Math.Ceiling(bounds.Left),
                (int)Math.Floor(bounds.Bottom) - (int)Math.Ceiling(bounds.Top));
        }

        private Int32Rect GlassInterior(string automationId)
        {
            var element = Visuals(board).OfType<FrameworkElement>()
                .SingleOrDefault(e => AutomationProperties.GetAutomationId(e) == automationId);
            Expect(element != null, "missing glass control " + automationId);
            var bounds = ScreenBounds(element);
            return new Int32Rect(bounds.X + 4, bounds.Y + 4, bounds.Width - 8, bounds.Height - 8);
        }

        private byte[] FramePixels()
        {
            LayoutForCheck();
            var frame = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
            frame.Render(stage);
            byte[] pixels = new byte[1280 * 720 * 4];
            frame.CopyPixels(pixels, 1280 * 4, 0);
            return pixels;
        }

        private static string SolidFixtureArt(string directory, string file, Color color)
        {
            byte[] rgba = new byte[32 * 18 * 4];
            for (int i = 0; i < rgba.Length; i += 4)
            {
                rgba[i] = color.B; rgba[i + 1] = color.G; rgba[i + 2] = color.R; rgba[i + 3] = 255;
            }
            var frame = BitmapSource.Create(32, 18, 96, 96, PixelFormats.Bgra32, null, rgba, 32 * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(frame));
            string path = Path.Combine(directory, file);
            using (var output = File.Create(path)) encoder.Save(output);
            return path;
        }

        private static double PixelDifference(byte[] a, byte[] b, Int32Rect patch)
        {
            long total = 0;
            for (int y = patch.Y; y < patch.Y + patch.Height; y++)
                for (int x = patch.X; x < patch.X + patch.Width; x++)
                {
                    int i = 4 * (y * 1280 + x);
                    total += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
                }
            return (double)total / (3 * patch.Width * patch.Height);
        }

        private static void CheckOpaqueFrame(byte[] pixels, string label)
        {
            // WPF rounds some antialiased glyph pixels to alpha 254 even on a solid surface.
            int low = 255, changed = 0, pos = 0;
            for (int i = 3; i < pixels.Length; i += 4)
                if (pixels[i] < 254)
                {
                    changed++;
                    if (pixels[i] < low) { low = pixels[i]; pos = i / 4; }
                }
            Expect(changed == 0, String.Format("nonopaque pixels on {0} (count {1}, minimum {2} at {3},{4})",
                label, changed, low, pos % 1280, pos / 1280));
        }

        private void ChooseAppearance(string button)
        {
            Go(Screen.Settings);
            ClickNamed(board, "外观");
            ClickNamed(board, button);
            Go(Screen.Home);
        }

        private void CheckRenderedGlass(string directory, Game standard, Game secret)
        {
            string warm = SolidFixtureArt(directory, "warm-test.png", Color.FromRgb(255, 168, 3));
            string cool = SolidFixtureArt(directory, "cool-test.png", Color.FromRgb(26, 246, 255));
            string original = standard.HeroPath;
            string originalPrivate = secret.HeroPath;
            try
            {
                standard.HeroPath = warm; Draw();
                byte[] warmOn = FramePixels();
                string[] surfaceIds = { "Top.Glass", "Home.Play", "Home.More" };
                var patches = surfaceIds.Select(GlassInterior).ToArray();
                Go(Screen.Vault);
                byte[] pinOverWarm = FramePixels();
                CheckOpaqueFrame(pinOverWarm, "PIN");
                ClosePin();
                standard.HeroPath = cool; Draw();
                byte[] coolOn = FramePixels();
                Go(Screen.Vault);
                byte[] pinOverCool = FramePixels();
                Expect(pinOverCool.SequenceEqual(pinOverWarm), "PIN pixels reveal underlying game art");
                ClosePin();

                ChooseAppearance("游戏背景，已开启");
                Expect(store.GetOption("art", "on") == "off", "background setting did not turn off");
                byte[] coolOff = FramePixels();
                standard.HeroPath = warm; Draw();
                byte[] warmOff = FramePixels();
                for (int i = 0; i < patches.Length; i++)
                {
                    var patch = patches[i];
                    double art = PixelDifference(coolOn, warmOn, patch);
                    double toggle = PixelDifference(coolOn, coolOff, patch);
                    double residual = PixelDifference(coolOff, warmOff, patch);
                    Console.WriteLine("Glass {0}: alternate art {1:F1}, on/off {2:F1}, art disabled {3:F1}",
                        surfaceIds[i], art, toggle, residual);
                    Expect(art >= 5 && toggle >= 5 && residual == 0,
                        "surface did not follow the background setting: " + surfaceIds[i]);
                }
                ChooseAppearance("冷雾蓝");
                byte[] offBlue = FramePixels();
                Expect(store.GetOption("art", "on") == "off" && store.GetOption("theme", "red") == "blue" &&
                    PixelDifference(warmOff, offBlue, patches[1]) >= 5, "theme with the game background off");
                ChooseAppearance("曜石红");
                ChooseAppearance("游戏背景，已关闭");
                byte[] clear = FramePixels();
                ChooseAppearance("均衡");
                byte[] balanced = FramePixels();
                ChooseAppearance("浓雾");
                byte[] dense = FramePixels();
                Expect(store.GetOption("glass", "clear") == "dense" &&
                    PixelDifference(clear, balanced, patches[0]) >= 3 &&
                    PixelDifference(balanced, dense, patches[0]) >= 3, "the three glass densities render the same");
                ChooseAppearance("通透");
                secret.HeroPath = warm;
                OpenPrivateGame(secret); Back();
                byte[] vaultWarm = FramePixels();
                CheckOpaqueFrame(vaultWarm, "vault");
                secret.HeroPath = cool;
                Inspect(secret); Back();
                byte[] vaultCool = FramePixels();
                // The authorized private tile may display the artwork. Shared chrome and background must stay independent.
                var tile = Visuals(board).OfType<Button>().Single(button => button.Tag == secret);
                var allowed = ScreenBounds(tile);
                // Zero only the tile and the live clock before comparing all shared UI and wallpaper.
                foreach (var mask in new[] { allowed, ScreenBounds(clock) })
                    for (int y = mask.Y; y < mask.Y + mask.Height; y++)
                    {
                        int start = (1280 * y + mask.X) * 4;
                        Array.Clear(vaultWarm, start, mask.Width * 4);
                        Array.Clear(vaultCool, start, mask.Width * 4);
                    }
                Expect(vaultWarm.SequenceEqual(vaultCool), "private hero leaked into the vault backdrop");
                Console.WriteLine("PASS artwork toggles, theme with artwork disabled, opaque PIN and vault backgrounds.");
            }
            finally
            {
                standard.HeroPath = original;
                secret.HeroPath = originalPrivate;
                store.SetOption("art", "on");
                store.SetOption("theme", "red");
                store.SetOption("glass", "clear");
                Go(Screen.Home);
            }
        }
    }
}
#endif
