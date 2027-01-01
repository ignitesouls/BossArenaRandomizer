using System;
using System.Collections.Generic;
using System.Linq;

namespace BossArenaRandomizer.Core
{
    // A boss that can turn into a variant of itself once it's placed, such as Onyx Lord into Alabaster Lord. Chance is
    // the percentage of seeds with that boss where it does; each variant is equally likely. Replacements come from
    // pairing rule files (see PairingRules).
    public sealed record BossReplacement(string BossId, int Chance, IReadOnlyList<(string Id, string Name)> With)
    {
        // The same pairs, some with their boss replaced. They use their own random numbers, one set per arena, so
        // turning this on or off never changes which boss goes where, and editing one boss's variants leaves the
        // other bosses' results alone. replaced: one line for each boss that changed.
        public static List<AssignmentPair> Apply(
            IReadOnlyList<BossReplacement> replacements,
            IReadOnlyList<AssignmentPair> pairs,
            int seed,
            List<string>? replaced = null)
        {
            var byBoss = new Dictionary<string, BossReplacement>(StringComparer.OrdinalIgnoreCase);
            foreach (BossReplacement replacement in replacements)
                byBoss[replacement.BossId] = replacement;

            var result = new List<AssignmentPair>(pairs.Count);
            for (int i = 0; i < pairs.Count; i++)
            {
                AssignmentPair pair = pairs[i];
                var rng = new Random(SeedMix.For(seed, SeedMix.Replacements + i));
                int roll = rng.Next(100);
                if (!byBoss.TryGetValue(pair.BossId.Value, out BossReplacement? replacement) || roll >= replacement.Chance)
                {
                    result.Add(pair);
                    continue;
                }

                var (id, name) = replacement.With[rng.Next(replacement.With.Count)];
                replaced?.Add($"{pair.ArenaName} (ID: {pair.ArenaId}): {pair.BossName} -> {name} (ID: {id})");
                result.Add(new AssignmentPair
                {
                    ArenaId = pair.ArenaId,
                    ArenaName = pair.ArenaName,
                    ArenaRegion = pair.ArenaRegion,
                    BossId = new BossId(id),
                    BossName = name
                });
            }

            return result;
        }
    }
}
