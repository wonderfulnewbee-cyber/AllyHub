using System;
using System.Collections.Generic;
using System.Linq;

namespace AllyHub
{
    internal sealed partial class Shell
    {
        internal static List<Game> MergedCatalog(UserStore data, IEnumerable<Game> installed, IEnumerable<string> localPaths)
        {
            var steam = installed.Where(g => g.IsSteam).OrderBy(g => g.Id, StringComparer.Ordinal).ToList();
            data.RememberSteam(steam);
            var byId = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
            var represented = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Game game in steam)
            {
                byId[game.Id] = game;
                represented.Add(data.CanonicalId(game.Id));
            }
            bool missingOwner = data.HasUnlocatedHiddenSteam();
            foreach (string file in localPaths)
            {
                Game game = Catalog.Local(file);
                if (game == null) continue;
                game.Id = data.CanonicalId(game.Id);
                if (missingOwner && game.Id.StartsWith("local:", StringComparison.Ordinal) &&
                    game.Executable.Replace('/', '\\').IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    !data.IsHidden(game.Id)) continue;
                if (represented.Add(game.Id)) byId.Add(game.Id, game);
            }
            return byId.Values.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                              .ThenBy(g => g.Id, StringComparer.Ordinal).ToList();
        }

        internal static Game RestoreCatalogSelection(UserStore data, List<Game> items, string previous)
        {
            Game exact = items.Find(g => g.Id == previous);
            if (exact != null) return exact;
            string id = data.CanonicalId(previous);
            bool wasLocalPath = previous.StartsWith("local:", StringComparison.Ordinal);
            return items.Find(g => (!g.IsSteam || wasLocalPath) && data.CanonicalId(g.Id) == id);
        }
    }
}
