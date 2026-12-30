using BossArenaRandomizer.Core;
using BossArenaRandomizer.Services;

var tests = new (string Name, Action Run)[]
{
    ("Unique assignment when enough bosses are available", UniqueAssignmentWhenEnoughBossesAreAvailable),
    ("Unique assignment can solve required swap", UniqueAssignmentCanSolveRequiredSwap),
    ("Cached pairing assignment can solve required swap", CachedPairingAssignmentCanSolveRequiredSwap),
    ("Same seed replays same assignment", SameSeedReplaysSameAssignment),
    ("Duplicates are balanced when required", DuplicatesAreBalancedWhenRequired),
    ("Preset configuration saves and loads all references", PresetConfigurationRoundTrips),
    ("Clear arena IDs save, reload, and reject duplicates", ClearArenaIdsRoundTrip),
    ("Output failure does not stop the batch", OutputFailureDoesNotStopBatch),
    ("Custom analyze lines save, reload, and match", CustomAnalyzeLinesRoundTrip),
    ("NPC fights get different regular enemies and replay by seed", NpcFightsGetDifferentRegularEnemies),
    ("Pairing rules take pairs out by name, ID and group", PairingRulesTakePairsOut),
    ("An arena can take only certain bosses", ArenaTakesOnlyCertainBosses),
    ("Limits per seed hold and keep every arena filled", LimitsPerSeedHold),
    ("The shipped rule files load and only use known names", ShippedPairingRulesLoad),
    ("Conditional replacements keep the arenas and their chances", ConditionalReplacementsWork)
};

var failures = new List<string>();

foreach (var test in tests)
{
    try
    {
        test.Run();
        Console.WriteLine($"PASS: {test.Name}");
    }
    catch (Exception ex)
    {
        failures.Add($"{test.Name}: {ex.Message}");
        Console.WriteLine($"FAIL: {test.Name}");
        Console.WriteLine(ex.Message);
    }
}

if (failures.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine("Failures:");
    foreach (var failure in failures)
        Console.WriteLine($"- {failure}");

    return 1;
}

return 0;

static void ClearArenaIdsRoundTrip()
{
    string root = Path.Combine(Path.GetTempPath(), "BossArenaRandomizer.Tests", Guid.NewGuid().ToString("N"));

    try
    {
        var repository = new DataRepository(root);
        repository.SaveClearArenaIds(new[] { " 100 ", "200" });

        List<string> loaded = repository.LoadClearArenaIds();
        Assert(loaded.SequenceEqual(new[] { "100", "200" }), "Clear arena IDs should be trimmed and round-trip in order.");

        bool duplicateRejected = false;
        try
        {
            repository.SaveClearArenaIds(new[] { "100", "100" });
        }
        catch (InvalidDataException)
        {
            duplicateRejected = true;
        }

        Assert(duplicateRejected, "Duplicate clear arena IDs should be rejected.");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void CustomAnalyzeLinesRoundTrip()
{
    string root = Path.Combine(Path.GetTempPath(), "BossArenaRandomizer.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    try
    {
        var service = new SeedAnalysisService(root);
        Assert(service.GetAnalysisLines().Count == OMotherCheck.DefaultInvalidPhrases.Count,
            "Missing custom data should load the built-in invalid lines.");

        List<string> saved = service.SaveAnalysisLines(new[]
        {
            "  Custom forbidden placement  ",
            "custom forbidden placement",
            ""
        });
        Assert(saved.Count == 1, "Blank and duplicate invalid lines should be removed.");
        Assert(saved[0] == "Custom forbidden placement", "Invalid lines should be trimmed.");

        var reloaded = new SeedAnalysisService(root);
        Assert(reloaded.GetAnalysisLines().SequenceEqual(saved), "Saved invalid lines should reload from JSON.");

        List<SeedCheckResult> results = reloaded.RunSelectedChecks(
            "Prefix CUSTOM FORBIDDEN PLACEMENT suffix",
            new[] { "seed-validity" });
        Assert(results.Count == 1 && !results[0].Passed,
            "Custom invalid lines should match spoiler text case-insensitively.");

        List<CustomSeedCheckDefinition> customChecks = reloaded.SaveCustomChecks(new[]
        {
            new CustomSeedCheckDefinition
            {
                Name = "Forbidden Boss Placement",
                SearchText = "Forbidden boss line",
                MatchOutcome = CustomSeedCheckOutcomes.Invalid
            },
            new CustomSeedCheckDefinition
            {
                Name = "Required Reward",
                SearchText = "Required reward line",
                MatchOutcome = CustomSeedCheckOutcomes.Valid
            }
        });
        Assert(customChecks.Count == 2, "Complete custom tests should be saved.");

        var customReloaded = new SeedAnalysisService(root);
        List<CheckOption> options = customReloaded.GetAvailableCheckOptions();
        Assert(options.Count == 4, "Two defaults and two custom tests should be available.");
        Assert(options.Any(x => x.Name == "Double Great Runes"),
            "Double Great Runes should remain a default check.");
        Assert(options.Any(x => x.Name == "O Mother"),
            "O Mother should remain a default check.");

        string invalidId = options.Single(x => x.Name == "Forbidden Boss Placement").Id;
        string validId = options.Single(x => x.Name == "Required Reward").Id;
        List<SeedCheckResult> customResults = customReloaded.RunSelectedChecks(
            "FORBIDDEN BOSS LINE\nRequired reward line",
            new[] { invalidId, validId });
        Assert(!customResults.Single(x => x.CheckId == invalidId).Passed,
            "An invalid-if-found custom test should fail when its line is present.");
        Assert(customResults.Single(x => x.CheckId == validId).Passed,
            "A valid-only-if-found custom test should pass when its line is present.");

        List<SeedCheckResult> missingRequired = customReloaded.RunSelectedChecks(
            "No matching content",
            new[] { validId });
        Assert(!missingRequired[0].Passed,
            "A valid-only-if-found custom test should fail when its line is absent.");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void PresetConfigurationRoundTrips()
{
    string root = Path.Combine(Path.GetTempPath(), "BossArenaRandomizer.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    try
    {
        var service = new PresetService(root);
        string fileName = service.SaveConfiguration("DLC Bananza", new PresetConfiguration
        {
            RandoOptionsPreset = "DLC Options",
            ArenaPreset = "DLC Arenas.json",
            BossPreset = "DLC Bosses.json",
            PairingPreset = "DLC Pairings.json",
            ClearArenasEnabled = true,
            ClearArenaReplacementId = "9999999",
            RandomizeRegularEnemiesToNpcFights = true
        });

        PresetConfiguration loaded = service.LoadConfiguration(fileName);
        Assert(fileName == "DLC Bananza.json", "Configuration should use the requested name.");
        Assert(loaded.RandoOptionsPreset == "DLC Options", "Rando Options reference should round-trip.");
        Assert(loaded.ArenaPreset == "DLC Arenas.json", "Arena reference should round-trip.");
        Assert(loaded.BossPreset == "DLC Bosses.json", "Boss reference should round-trip.");
        Assert(loaded.PairingPreset == "DLC Pairings.json", "Pairing reference should round-trip.");
        Assert(loaded.ClearArenasEnabled == true, "Clear Arenas should round-trip.");
        Assert(loaded.ClearArenaReplacementId == "9999999", "Clear arena replacement ID should round-trip.");
        Assert(loaded.RandomizeRegularEnemiesToNpcFights, "NPC fights option should round-trip.");

        service.SaveConfiguration("DLC Bananza", new PresetConfiguration
        {
            RandoOptionsPreset = loaded.RandoOptionsPreset,
            ArenaPreset = loaded.ArenaPreset,
            BossPreset = loaded.BossPreset,
            PairingPreset = loaded.PairingPreset,
            ClearArenasEnabled = false,
            ClearArenaReplacementId = loaded.ClearArenaReplacementId
        });
        PresetConfiguration disabled = service.LoadConfiguration(fileName);
        Assert(disabled.ClearArenasEnabled == false, "Clear Arenas disabled state should round-trip.");

        string duplicate = service.DuplicateConfiguration(fileName, "DLC Bananza Copy");
        Assert(service.ConfigurationExists(duplicate), "Duplicated configuration should exist.");

        string renamed = service.RenameConfiguration(duplicate, "DLC Bananza Renamed");
        Assert(!service.ConfigurationExists(duplicate), "Original duplicate name should be removed after rename.");
        Assert(service.ConfigurationExists(renamed), "Renamed configuration should exist.");

        service.DeleteConfiguration(renamed);
        Assert(!service.ConfigurationExists(renamed), "Deleted configuration should no longer exist.");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void OutputFailureDoesNotStopBatch()
{
    string root = Path.Combine(Path.GetTempPath(), "BossArenaRandomizer.Tests", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(root);

    try
    {
        string optionsPath = Path.Combine(root, "options.randomizeopt");
        File.WriteAllText(optionsPath, string.Empty);

        var data = BuildData(arenaCount: 2, bossCount: 2);
        var validator = BuildEverythingValidator(data.Arenas, data.Bosses);
        var writer = new FailFirstAssignmentWriter();
        var service = new GenerationService(
            _ => new TestProjectPaths(optionsPath),
            new TestPairingPresetLoader(validator),
            writer,
            new UniformityReporter(),
            new GenerationDisplayBuilder());

        GenerationResult result = service.Generate(new GenerationRequest
        {
            Arenas = data.Arenas,
            Bosses = data.Bosses,
            SelectedArenaIds = data.Arenas.Values.Select(x => x.id).ToList(),
            SelectedBossIds = data.Bosses.Values.Select(x => x.id).ToList(),
            BasePath = root,
            OutputFolderPath = root,
            SelectedOptionsPreset = "options",
            SelectedPairingPreset = "everything.json",
            SeedCount = 2,
            ReplaySeed = 100,
            WriteOutputFiles = true
        });

        Assert(result.Success, "Batch should succeed when at least one output is written.");
        Assert(result.BatchResults.Count == 2, "Both seeds should have a batch result.");
        Assert(!result.BatchResults[0].Success, "First output should report its write failure.");
        Assert(result.BatchResults[1].Success, "Second output should still be generated.");
        Assert(writer.CallCount == 2, "Writer should be called for both seeds.");
    }
    finally
    {
        if (Directory.Exists(root))
            Directory.Delete(root, recursive: true);
    }
}

static void UniqueAssignmentWhenEnoughBossesAreAvailable()
{
    var data = BuildData(arenaCount: 3, bossCount: 3);
    var validator = BuildEverythingValidator(data.Arenas, data.Bosses);

    bool ok = ArenaBossAssigner.TryAssign(
        data.Arenas,
        data.Bosses,
        data.Arenas.Values.Select(a => a.id).ToList(),
        data.Bosses.Values.Select(b => b.id).ToList(),
        validator,
        maxAttempts: 50,
        rng: new Random(12345),
        result: out var result);

    Assert(ok, "Assignment should succeed.");
    Assert(result != null, "Result should be returned.");
    Assert(result!.Assignments.Count == 3, "All arenas should be assigned.");
    Assert(result.Assignments.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3, "Bosses should not duplicate.");
}

static void SameSeedReplaysSameAssignment()
{
    var data = BuildData(arenaCount: 4, bossCount: 4);
    var validator = BuildEverythingValidator(data.Arenas, data.Bosses);
    var selectedArenaIds = data.Arenas.Values.Select(a => a.id).ToList();
    var selectedBossIds = data.Bosses.Values.Select(b => b.id).ToList();

    bool firstOk = ArenaBossAssigner.TryAssign(
        data.Arenas,
        data.Bosses,
        selectedArenaIds,
        selectedBossIds,
        validator,
        maxAttempts: 50,
        rng: new Random(777),
        result: out var first);

    bool secondOk = ArenaBossAssigner.TryAssign(
        data.Arenas,
        data.Bosses,
        selectedArenaIds,
        selectedBossIds,
        validator,
        maxAttempts: 50,
        rng: new Random(777),
        result: out var second);

    Assert(firstOk && secondOk, "Both assignments should succeed.");
    Assert(first != null && second != null, "Both results should be returned.");
    Assert(DictionaryEquals(first!.Assignments, second!.Assignments), "Same seed should produce the same assignment.");
}

static void UniqueAssignmentCanSolveRequiredSwap()
{
    var data = BuildData(arenaCount: 2, bossCount: 2);
    var allowed = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["A1"] = new HashSet<string>(new[] { "B1", "B2" }, StringComparer.OrdinalIgnoreCase),
        ["A2"] = new HashSet<string>(new[] { "B1" }, StringComparer.OrdinalIgnoreCase)
    };
    var validator = new PairingPresetValidator(allowed);

    bool ok = ArenaBossAssigner.TryAssign(
        data.Arenas,
        data.Bosses,
        data.Arenas.Values.Select(a => a.id).ToList(),
        data.Bosses.Values.Select(b => b.id).ToList(),
        validator,
        maxAttempts: 50,
        rng: new Random(1),
        result: out var result);

    Assert(ok, "Assignment should succeed by rematching Arena 1 away from Boss 1.");
    Assert(result != null, "Result should be returned.");
    Assert(result!.Assignments["Arena 2"] == "Boss 1", "Arena 2 must get its only valid boss.");
    Assert(result.Assignments["Arena 1"] == "Boss 2", "Arena 1 should be shifted to Boss 2.");
}

static void CachedPairingAssignmentCanSolveRequiredSwap()
{
    var data = BuildData(arenaCount: 2, bossCount: 2);
    var allowed = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["A1"] = new HashSet<string>(new[] { "B1", "B2" }, StringComparer.OrdinalIgnoreCase),
        ["A2"] = new HashSet<string>(new[] { "B1" }, StringComparer.OrdinalIgnoreCase)
    };
    var validator = new PairingPresetValidator(allowed);
    var cache = IndexedPairingCache.Build(data.Arenas, data.Bosses, validator);

    bool ok = ArenaBossAssigner.TryAssign(
        cache,
        data.Arenas.Values.Select(a => a.id).ToList(),
        data.Bosses.Values.Select(b => b.id).ToList(),
        maxAttempts: 50,
        rng: new Random(1),
        result: out var result);

    Assert(ok, "Cached assignment should succeed by rematching Arena 1 away from Boss 1.");
    Assert(result != null, "Result should be returned.");
    Assert(result!.Assignments["Arena 2"] == "Boss 1", "Arena 2 must get its only valid boss.");
    Assert(result.Assignments["Arena 1"] == "Boss 2", "Arena 1 should be shifted to Boss 2.");
}

static void DuplicatesAreBalancedWhenRequired()
{
    var data = BuildData(arenaCount: 5, bossCount: 2);
    var validator = BuildEverythingValidator(data.Arenas, data.Bosses);

    bool ok = ArenaBossAssigner.TryAssign(
        data.Arenas,
        data.Bosses,
        data.Arenas.Values.Select(a => a.id).ToList(),
        data.Bosses.Values.Select(b => b.id).ToList(),
        validator,
        maxAttempts: 50,
        rng: new Random(2468),
        result: out var result);

    Assert(ok, "Assignment should succeed.");
    Assert(result != null, "Result should be returned.");

    var counts = result!.Assignments.Values
        .GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
        .Select(g => g.Count())
        .OrderBy(x => x)
        .ToList();

    Assert(counts.Count == 2, "Both bosses should be used.");
    Assert(counts[^1] - counts[0] <= 1, "Duplicate use should be balanced.");
}

static (Dictionary<string, ArenaInfo> Arenas, Dictionary<string, BossInfo> Bosses) BuildData(int arenaCount, int bossCount)
{
    var arenas = Enumerable.Range(1, arenaCount)
        .ToDictionary(
            i => $"Arena {i}",
            i => new ArenaInfo
            {
                id = $"A{i}",
                type = 3,
                nightBoss = 0,
                region = 1,
                scaling = i,
                dlc = false
            },
            StringComparer.OrdinalIgnoreCase);

    var bosses = Enumerable.Range(1, bossCount)
        .ToDictionary(
            i => $"Boss {i}",
            i => new BossInfo
            {
                id = $"B{i}",
                type = 3,
                nightBoss = 0,
                region = 1,
                scaling = i,
                dlc = false
            },
            StringComparer.OrdinalIgnoreCase);

    return (arenas, bosses);
}

static PairingPresetValidator BuildEverythingValidator(
    Dictionary<string, ArenaInfo> arenas,
    Dictionary<string, BossInfo> bosses)
{
    var allowed = arenas.Values.ToDictionary(
        arena => arena.id,
        _ => bosses.Values.Select(boss => boss.id).ToHashSet(StringComparer.OrdinalIgnoreCase),
        StringComparer.OrdinalIgnoreCase);

    return new PairingPresetValidator(allowed);
}

static bool DictionaryEquals(Dictionary<string, string> first, Dictionary<string, string> second)
{
    return first.Count == second.Count
        && first.All(pair => second.TryGetValue(pair.Key, out var value)
            && string.Equals(pair.Value, value, StringComparison.OrdinalIgnoreCase));
}

static void NpcFightsGetDifferentRegularEnemies()
{
    var npcFights = new NpcFightEnemies
    {
        NpcFights = new() { ["1"] = "Fight A", ["2"] = "Fight B", ["3"] = "Fight C" },
        RegularEnemies = new() { ["10"] = "Enemy A", ["11"] = "Enemy B", ["12"] = "Enemy C", ["13"] = "Enemy D" }
    };

    Assert(npcFights.Check(new[] { "99" }) == string.Empty, "NPC fights should pass the check.");
    Assert(npcFights.Check(new[] { "2" }) != string.Empty, "An NPC fight that is also an arena should fail the check.");

    for (int seed = 1; seed <= 200; seed++)
    {
        var pairs = npcFights.Place(seed);
        Assert(pairs.Select(p => p.ArenaId.Value).SequenceEqual(new[] { "1", "2", "3" }), "Every NPC fight should be placed once.");
        Assert(pairs.Select(p => p.BossId.Value).Distinct().Count() == 3, "NPC fights should get different enemies.");
        Assert(pairs.All(p => npcFights.RegularEnemies.ContainsKey(p.BossId.Value)), "Enemies should come from the regular enemy list.");
        Assert(npcFights.Place(seed).Select(p => p.BossId.Value).SequenceEqual(pairs.Select(p => p.BossId.Value)), "The same seed should give the same enemies.");
    }

    var inBothLists = new NpcFightEnemies
    {
        NpcFights = new() { ["1"] = "Fight A", ["2"] = "Fight B" },
        RegularEnemies = new() { ["2"] = "Fight B", ["10"] = "Enemy A", ["11"] = "Enemy B" }
    };
    Assert(inBothLists.Check(Array.Empty<string>()) == string.Empty, "An enemy may be in both lists.");
    Assert(Enumerable.Range(1, 200).All(seed => inBothLists.Place(seed).All(p => p.ArenaId.Value != p.BossId.Value)),
        "An NPC fight should never get its own enemy.");

    var tooFew = new NpcFightEnemies
    {
        NpcFights = new() { ["1"] = "Fight A", ["2"] = "Fight B" },
        RegularEnemies = new() { ["10"] = "Enemy A" }
    };
    Assert(tooFew.Check(Array.Empty<string>()) != string.Empty, "Fewer enemies than NPC fights should fail the check.");
}

static void PairingRulesTakePairsOut()
{
    var preset = new PairingPresetValidator(new Dictionary<string, HashSet<string>>
    {
        ["1"] = new HashSet<string> { "10", "11", "12" },
        ["2"] = new HashSet<string> { "10", "11", "12" },
        ["3"] = new HashSet<string> { "10", "11", "12" }
    });
    var database = new Dictionary<string, ArenaInfo>
    {
        ["Arena One"] = new ArenaInfo { id = "1" },
        ["Arena Two"] = new ArenaInfo { id = "2" },
        ["Arena Three"] = new ArenaInfo { id = "3" },
        ["Boss Ten"] = new ArenaInfo { id = "10" },
        ["Boss Eleven"] = new ArenaInfo { id = "11" },
        ["Boss Twelve"] = new ArenaInfo { id = "12" }
    };
    var groups = new Dictionary<string, List<string>>
    {
        ["Big"] = new List<string> { "Boss Ten" },
        ["Wide arenas"] = new List<string> { "arena three" }
    };
    var files = new List<(string Name, PairingRuleFile File)>
    {
        ("Uneven", new PairingRuleFile { Rules = { new PairingRule { Bosses = { "@Big" }, NotIn = { "Arena One", "2" } } } }),
        ("Only wide", new PairingRuleFile { Rules = { new PairingRule { Bosses = { "Boss Eleven" }, OnlyIn = { "@Wide arenas" } } } })
    };

    var report = new List<string>();
    var allowed = PairingRules.Apply(preset, database, files, groups, report).AllowedBossIdsByArenaId;

    Assert(allowed["1"].SetEquals(new[] { "12" }), "Arena 1 should keep only boss 12.");
    Assert(allowed["2"].SetEquals(new[] { "12" }), "Arena 2 should keep only boss 12.");
    Assert(allowed["3"].SetEquals(new[] { "10", "11", "12" }), "Arena 3 should keep every boss.");
    Assert(preset.AllowedBossIdsByArenaId["1"].Count == 3, "The preset itself should not change.");
    Assert(report.Count == 2, "Each rule file should report once.");

    bool unknownFails = false;
    try
    {
        var typo = new List<(string Name, PairingRuleFile File)>
        {
            ("Typo", new PairingRuleFile { Rules = { new PairingRule { Bosses = { "Boss Tne" }, NotIn = { "1" } } } })
        };
        PairingRules.Apply(preset, database, typo, groups, new List<string>());
    }
    catch (InvalidDataException)
    {
        unknownFails = true;
    }
    Assert(unknownFails, "A name that isn't in the database should fail.");
}

static void ArenaTakesOnlyCertainBosses()
{
    var preset = new PairingPresetValidator(new Dictionary<string, HashSet<string>>
    {
        ["1"] = new HashSet<string> { "10", "11", "12", "13" },
        ["2"] = new HashSet<string> { "10", "11", "12", "13" }
    });
    var database = new Dictionary<string, ArenaInfo>
    {
        ["Arena One"] = new ArenaInfo { id = "1" },
        ["Arena Two"] = new ArenaInfo { id = "2" }
    };
    var groups = new Dictionary<string, List<string>>
    {
        ["Major"] = new List<string> { "10", "11", "14" },
        ["Too hard"] = new List<string> { "11" }
    };
    var files = new List<(string Name, PairingRuleFile File)>
    {
        ("Final", new PairingRuleFile
        {
            Rules = { new PairingRule { Bosses = { "@Major" }, Except = { "@Too hard" }, Takes = { "Arena One" } } }
        })
    };

    var allowed = PairingRules.Apply(preset, database, files, groups, new List<string>()).AllowedBossIdsByArenaId;

    Assert(allowed["1"].SetEquals(new[] { "10" }), "Arena 1 should only take boss 10; 14 isn't allowed by the preset.");
    Assert(allowed["2"].Count == 4, "Arena 2 should keep every boss.");
}

static void LimitsPerSeedHold()
{
    // 6 arenas, 12 bosses, and every arena can take every boss. Bosses 10-15 are limited to 2, 16 and 17 to 1.
    var arenas = Enumerable.Range(1, 6).ToDictionary(i => $"Arena {i}", i => new ArenaInfo { id = i.ToString() });
    var bosses = Enumerable.Range(10, 12).ToDictionary(i => $"Boss {i}", i => new BossInfo { id = i.ToString() });
    var bossIds = bosses.Values.Select(b => b.id).ToList();
    var arenaIds = arenas.Values.Select(a => a.id).ToList();
    var validator = new PairingPresetValidator(arenaIds.ToDictionary(id => id, _ => bossIds.ToHashSet()));
    var graph = SelectedPairingGraph.Build(IndexedPairingCache.Build(arenas, bosses, validator), arenaIds, bossIds);

    var files = new List<(string Name, PairingRuleFile File)>
    {
        ("Limits", new PairingRuleFile
        {
            Limits =
            {
                new PairingLimit { Note = "NPCs", Bosses = { "10", "11", "12", "13", "14", "15" }, Max = 2 },
                new PairingLimit { Note = "Cavalry", Bosses = { "16", "17" }, Max = 1 }
            }
        })
    };
    List<BossLimit> limits = PairingRules.Limits(arenas, files, new Dictionary<string, List<string>>());

    int most = 0;
    for (int seed = 1; seed <= 300; seed++)
    {
        bool ok = ArenaBossAssigner.TryAssign(graph, 100, new Random(seed), limits, out var result);
        Assert(ok && result != null, "Every seed should be placed.");
        Assert(result!.AssignmentPairs.Count == 6, "Every arena should have a boss.");

        int[] counts = limits
            .Select(limit => result.AssignmentPairs.Count(pair => limit.BossIds.Contains(pair.BossId.Value)))
            .ToArray();
        Assert(counts[0] <= 2 && counts[1] <= 1, "No seed should go over a limit.");
        most = Math.Max(most, counts[0]);

        ArenaBossAssigner.TryAssign(graph, 100, new Random(seed), limits, out var again);
        Assert(again!.AssignmentPairs.Select(p => p.BossId.Value).SequenceEqual(result.AssignmentPairs.Select(p => p.BossId.Value)),
            "The same seed should give the same bosses.");
    }
    Assert(most == 2, "Seeds should be able to reach a limit.");

    // 4 arenas that can only take bosses 10-13, at most 2 of them: impossible
    var tight = new PairingPresetValidator(arenaIds.Take(4)
        .ToDictionary(id => id, _ => new HashSet<string> { "10", "11", "12", "13" }));
    var tightGraph = SelectedPairingGraph.Build(
        IndexedPairingCache.Build(arenas, bosses, tight), arenaIds.Take(4).ToList(), bossIds);
    Assert(!ArenaBossAssigner.TryAssign(tightGraph, 100, new Random(1), limits, out _), "A limit that can't hold should fail.");
}

static void ShippedPairingRulesLoad()
{
    // The app's Data folder is copied next to the tests
    string dataFolder = Path.Combine(AppContext.BaseDirectory, "Data");
    var (arenas, _) = new DataRepository(AppContext.BaseDirectory).LoadAllArenaBossDatabase();
    List<string> names = PairingRules.Available(dataFolder);
    Assert(names.Count > 0 && arenas.Count > 0, "The rule files and the database should be there.");

    var preset = new PairingPresetValidator(new Dictionary<string, HashSet<string>>());
    PairingRules.Apply(preset, arenas, names, dataFolder, new List<string>());
    PairingRules.Limits(arenas, names, dataFolder);
    Assert(PairingRules.Replacements(arenas, names, dataFolder).Count > 0, "The conditional replacements should load.");
}

static void ConditionalReplacementsWork()
{
    var database = new Dictionary<string, ArenaInfo>
    {
        ["Boss One"] = new ArenaInfo { id = "10" },
        ["Boss Two"] = new ArenaInfo { id = "11" }
    };
    var files = new List<(string Name, PairingRuleFile File)>
    {
        ("Variants", new PairingRuleFile
        {
            Replacements =
            {
                new PairingReplacement { Boss = "Boss One", Chance = 50, With = { ["20"] = "Variant A", ["21"] = "Variant B" } },
                new PairingReplacement { Boss = "Boss Two", Enabled = false, With = { ["22"] = "Never" } }
            }
        })
    };
    List<BossReplacement> replacements = PairingRules.Replacements(database, files, new Dictionary<string, List<string>>());
    Assert(replacements.Count == 1, "A replacement that isn't enabled should be left out.");

    var pairs = new List<AssignmentPair>
    {
        new() { ArenaId = new ArenaId("1"), ArenaName = "Arena 1", ArenaRegion = 1, BossId = new BossId("10"), BossName = "Boss One" },
        new() { ArenaId = new ArenaId("2"), ArenaName = "Arena 2", ArenaRegion = 1, BossId = new BossId("11"), BossName = "Boss Two" }
    };
    var counts = new Dictionary<string, int> { ["10"] = 0, ["20"] = 0, ["21"] = 0 };
    for (int seed = 1; seed <= 4000; seed++)
    {
        List<AssignmentPair> result = BossReplacement.Apply(replacements, pairs, seed);
        Assert(result.Count == 2 && result[0].ArenaId.Value == "1" && result[1].BossId.Value == "11",
            "Only Boss One should ever change, and it should stay in its arena.");
        counts[result[0].BossId.Value]++;
        Assert(result[0].BossId.Value == BossReplacement.Apply(replacements, pairs, seed)[0].BossId.Value,
            "The same seed should give the same variant.");
    }
    Assert(Math.Abs(counts["10"] - 2000) < 250 && Math.Abs(counts["20"] - 1000) < 200 && Math.Abs(counts["21"] - 1000) < 200,
        "Half the seeds should keep the boss, and the rest should be split evenly.");
}

static void Assert(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

sealed class TestProjectPaths : IProjectPaths
{
    private readonly string _optionsPath;

    public TestProjectPaths(string optionsPath)
    {
        _optionsPath = optionsPath;
    }

    public string OptionsPresetPath(string presetName) => _optionsPath;
    public string PairingPresetPath(string presetFileName) => presetFileName;

    public string BuildBatchOutputPath(
        string outputFolderPath,
        string fileNamePattern,
        string selectedOptionsPreset,
        int index,
        int seed) => Path.Combine(outputFolderPath, $"output_{index}_{seed}.randomizeopt");
}

sealed class TestPairingPresetLoader : IPairingPresetLoader
{
    private readonly PairingPresetValidator _validator;

    public TestPairingPresetLoader(PairingPresetValidator validator)
    {
        _validator = validator;
    }

    public PairingPresetValidator Load(string path) => _validator;
}

sealed class FailFirstAssignmentWriter : IAssignmentWriter
{
    public int CallCount { get; private set; }

    public void Write(
        IReadOnlyCollection<AssignmentPair> assignments,
        string outputPath,
        string optionsFilePath,
        int seed,
        bool includeClearArenas,
        string clearArenaReplacementId)
    {
        CallCount++;
        if (CallCount == 1)
            throw new IOException("Simulated write failure.");
    }
}
