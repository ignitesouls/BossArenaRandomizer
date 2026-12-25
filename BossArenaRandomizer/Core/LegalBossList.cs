using System;
using System.Collections.Generic;
using System.Linq;

namespace BossArenaRandomizer.Core
{
    // Which bosses each arena can get, after the pairing preset, the pairing rules and the selected bosses.
    // For finding pairs that shouldn't be there; those go in Data\PairingRules\Banned pairs.json.
    public static class LegalBossList
    {
        // One block per arena
        public static List<string> Lines(SelectedPairingGraph graph)
        {
            var lines = new List<string>();
            for (int arena = 0; arena < graph.ArenaIds.Length; arena++)
            {
                int[] bosses = graph.BossIndexesByArena[arena];
                lines.Add($"{graph.ArenaNames[arena]} ({graph.ArenaIds[arena]}): {bosses.Length} bosses");
                lines.AddRange(bosses
                    .Select(boss => graph.BossNames[boss])
                    .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                    .Select(name => $"  {name}"));
                lines.Add(string.Empty);
            }

            return lines;
        }

        // A table for a spreadsheet: one row per boss, one column per arena, x where the pair is legal
        public static List<string> Csv(SelectedPairingGraph graph)
        {
            HashSet<int>[] legal = graph.BossIndexesByArena.Select(bosses => bosses.ToHashSet()).ToArray();
            var lines = new List<string>
            {
                string.Join(",", graph.ArenaNames.Select(Quote).Prepend("Arenas").Prepend("Boss"))
            };

            for (int boss = 0; boss < graph.BossIds.Length; boss++)
            {
                List<string> cells = legal.Select(bosses => bosses.Contains(boss) ? "x" : string.Empty).ToList();
                int arenas = cells.Count(cell => cell.Length > 0);
                lines.Add(string.Join(",", cells.Prepend(arenas.ToString()).Prepend(Quote(graph.BossNames[boss]))));
            }

            return lines;
        }

        private static string Quote(string text)
        {
            return text.Contains(',') || text.Contains('"') ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
        }
    }
}
