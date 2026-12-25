using System;
using System.Collections.Generic;
using System.Linq;

namespace BossArenaRandomizer.Core
{
    // At most Max of these bosses in one seed. Limits come from pairing rule files (see PairingRules).
    public sealed record BossLimit(string Name, IReadOnlySet<string> BossIds, int Max)
    {
        // The bosses to take out of a placement so it fits every limit. Which ones stay is random.
        public static HashSet<string> Over(
            IEnumerable<BossLimit> limits,
            IReadOnlyCollection<AssignmentPair> pairs,
            Random rng)
        {
            var over = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (BossLimit limit in limits)
            {
                // Placements per boss: more than one when a seed repeats bosses
                List<(string Id, int Count, int Tie)> placed = pairs
                    .Where(pair => limit.BossIds.Contains(pair.BossId.Value))
                    .GroupBy(pair => pair.BossId.Value)
                    .Select(group => (Id: group.Key, Count: group.Count(), Tie: rng.Next()))
                    .ToList();
                if (placed.Sum(x => x.Count) <= limit.Max)
                    continue;

                int kept = 0;
                foreach (var boss in placed.OrderBy(x => x.Tie))
                {
                    if (kept + boss.Count <= limit.Max)
                        kept += boss.Count;
                    else
                        over.Add(boss.Id);
                }
            }

            return over;
        }
    }
}
