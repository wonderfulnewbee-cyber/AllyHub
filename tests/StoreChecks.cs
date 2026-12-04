using System;
using System.IO;
using System.Linq;
using System.Text;

namespace AllyHub
{
    internal static class StoreChecks
    {
        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static void Run()
        {
            string directory = Path.Combine(Path.GetTempPath(), "AllyHubStoreCheck-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                UserStore store = new UserStore(directory);
                Check(!store.HasPin && !store.VerifyPin("123456"), "An empty profile must start locked.");
                Check(store.LastPlayed("test-id") == DateTime.MinValue, "A new title has no play history.");
                Check(store.GetOption("layout", "list") == "list", "Missing option lost its fallback.");
                foreach (string invalid in new string[] { "", "12345", "1234567", "a23456", "\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16" })
                {
                    try { store.SetPin(invalid); }
                    catch (ArgumentException) { continue; }
                    throw new InvalidOperationException("PINs must be six ASCII digits.");
                }
                store.SetPin("001234");
                bool resetRejected = false;
                try { store.SetPin("123456"); }
                catch (InvalidOperationException) { resetRejected = true; }
                Check(resetRejected, "An existing PIN was overwritten.");
                for (int i = 0; i < 4; i++) Check(!store.VerifyPin("888888"), "An incorrect PIN passed.");
                Check(store.VerifyPin("001234"), "The enrolled PIN was rejected.");

                string id = "test-gamename-private";
                store.Hide(id);
                store.ToggleFavorite(id);
                store.MarkPlayed(id);
                DateTime played = store.LastPlayed(id);
                string path = Path.Combine(directory, "test-private-title.exe");
                store.AddLocal(path);
                store.AddLocal(path.ToUpperInvariant());
                store.LocalPaths().Clear();
                store.SetOption("layout", "cards");
                store = new UserStore(directory);
                Check(store.IsHidden(id) && store.IsFavorite(id), "Hidden or favorite flag was lost.");
                Check(store.LastPlayed(id) == played && played.Kind == DateTimeKind.Utc &&
                    played != DateTime.MinValue, "Played time did not round-trip.");
                Check(store.LocalPaths().Count == 1 && store.LocalPaths()[0] == path, "Local path list lost its identity.");
                Check(store.GetOption("layout", "list") == "cards", "Saved option was lost.");
                string profile = Directory.GetFiles(directory).Single();
                byte[] ciphertext = File.ReadAllBytes(profile);
                foreach (Encoding encoding in new Encoding[] { Encoding.UTF8, Encoding.Unicode })
                {
                    string text = encoding.GetString(ciphertext);
                    Check(!text.Contains(id) && !text.Contains("test-private-title") && !text.Contains("001234"),
                        "Profile metadata is visible in the stored bytes.");
                }
                using (File.Open(profile, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    bool writeFailed = false;
                    try { store.Unhide(id); }
                    catch (IOException) { writeFailed = true; }
                    Check(writeFailed && store.IsHidden(id), "Failed save changed privacy state.");
                }
                store.Unhide(id);
                store.ToggleFavorite(id);
                store = new UserStore(directory);
                Check(!store.IsHidden(id) && !store.IsFavorite(id), "Flag removal was lost.");
                for (int i = 0; i < 5; i++)
                {
                    store = new UserStore(directory);
                    Check(!store.VerifyPin("999999"), "An incorrect PIN passed.");
                    if (i < 4) Check(store.RetrySeconds == 0, "Successful authentication did not clear prior failures.");
                }
                store = new UserStore(directory);
                Check(store.RetrySeconds > 0 && !store.VerifyPin("001234"), "Lockout did not survive a restart.");
                File.WriteAllBytes(profile, new byte[] { 1, 2, 3 });
                bool corruptRejected = false;
                try { new UserStore(directory); }
                catch (InvalidDataException) { corruptRejected = true; }
                Check(corruptRejected && File.ReadAllBytes(profile).Length == 3, "Damaged profile failed open.");
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
