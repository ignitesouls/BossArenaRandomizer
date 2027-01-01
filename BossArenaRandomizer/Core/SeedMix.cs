namespace BossArenaRandomizer.Core
{
    // Random numbers for a small part of a seed, such as the NPC fights.
    //
    // .NET's Random gives related numbers for seeds that are close together: from one seed to the next, its first roll
    // always moves by the same step. In seeds numbered one after another, that put the same enemy in the same NPC fight
    // almost 30 times more often than chance. Mixing the seed first makes every seed number unrelated to the next.
    // The placement of the bosses doesn't need it: it makes thousands of rolls, so nothing of this is left at the end.
    public static class SeedMix
    {
        // What the numbers are for. Each use gets its own; Replacements also adds the arena's place in the list.
        public const int NpcFights = 1;
        public const int Replacements = 1000;

        // A seed for Random (the mixing steps of SplitMix64)
        public static int For(int seed, int use)
        {
            unchecked
            {
                ulong x = ((ulong)(uint)use << 32 | (uint)seed) + 0x9E3779B97F4A7C15UL;
                x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                return (int)((x ^ (x >> 31)) & int.MaxValue);
            }
        }
    }
}
