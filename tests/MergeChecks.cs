using System;
using System.IO;
using System.Linq;

namespace AllyHub
{
    internal static class MergeChecks
    {
        private static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException("Catalog merge: " + label);
        }

        private static string FileAt(string root, string relative)
        {
            string path = Path.Combine(root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "");
            return path;
        }

        public static void Run()
        {
            string root = Path.Combine(Path.GetTempPath(), "AllyHubMerge-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string dir = Path.Combine(root, "steamapps", "common", "Game");
                string exe = FileAt(dir, @"bin\client.exe");
                string sibling = FileAt(dir + " Two", "other.exe");
                string alternate = FileAt(dir, @"alternate\another.exe");
                string profile = Path.Combine(root, "profile");
                var store = new UserStore(profile);
                store.SetPin("102039");
                var steam = new Game { Id = "9090", IsSteam = true, InstallDir = dir, Name = "Steam title" };
                var installed = new[] { steam };
                var offline = new Game[0];
                var local = Catalog.Local(exe);
                store.AddLocal(exe); store.AddLocal(sibling);
                store.Hide(local.Id); store.MarkPlayed(local.Id);
                DateTime played = store.LastPlayed(local.Id);
                store.ToggleFavorite(steam.Id);
                var items = Shell.MergedCatalog(store, installed, store.LocalPaths());
                Check(items.Count == 2 && items.Contains(steam), "one card for a Steam game and nested executable");
                Check(store.IsHidden(steam.Id) && store.IsHidden(local.Id) && store.IsFavorite(local.Id) &&
                      store.LastPlayed(steam.Id) == played, "migrate old state with OR and latest timestamp");
                Check(!store.IsHidden(Catalog.Local(sibling).Id), "directory prefix respects segment boundaries");

                store = new UserStore(profile);
                items = Shell.MergedCatalog(store, offline, store.LocalPaths());
                var fallback = items.Single(g => g.Executable == exe);
                Check(!fallback.IsSteam && store.IsHidden(fallback.Id) && fallback.Id == steam.Id, "offline hidden local launch target");
                store.AddLocal(alternate);
                var added = Catalog.Local(alternate);
                Check(store.IsHidden(added.Id), "previously unknown EXE in a hidden Steam folder stays hidden offline");
                items = Shell.MergedCatalog(store, offline, store.LocalPaths());
                Check(items.Count == 2 && items.Count(g => !store.IsHidden(g.Id)) == 1, "multiple offline EXEs share one card");
                store.Unhide(fallback.Id);
                store = new UserStore(profile);
                items = Shell.MergedCatalog(store, installed, store.LocalPaths());
                Check(items.Count == 2 && items.Contains(steam) && !store.IsHidden(local.Id) && !store.IsHidden(added.Id),
                      "vault unhide survives reconnect for all aliases");
                store.Hide(steam.Id);
                var shared = new Game { Id = "9999", Name = "Shared installation", InstallDir = dir, IsSteam = true };
                items = Shell.MergedCatalog(store, new[] { shared, steam }, store.LocalPaths());
                Check(items.Count == 3 && store.IsHidden(shared.Id) && store.IsHidden(added.Id),
                      "shared installation retains both Steam cards and suppresses duplicate manual EXEs");
                Check(items.Single(g => g.Id == "9999") == shared && items.Single(g => g.Id == "9090") == steam &&
                      Shell.RestoreCatalogSelection(store, items, "9999") == shared,
                      "original Steam AppIDs survive catalog and detail refresh for URI dispatch");
                Check(Shell.RestoreCatalogSelection(store, items.Where(g => g != shared).ToList(), "9999") == null,
                      "missing Steam app cannot switch to a different Steam launch target");
                File.Delete(exe);
                Check(Shell.MergedCatalog(store, offline, store.LocalPaths()).Single(g => g.Id == steam.Id).Executable == alternate,
                      "remaining alternate becomes available when original EXE disappears");

                var legacy = new UserStore(Path.Combine(root, "legacy"));
                legacy.SetPin("908791"); legacy.Hide("9595"); legacy.AddLocal(alternate);
                Check(Shell.MergedCatalog(legacy, offline, legacy.LocalPaths()).Count == 0, "unmapped legacy hidden Steam identity fails closed");
                steam.Id = "9595";
                items = Shell.MergedCatalog(legacy, installed, legacy.LocalPaths());
                Check(items.Count == 1 && legacy.IsHidden(items[0].Id) && legacy.IsHidden(added.Id), "legacy remount establishes identity");
            }
            finally { Directory.Delete(root, true); }
        }
    }
}
