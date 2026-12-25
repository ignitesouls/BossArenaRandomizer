using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace BossArenaRandomizer.Core
{
    // Pairing rules: named sets of restrictions applied on top of a pairing preset, so a restriction can be switched
    // on or off in a configuration without editing the preset itself. Each rule file is Data\PairingRules\<name>.json:
    //
    //   {
    //     "Description": "What the rules are for",
    //     "Rules": [
    //       { "Note": "...", "Bosses": [ ... ], "NotIn":  [ arenas ] },   these bosses never go in these arenas
    //       { "Note": "...", "Bosses": [ ... ], "OnlyIn": [ arenas ] },   these bosses go in these arenas only
    //       { "Note": "...", "Bosses": [ ... ], "Takes": [ arenas ] }     these arenas take only these bosses
    //     ],
    //     "Limits": [
    //       { "Note": "...", "Bosses": [ ... ], "Max": 2 }                at most this many of these bosses in one seed
    //     ],
    //     "Replacements": [
    //       { "Boss": "...", "Chance": 50, "With": { "14000680": "Alabaster Lord" } }
    //     ]                                                             once placed, this boss has a 50% chance to turn
    //   }                                                               into one of these enemies (entity ID: name)
    //
    // Every entry is a name from the database (AllArenaBossesDatabase.json), an entity ID, or "@Group" for a list in
    // Data\PairingRules\Groups.json. A rule or limit can also have "Except": bosses to leave out of its "Bosses".
    // A rule can only take pairs away, never add any the preset doesn't allow.
    public sealed class PairingRuleFile
    {
        public string Description { get; set; } = string.Empty;
        public List<PairingRule> Rules { get; set; } = new();
        public List<PairingLimit> Limits { get; set; } = new();
        public List<PairingReplacement> Replacements { get; set; } = new();
    }

    public sealed class PairingRule
    {
        public string Note { get; set; } = string.Empty;
        public List<string> Bosses { get; set; } = new();
        public List<string> Except { get; set; } = new();
        public List<string> NotIn { get; set; } = new();
        public List<string> OnlyIn { get; set; } = new();
        public List<string> Takes { get; set; } = new();
    }

    public sealed class PairingLimit
    {
        public string Note { get; set; } = string.Empty;
        public List<string> Bosses { get; set; } = new();
        public List<string> Except { get; set; } = new();
        public int Max { get; set; } = 1;
    }

    public sealed class PairingReplacement
    {
        public string Boss { get; set; } = string.Empty;
        public int Chance { get; set; } = 50;
        public bool Enabled { get; set; } = true;
        public Dictionary<string, string> With { get; set; } = new();
    }

    public static class PairingRules
    {
        public const string FolderName = "PairingRules";
        public const string GroupsFileName = "Groups.json";

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        // The rule files in a Data folder, by name (without .json), for listing in a window
        public static List<string> Available(string dataFolder)
        {
            string folder = Path.Combine(dataFolder, FolderName);
            if (!Directory.Exists(folder))
                return new List<string>();

            return Directory.GetFiles(folder, "*.json")
                .Select(path => Path.GetFileNameWithoutExtension(path))
                .Where(name => !name.Equals(Path.GetFileNameWithoutExtension(GroupsFileName), StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // The preset with every pair the named rule files forbid taken out. dataFolder is BAR's Data folder.
        // One line per rule file is added to report.
        public static PairingPresetValidator Apply(
            PairingPresetValidator preset,
            IReadOnlyDictionary<string, ArenaInfo> database,
            IEnumerable<string> ruleNames,
            string dataFolder,
            List<string> report)
        {
            List<(string Name, PairingRuleFile File)> files = LoadAll(dataFolder, ruleNames);
            return files.Count == 0
                ? preset
                : Apply(preset, database, files, LoadGroups(dataFolder), report);
        }

        public static PairingPresetValidator Apply(
            PairingPresetValidator preset,
            IReadOnlyDictionary<string, ArenaInfo> database,
            IEnumerable<(string Name, PairingRuleFile File)> ruleFiles,
            IReadOnlyDictionary<string, List<string>> groups,
            List<string> report)
        {
            var allowed = preset.AllowedBossIdsByArenaId.ToDictionary(
                kvp => kvp.Key,
                kvp => new HashSet<string>(kvp.Value, StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
            var resolver = new Resolver(database, groups);

            foreach (var (name, file) in ruleFiles)
            {
                if (file.Rules.Count == 0)
                    continue;

                int removed = 0;
                foreach (PairingRule rule in file.Rules)
                {
                    HashSet<string> bosses = resolver.Ids(rule.Bosses, name);
                    bosses.ExceptWith(resolver.Ids(rule.Except, name));

                    if (rule.NotIn.Count > 0)
                    {
                        HashSet<string> arenas = resolver.Ids(rule.NotIn, name);
                        foreach (string arena in arenas)
                        {
                            if (allowed.TryGetValue(arena, out HashSet<string>? bossIds))
                                removed += bossIds.RemoveWhere(bosses.Contains);
                        }
                    }

                    if (rule.OnlyIn.Count > 0)
                    {
                        HashSet<string> arenas = resolver.Ids(rule.OnlyIn, name);
                        foreach (KeyValuePair<string, HashSet<string>> entry in allowed)
                        {
                            if (!arenas.Contains(entry.Key))
                                removed += entry.Value.RemoveWhere(bosses.Contains);
                        }
                    }

                    if (rule.Takes.Count > 0)
                    {
                        HashSet<string> arenas = resolver.Ids(rule.Takes, name);
                        foreach (string arena in arenas)
                        {
                            if (allowed.TryGetValue(arena, out HashSet<string>? bossIds))
                                removed += bossIds.RemoveWhere(id => !bosses.Contains(id));
                        }
                    }
                }

                report.Add($"Pairing rule '{name}': {removed} boss-arena pairs taken out");
            }

            return new PairingPresetValidator(allowed);
        }

        // The named rule files' limits per seed, for ArenaBossAssigner
        public static List<BossLimit> Limits(
            IReadOnlyDictionary<string, ArenaInfo> database,
            IEnumerable<string> ruleNames,
            string dataFolder)
        {
            return Limits(database, LoadAll(dataFolder, ruleNames), LoadGroups(dataFolder));
        }

        public static List<BossLimit> Limits(
            IReadOnlyDictionary<string, ArenaInfo> database,
            IEnumerable<(string Name, PairingRuleFile File)> ruleFiles,
            IReadOnlyDictionary<string, List<string>> groups)
        {
            var resolver = new Resolver(database, groups);
            var limits = new List<BossLimit>();

            foreach (var (name, file) in ruleFiles)
            {
                foreach (PairingLimit limit in file.Limits)
                {
                    if (limit.Max < 0)
                        throw new InvalidDataException($"Pairing rule '{name}': Max can't be below 0.");

                    HashSet<string> bosses = resolver.Ids(limit.Bosses, name);
                    bosses.ExceptWith(resolver.Ids(limit.Except, name));
                    limits.Add(new BossLimit(string.IsNullOrWhiteSpace(limit.Note) ? name : limit.Note, bosses, limit.Max));
                }
            }

            return limits;
        }

        // The named rule files' conditional replacements, for BossReplacement.Apply. Ones with "Enabled": false are left out.
        public static List<BossReplacement> Replacements(
            IReadOnlyDictionary<string, ArenaInfo> database,
            IEnumerable<string> ruleNames,
            string dataFolder)
        {
            return Replacements(database, LoadAll(dataFolder, ruleNames), LoadGroups(dataFolder));
        }

        public static List<BossReplacement> Replacements(
            IReadOnlyDictionary<string, ArenaInfo> database,
            IEnumerable<(string Name, PairingRuleFile File)> ruleFiles,
            IReadOnlyDictionary<string, List<string>> groups)
        {
            var resolver = new Resolver(database, groups);
            var replacements = new List<BossReplacement>();

            foreach (var (name, file) in ruleFiles)
            {
                foreach (PairingReplacement replacement in file.Replacements.Where(r => r.Enabled))
                {
                    if (replacement.Chance < 0 || replacement.Chance > 100)
                        throw new InvalidDataException($"Pairing rule '{name}': the Chance for '{replacement.Boss}' has to be 0 to 100.");
                    if (replacement.With.Count == 0 || replacement.With.Keys.Any(id => id.Length == 0 || !id.All(char.IsDigit)))
                        throw new InvalidDataException($"Pairing rule '{name}': '{replacement.Boss}' needs entity IDs in With.");

                    foreach (string bossId in resolver.Ids(new[] { replacement.Boss }, name))
                    {
                        replacements.Add(new BossReplacement(
                            bossId,
                            replacement.Chance,
                            replacement.With.Select(enemy => (enemy.Key, enemy.Value)).ToList()));
                    }
                }
            }

            return replacements;
        }

        // Entity IDs of a list written like in a rule file: names, IDs and @Groups. source is named in errors.
        public static HashSet<string> Ids(
            IEnumerable<string> entries,
            IReadOnlyDictionary<string, ArenaInfo> database,
            string dataFolder,
            string source)
        {
            return new Resolver(database, LoadGroups(dataFolder)).Ids(entries, source);
        }

        private static List<(string Name, PairingRuleFile File)> LoadAll(string dataFolder, IEnumerable<string> ruleNames)
        {
            return ruleNames
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Select(name => name.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => (name, Load(dataFolder, name)))
                .ToList();
        }

        public static PairingRuleFile Load(string dataFolder, string name)
        {
            string path = Path.Combine(dataFolder, FolderName, name + ".json");
            if (!File.Exists(path))
                throw new FileNotFoundException($"Pairing rule '{name}' not found. Expected {path}.", path);

            return JsonSerializer.Deserialize<PairingRuleFile>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException($"Pairing rule '{name}' is empty.");
        }

        public static Dictionary<string, List<string>> LoadGroups(string dataFolder)
        {
            string path = Path.Combine(dataFolder, FolderName, GroupsFileName);
            if (!File.Exists(path))
                return new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            var groups = JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path), JsonOptions)
                ?? new Dictionary<string, List<string>>();
            return new Dictionary<string, List<string>>(groups, StringComparer.OrdinalIgnoreCase);
        }

        // Turns names, IDs and @Groups into entity IDs
        private sealed class Resolver
        {
            private readonly Dictionary<string, string> _idsByName;
            private readonly IReadOnlyDictionary<string, List<string>> _groups;

            public Resolver(IReadOnlyDictionary<string, ArenaInfo> database, IReadOnlyDictionary<string, List<string>> groups)
            {
                _idsByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<string, ArenaInfo> entry in database)
                    _idsByName[entry.Key] = entry.Value.id;
                _groups = groups;
            }

            public HashSet<string> Ids(IEnumerable<string> entries, string ruleName)
            {
                var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string entry in entries)
                    Add(entry, ruleName, ids, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                return ids;
            }

            private void Add(string entry, string ruleName, HashSet<string> ids, HashSet<string> openGroups)
            {
                string text = entry.Trim();
                if (text.Length == 0)
                    return;

                if (text.StartsWith('@'))
                {
                    string group = text[1..].Trim();
                    if (!_groups.TryGetValue(group, out List<string>? members))
                        throw new InvalidDataException($"Pairing rule '{ruleName}': there is no group '{group}' in {GroupsFileName}.");
                    if (!openGroups.Add(group))
                        throw new InvalidDataException($"Pairing rule '{ruleName}': group '{group}' contains itself.");

                    foreach (string member in members)
                        Add(member, ruleName, ids, openGroups);

                    openGroups.Remove(group);
                    return;
                }

                if (text.All(char.IsDigit))
                {
                    ids.Add(text);
                    return;
                }

                if (!_idsByName.TryGetValue(text, out string? id))
                    throw new InvalidDataException($"Pairing rule '{ruleName}': '{text}' isn't a name in the database.");
                ids.Add(id);
            }
        }
    }
}
