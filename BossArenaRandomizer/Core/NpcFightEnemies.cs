using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BossArenaRandomizer.Core
{
    // "Randomize Regular Enemies to certain NPC fights". Data\NpcFightEnemies.json lists the NPC fights
    // (the NPCs to replace) and the regular enemies that may replace them, each as "entity ID": "name".
    // Every NPC fight gets a different regular enemy. One that is in both lists never replaces itself. The names are
    // only labels for the spoiler; the IDs are what go in the options file.
    public sealed class NpcFightEnemies
    {
        public const string FileName = "NpcFightEnemies.json";

        public Dictionary<string, string> NpcFights { get; set; } = new();
        public Dictionary<string, string> RegularEnemies { get; set; } = new();

        public static NpcFightEnemies Load()
        {
            string path = ClearArenaIds.ResolveDataPath(FileName);
            return JsonSerializer.Deserialize<NpcFightEnemies>(File.ReadAllText(path))
                ?? throw new InvalidDataException($"{FileName} is empty.");
        }

        // Empty if these NPC fights can be used. taken: the IDs the seed already replaces (the selected arenas, and
        // the clear-arena IDs when those are on), since one spot can't be replaced twice.
        public string Check(IEnumerable<string> taken)
        {
            if (NpcFights.Count == 0)
                return $"{FileName} has no NPC fights.";

            int enemies = RegularEnemies.Keys.Count(id => !NpcFights.ContainsKey(id));
            if (enemies < NpcFights.Count)
                return $"{FileName} needs at least as many regular enemies ({enemies}, without those in the NPC fights) as NPC fights ({NpcFights.Count}).";

            var takenIds = taken.ToHashSet();
            var clashes = NpcFights.Keys.Where(takenIds.Contains).ToList();
            if (clashes.Count > 0)
                return $"These NPC fights are also arenas or clear-arena IDs in this run: {string.Join(", ", clashes.Select(Describe))}.";

            return string.Empty;
        }

        // The seed's NPC fights, as "NPC fight -> regular enemy" pairs. They use their own random numbers, so turning
        // this on or off never changes which boss goes in which arena.
        public List<AssignmentPair> Place(int seed)
        {
            var rng = new Random(SeedMix.For(seed, SeedMix.NpcFights));
            var pool = RegularEnemies.Keys.ToList();
            var pairs = new List<AssignmentPair>();

            foreach (var fight in NpcFights)
            {
                var candidates = pool.Where(id => id != fight.Key).ToList();
                string enemy = candidates[rng.Next(candidates.Count)];
                pool.Remove(enemy);

                pairs.Add(new AssignmentPair
                {
                    ArenaId = new ArenaId(fight.Key),
                    ArenaName = fight.Value,
                    ArenaRegion = 0,
                    BossId = new BossId(enemy),
                    BossName = RegularEnemies[enemy]
                });
            }

            return pairs;
        }

        public static string DisplayLine(AssignmentPair pair) =>
            $"{pair.ArenaName} (ID: {pair.ArenaId}) -> {pair.BossName} (ID: {pair.BossId})";

        private string Describe(string fightId) =>
            NpcFights.TryGetValue(fightId, out string? name) ? $"{name} ({fightId})" : fightId;
    }
}
