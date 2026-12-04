using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AllyHub
{
    internal static class CatalogChecks
    {
        private static void Check(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("Catalog check failed: " + what);
        }

        private static string Quote(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
        }

        private static void Manifest(string root, string filenameId, string appId, string name, string folder, bool installed)
        {
            string apps = Path.Combine(root, "steamapps");
            Directory.CreateDirectory(apps);
            if (installed) Directory.CreateDirectory(Path.Combine(apps, "common", folder));
            File.WriteAllText(Path.Combine(apps, "appmanifest_" + filenameId + ".acf"),
                "// comment\nAppState { appid " + Quote(appId) + " name " + Quote(name) +
                " installdir " + Quote(folder) + " StateFlags 4 }");
        }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "AllyCatalogTest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string sd = Path.Combine(root, "SD 空间"), old = Path.Combine(root, "old");
                Manifest(root, "10", "10", "Pirate \"Gold\" // {Edition}", "Space A", true);
                Manifest(sd, "11", "11", "第二款", "Space B", true);
                Manifest(old, "12", "12", "Legacy", "old game", true);
                Manifest(sd, "10", "10", "Duplicate", "duplicate", true);
                Manifest(sd, "228980", "228980", "Steamworks redistributables", "steamworks", true);
                Manifest(sd, "14", "15", "Mismatched ID", "wrong", true);
                Manifest(sd, "18", "18", "Uninstalled", "gone", false);
                Manifest(sd, "19", "19", "Traversal", "..", false);
                string apps = Path.Combine(root, "steamapps");
                File.WriteAllText(Path.Combine(apps, "appmanifest_123.acf"), "AppState { name \"unterminated");
                File.WriteAllText(Path.Combine(apps, "libraryfolders.vdf"), "\"libraryfolders\" { " +
                    "0 { path " + Quote(root) + " apps { 10 123456 } } 1 { path " + Quote(sd) +
                    " } 2 " + Quote(old) + " 3 {path \"X:\\\\disconnected\"} }");
                string cache = Path.Combine(root, "appcache", "librarycache");
                string hash = Path.Combine(cache, "10", "deadbeef"), nested = Path.Combine(cache, "11");
                Directory.CreateDirectory(hash);
                Directory.CreateDirectory(nested);
                string portrait = Path.Combine(hash, "library_600x900.jpg"), hero = Path.Combine(cache, "10_library_hero.jpg");
                string localized = Path.Combine(nested, "library_600x900_schinese.png");
                string wide = Path.Combine(hash, "library_header_schinese.jpg");
                File.WriteAllText(portrait, "");
                File.WriteAllText(wide, "");
                File.WriteAllText(hero, "");
                File.WriteAllText(localized, "");
                List<Game> games = Catalog.ScanSteamAt(root);
                Check(games.Count == 3, "new and legacy library folders, stale media, manifest validation and deduplication");
                Game game = games.Single(g => g.Id == "10");
                Check(game.Name == "Pirate \"Gold\" // {Edition}" && game.IsSteam, "quoted UTF-8 KeyValues strings");
                Check(game.CoverPath == portrait && game.HeroPath == hero && game.WideCoverPath == wide, "separate portrait, landscape and hero artwork");
                Check(games.Single(g => g.Id == "11").CoverPath == localized, "localized artwork");
                Check(games.Single(g => g.Id == "12").InstallDir == Path.Combine(old, "steamapps", "common", "old game"), "legacy install root");
                Check(Catalog.ScanSteamAt(null).Count == 0, "missing Steam client");
                string local = System.Reflection.Assembly.GetExecutingAssembly().Location;
                if (Path.GetExtension(local).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    Game manual = Catalog.Local(local);
                    Check(manual != null && !manual.IsSteam && manual.Executable == local, "local EXE");
                    Check(manual.Id == Catalog.Local(Path.Combine(Path.GetDirectoryName(local), ".", Path.GetFileName(local))).Id,
                          "stable local ID");
                    using (var session = new PlaySession(manual, Process.GetCurrentProcess()))
                    {
                        Check(session.Started && !session.HasEnded(), "live local process");
                        session.Dispose();
                        Check(session.HasEnded(), "release local process handle");
                    }
                }
                Check(Catalog.Local(portrait) == null && Catalog.Local(Path.Combine(root, "absent.exe")) == null, "invalid EXE");
                try
                {
                    Catalog.Launch(new Game { IsSteam = true, Id = "1/../../" });
                    throw new InvalidOperationException("Invalid AppID was accepted");
                }
                catch (ArgumentException) { }
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
