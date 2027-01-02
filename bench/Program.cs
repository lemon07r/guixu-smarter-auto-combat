using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Loader;
using Guixu.Stage.Combat;
using HarmonyLib;
using SmarterAutoCombat;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;
using Xgame.Infrastructure.Content;
using Xgame.Infrastructure.Modding;

namespace SmarterAutoBench;

internal static partial class Program
{
    private readonly record struct Tier(string Realm, int Stage);
    private static readonly Tier GoldenCore = new("金丹", 5);
    private static readonly Tier LegacyGroupFoe = new("筑基", 8);
    private static readonly string[] GoldenCorePills = { "item.origin_restoring_pill", "item.spirit_returning_pill" };
    private static readonly string[] FoundationPills = { "item.bone_knitting_pill" };
    // These IDs do not exist in the catalog; preserve the historical no-pill setup.
    private static readonly string[] LegacyPills = { "item.healing_pill_t03", "item.spirit_restore_pill_t03" };
    private static readonly string[] BossSpecies =
    {
        "beast.ember_tiger", "beast.pine_heart_owl", "beast.frost_bloom_serpent", "beast.dan_river_gharial"
    };
    // The beasts that gained aimed projectile volleys in 2.3.0.
    private static readonly (string Species, Tier Player)[] VolleySpecies =
    {
        ("beast.quill_boar", new("炼气", 4)), ("beast.sand_lizard", new("炼气", 4)),
        ("beast.lantern_frog", new("筑基", 3)), ("beast.plume_pheasant", new("筑基", 3))
    };

    private sealed record Suite(string Name, int FullSeeds, int QuickSeeds, Tier Player, Tier HumanFoe);
    private static readonly Suite[] Suites =
    {
        new("mirror",   24, 8, GoldenCore,       GoldenCore),
        new("cross",     2, 1, GoldenCore,       GoldenCore),
        // One 金丹 stage of disadvantage; a wider gap largely shut out vanilla in calibration.
        new("underdog", 12, 4, GoldenCore,       new("金丹", 6)),
        new("swarm",     6, 2, GoldenCore,       new("筑基", 8)),
        new("group3",    6, 2, GoldenCore,       LegacyGroupFoe),
        new("boss",      3, 1, new("金丹", 2),  new("金丹", 1)),
        // Only runs when named with --suite.
        new("volley",    6, 2, new("筑基", 1),  new("筑基", 1))
    };

    private const int DefaultSeedBase = 10001;
    private sealed record Options(HashSet<string> Selected, int? Seeds, int SeedBase,
        bool Quick, string? CsvPath, bool SmartOnly, bool Legacy, bool SelfTest, bool PetBench, bool PetSweep, bool Help, string Loadout, bool Unpatched);
    private sealed record Matchup(string Foe, BattleBenchSlot[] Slots);
    private readonly record struct FightStats(bool Won, double Seconds, double HpPct, double FocusPct,
        double EnemyHpPct, int Kills, int PillsTaken);

    private static int Main(string[] args)
    {
        string gameDir = Environment.GetEnvironmentVariable("GUIXU_GAME_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/Steam/steamapps/common/GuixuMortalRealm");
        string pckPath = Path.Combine(gameDir, "GuixuMortalRealm.pck");
        string modDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../mod"));

        if (args.Contains("--check-refs"))
        {
            var paths = args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToArray();
            return GuixuBench.ReferenceCheck.Run(paths[0], paths.Skip(1).SelectMany(dir => Directory.GetFiles(Path.Combine(dir, "code"), "*.dll")).ToArray()) ? 0 : 1;
        }

        if (args.Contains("--verify-loader"))
        {
            return VerifyHotkeyParsing()
                && GuixuBench.LoaderCheck.Run(args.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).DefaultIfEmpty(modDir).ToArray(), gameDir, out _) ? 0 : 1;
        }

        Options options;
        try
        {
            options = ParseOptions(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine(ex.Message);
            PrintUsage();
            return 2;
        }
        if (options.Help)
        {
            PrintUsage();
            return 0;
        }

        Console.WriteLine($"Loading content from {pckPath}...");
        var sw = Stopwatch.StartNew();
        using var pck = new PckContentFileSystem(pckPath);
        var problems = new List<ContentProblem>();
        var catalog = new JsonContentCatalog("content", pck, problems: problems);
        Console.WriteLine($"Loaded content v{catalog.ContentVersion} in {sw.Elapsed.TotalSeconds:F2}s (problems: {problems.Count}).");
        if (problems.Count > 0)
        {
            foreach (var p in problems.Take(10))
            {
                Console.Error.WriteLine($"CONTENT PROBLEM: {p}");
            }
            if (options.SelfTest)
            {
                return 3;
            }
        }

        // Apply combat patches once, then toggle ModConfig.Current.Enabled for clean A/B comparisons.
        // --unpatched leaves the game alone, to prove that the disabled mod plays exactly like it.
        if (!options.Unpatched)
        {
            var harmony = new Harmony("smarter.auto_combat.bench");
            SmartCombatPatches.Apply(harmony);
            SmartTaming.Apply(harmony);
        }

        var schoolKits = BuildKits(catalog, options.Loadout);

        if (options.SelfTest)
            return RunSelfTest(catalog, schoolKits);

        if (options.PetBench || options.PetSweep)
            return PetBench.RunPetBench(catalog, options.Seeds ?? 16, options.SeedBase, options.PetSweep);

        ModConfig.Current.Enabled = true;
        ModConfig.Current.UsePills = true;
        ModConfig.Current.UseTalismans = true;
        ModConfig.Current.AllowAutoFlee = false;

        Console.WriteLine($"Selected {schoolKits.Count} school kits: {string.Join(", ", schoolKits.Select(k => k.Book.Class))}");

        using var csv = options.CsvPath is null ? null : new StreamWriter(options.CsvPath);
        csv?.WriteLine("suite,school,foe,seed,ai,won,seconds,player_hp_pct,player_mp_pct,enemy_hp_pct_remaining,kills,pills_taken");
        if (options.Legacy)
        {
            RunLegacy(catalog, schoolKits, csv);
        }
        else
        {
            var summaries = new List<(string Name, Comparison Total)>();
            foreach (var suite in Suites.Where(s => options.Selected.Count == 0 ? s.Name != "volley" : options.Selected.Contains(s.Name)))
            {
                summaries.Add((suite.Name, RunSuite(catalog, schoolKits, ForLoadout(suite, options.Loadout), options, csv)));
            }

            Console.WriteLine("\n=== SUMMARY (fights per AI | vanilla | smart | paired wins) ===");
            foreach (var (name, total) in summaries)
                Console.WriteLine($"  {name,-8} | {total.Smart.Count,3} | {total.Format()}");
        }
        return 0;
    }

    private static Options ParseOptions(string[] args)
    {
        var selected = new HashSet<string>(StringComparer.Ordinal);
        int? seeds = null;
        int? seedBase = null;
        string? csvPath = null;
        bool quick = false, smartOnly = false, legacy = false, selfTest = false, petBench = false, petSweep = false, help = false, unpatched = false;
        string loadout = Loadouts[0];
        for (int i = 0; i < args.Length; i++)
        {
            string flag = args[i];
            string Value()
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException($"{flag} requires a value.");
                return args[++i];
            }

            switch (flag)
            {
                case "--suite":
                    foreach (string name in Value().Split(',', StringSplitOptions.TrimEntries))
                    {
                        if (!Suites.Any(s => s.Name == name))
                            throw new ArgumentException($"Unknown suite: '{name}'.");
                        selected.Add(name);
                    }
                    break;
                case "--seeds":
                    if (!int.TryParse(Value(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count < 1)
                        throw new ArgumentException("--seeds must be a positive integer.");
                    seeds = count;
                    break;
                case "--seed-base":
                    if (!int.TryParse(Value(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int first))
                        throw new ArgumentException("--seed-base must be an integer.");
                    seedBase = first;
                    break;
                case "--csv": csvPath = Value(); break;
                case "--loadout":
                    loadout = Value();
                    if (!Loadouts.Contains(loadout)) throw new ArgumentException($"Unknown loadout: '{loadout}'.");
                    break;
                case "--unpatched": unpatched = true; break;
                case "--quick": quick = true; break;
                case "--smart-only": smartOnly = true; break;
                case "--legacy": legacy = true; break;
                case "--self-test": selfTest = true; break;
                case "--pet-bench": petBench = true; break;
                case "--pet-sweep": petSweep = true; break;
                case "--help": case "-h": help = true; break;
                default: throw new ArgumentException($"Unknown flag: '{flag}'.");
            }
        }

        bool customRun = selected.Count > 0 || seeds.HasValue || seedBase.HasValue || quick || smartOnly || unpatched || loadout != Loadouts[0];
        if (selfTest && (customRun || legacy || csvPath is not null))
            throw new ArgumentException("--self-test uses fixed regression cases and cannot be combined with benchmark options.");
        if (legacy && customRun)
            throw new ArgumentException("--legacy preserves historical suites, seeds and A/B runs; only --csv can customize its output.");

        return new Options(selected, seeds, seedBase ?? DefaultSeedBase, quick, csvPath, smartOnly, legacy, selfTest, petBench, petSweep, help, loadout, unpatched);
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Usage: SmarterAutoBench [--suite <name[,name]>] [--quick] [--seeds <N>] " +
            "[--seed-base <int>] [--loadout <name>] [--smart-only] [--unpatched] [--csv <path>]");
        Console.WriteLine($"       SmarterAutoBench --legacy [--csv <path>] | --self-test | --verify-loader | --help\n" +
            $"Suites (default: all at full counts): {string.Join(", ", Suites.Select(s => s.Name))}\n" +
            $"Loadouts: {string.Join(", ", Loadouts)} (default: {Loadouts[0]})\n" +
            $"Seeds are consecutive from --seed-base (default: {DefaultSeedBase}); --seeds overrides full/quick counts.");
    }

    private static Comparison RunSuite(IContentCatalog catalog, List<BattleBenchKit> kits,
        Suite suite, Options options, TextWriter? csv)
    {
        int seedCount = options.Seeds ?? (options.Quick ? suite.QuickSeeds : suite.FullSeeds);
        Console.WriteLine($"\n=== {suite.Name} ({seedCount} seeds per matchup, starting at {options.SeedBase}) ===");
        var total = new Comparison();
        for (int i = 0; i < kits.Count; i++)
        {
            string school = kits[i].Book.Class;
            var perSchool = new Comparison();
            foreach (var matchup in Matchups(suite, kits, i))
            {
                for (int offset = 0; offset < seedCount; offset++)
                {
                    long seed = (long)options.SeedBase + offset;
                    FightStats? vanilla = options.SmartOnly ? null :
                        RunAndWrite(catalog, suite.Name, school, matchup, seed, smart: false, csv);
                    var smart = RunAndWrite(catalog, suite.Name, school, matchup, seed, smart: true, csv);
                    perSchool.Add(vanilla, smart);
                    total.Add(vanilla, smart);
                }
            }
            Console.WriteLine($"  [{school,-8}] {perSchool.Format()}");
        }
        string count = options.SmartOnly ? $"{total.Smart.Count} smart fights" : $"{total.Smart.Count} fights each";
        Console.WriteLine($"  >> TOTAL ({count}) | {total.Format()}");
        return total;
    }

    private static IEnumerable<Matchup> Matchups(Suite suite, List<BattleBenchKit> kits, int playerIndex)
    {
        var kit = kits[playerIndex];
        var player = Human(kit, suite.Player, GoldenCorePills);
        switch (suite.Name)
        {
            case "mirror":
            case "underdog":
                yield return MakeMatchup(kit.Book.Class, player,
                    Human(kit, suite.HumanFoe, GoldenCorePills) with { Name = "MirrorFoe" });
                break;
            case "cross":
                foreach (var foe in kits.Where(k => k.Book.Class != kit.Book.Class))
                    yield return MakeMatchup(foe.Book.Class, player, Human(foe, suite.HumanFoe, GoldenCorePills));
                break;
            case "swarm":
                // Next four distinct schools in ordinal order, wrapping at the end.
                var swarm = Enumerable.Range(1, 4).Select(n => kits[(playerIndex + n) % kits.Count]).ToArray();
                yield return MakeMatchup(string.Join("+", swarm.Select(k => k.Book.Class)), player,
                    swarm.Select(k => Human(k, suite.HumanFoe, FoundationPills)).ToArray());
                break;
            case "group3":
                yield return GroupMatchup(player, suite.HumanFoe);
                break;
            case "volley":
                foreach (var (species, tier) in VolleySpecies)
                    yield return MakeMatchup(species, Human(kit, tier), BeastChief(species));
                break;
            case "boss":
                foreach (string species in suite.Player.Realm == "炼气" ? Array.Empty<string>() : BossSpecies)
                    yield return MakeMatchup(species, player, BeastChief(species));
                var chief = kits[(playerIndex + 1) % kits.Count];
                yield return MakeMatchup($"chief.{chief.Book.Class}", player,
                    Human(chief, suite.HumanFoe) with { Chief = true });
                break;
            default:
                throw new InvalidOperationException($"No matchups defined for suite '{suite.Name}'.");
        }
    }

    private static BattleBenchSlot Human(BattleBenchKit kit, Tier tier, string[]? carry = null) =>
        new()
        {
            Kind = "human", Realm = tier.Realm, Stage = tier.Stage,
            Moves = kit.Moves, Movement = kit.Movement, Guard = kit.Guard, Trait = kit.Trait, Carry = carry
        };

    private static BattleBenchSlot BeastChief(string species) =>
        new() { Kind = "beast", Species = species, Chief = true };

    private static Matchup GroupMatchup(BattleBenchSlot player, Tier foeTier)
    {
        var foe = new BattleBenchSlot
        {
            Kind = "human", Realm = foeTier.Realm, Stage = foeTier.Stage,
            Moves = new[] { "method.spell.sample_fire1_basic", "method.spell.sample_fire1_skill" }
        };
        return MakeMatchup("sample_fire1x3", player, foe, foe, foe);
    }

    private static Matchup MakeMatchup(string label, BattleBenchSlot player, params BattleBenchSlot[] foes)
    {
        var slots = new BattleBenchSlot[8];
        for (int i = 0; i < slots.Length; i++) slots[i] = new BattleBenchSlot { Kind = "empty" };
        slots[0] = player;
        Array.Copy(foes, 0, slots, 4, foes.Length);
        return new Matchup(label, slots);
    }

    private sealed class Tally
    {
        public int Count { get; private set; }
        private int _wins;
        private double _winSeconds, _hpPct, _focusPct, _enemyHpPct;
        private long _pills;

        public void Add(FightStats fight)
        {
            Count++;
            if (fight.Won)
            {
                _wins++;
                _winSeconds += fight.Seconds;
            }
            _hpPct += fight.HpPct;
            _focusPct += fight.FocusPct;
            _enemyHpPct += fight.EnemyHpPct;
            _pills += fight.PillsTaken;
        }

        public string Format()
        {
            if (Count == 0) return "skipped";
            string winTime = _wins == 0 ? "n/a" : FormattableString.Invariant($"{_winSeconds / _wins:F1}s");
            return FormattableString.Invariant($"Win={100.0 * _wins / Count:F1}% WinTime={winTime} HP={_hpPct / Count:F1}% EnemyLeft={_enemyHpPct / Count:F1}% MP={_focusPct / Count:F1}% Pills={(double)_pills / Count:F2}");
        }
    }

    private sealed class Comparison
    {
        private readonly Tally _vanilla = new();
        public Tally Smart { get; } = new();
        private int _smartOnlyWins, _vanillaOnlyWins;

        public void Add(FightStats? vanilla, FightStats smart)
        {
            Smart.Add(smart);
            if (vanilla is not { } baseline) return;
            _vanilla.Add(baseline);
            if (smart.Won && !baseline.Won) _smartOnlyWins++;
            if (baseline.Won && !smart.Won) _vanillaOnlyWins++;
        }

        public string Format()
        {
            string paired = _vanilla.Count == 0 ? "n/a" : $"smart-only={_smartOnlyWins}, vanilla-only={_vanillaOnlyWins}";
            return $"Vanilla: {_vanilla.Format()} | Smart: {Smart.Format()} | Paired wins: {paired}";
        }
    }

    private static void RunLegacy(IContentCatalog catalog, List<BattleBenchKit> schoolKits, TextWriter? csv)
    {
        // Suite 1: 1v1 Mirror Duels (all schools x 5 seeds)
        Console.WriteLine("\n=== SUITE 1: 1v1 Mirror Duels (All Schools x 5 seeds, Golden Core) ===");
        RunLegacySuite(catalog, schoolKits, new[] { 101L, 202L, 303L, 404L, 505L }, "mirror", csv);

        // Suite 2: 1v3 Group Encounters (6 diverse schools x 3 seeds)
        var groupClasses = new HashSet<string>(StringComparer.Ordinal)
            { "sword", "fist", "fire", "ice", "dark", "five" };
        var groupKits = schoolKits.Where(k => groupClasses.Contains(k.Book.Class)).ToList();
        Console.WriteLine("\n=== SUITE 2: 1v3 Group Encounters (6 Schools x 3 seeds, Golden Core vs 3 Foundation foes) ===");
        RunLegacySuite(catalog, groupKits, new[] { 404L, 505L, 808L }, "group3", csv);

        // Suite 3: 1v1 Boss Beast Encounters (6 diverse schools x 3 seeds)
        Console.WriteLine("\n=== SUITE 3: 1v1 Boss Beast Encounters (6 Schools x 3 seeds, Golden Core vs Chief Beast) ===");
        RunLegacySuite(catalog, groupKits, new[] { 606L, 707L, 909L }, "boss", csv);
    }

    private static void RunLegacySuite(IContentCatalog catalog, List<BattleBenchKit> kits,
        long[] seeds, string suite, TextWriter? csv)
    {
        var vanillaAll = new List<FightStats>();
        var smartAll = new List<FightStats>();

        foreach (var kit in kits)
        {
            var player = Human(kit, GoldenCore, LegacyPills);
            var matchup = suite switch
            {
                "mirror" => MakeMatchup(kit.Book.Class, player, player with { Name = "MirrorFoe" }),
                "group3" => GroupMatchup(player, LegacyGroupFoe),
                "boss" => MakeMatchup("beast.ember_tiger", player, BeastChief("beast.ember_tiger")),
                _ => throw new InvalidOperationException($"Unknown legacy suite '{suite}'.")
            };
            var vList = new List<FightStats>();
            var sList = new List<FightStats>();
            foreach (long seed in seeds)
            {
                vList.Add(RunAndWrite(catalog, suite, kit.Book.Class, matchup, seed, smart: false, csv));
                sList.Add(RunAndWrite(catalog, suite, kit.Book.Class, matchup, seed, smart: true, csv));
            }
            vanillaAll.AddRange(vList);
            smartAll.AddRange(sList);

            Console.WriteLine(
                $"  [{kit.Book.Class,-8}] " +
                $"Vanilla: Win={WinPct(vList),5:F0}% Time={vList.Average(x => x.Seconds),5:F1}s HP={vList.Average(x => x.HpPct),4:F0}% MP={vList.Average(x => x.FocusPct),4:F0}% | " +
                $"Smart: Win={WinPct(sList),5:F0}% Time={sList.Average(x => x.Seconds),5:F1}s HP={sList.Average(x => x.HpPct),4:F0}% MP={sList.Average(x => x.FocusPct),4:F0}%");
        }

        Console.WriteLine(
            $"  >> TOTAL ({vanillaAll.Count} fights each) | " +
            $"Vanilla: Win={WinPct(vanillaAll),5:F1}% Time={vanillaAll.Average(x => x.Seconds),5:F1}s HP={vanillaAll.Average(x => x.HpPct),4:F1}% MP={vanillaAll.Average(x => x.FocusPct),4:F1}% | " +
            $"Smart: Win={WinPct(smartAll),5:F1}% Time={smartAll.Average(x => x.Seconds),5:F1}s HP={smartAll.Average(x => x.HpPct),4:F1}% MP={smartAll.Average(x => x.FocusPct),4:F1}%");
    }

    private static double WinPct(List<FightStats> list) => 100.0 * list.Count(x => x.Won) / Math.Max(1, list.Count);

    private static FightStats RunAndWrite(IContentCatalog catalog, string suite, string school,
        Matchup matchup, long seed, bool smart, TextWriter? csv)
    {
        var stats = RunFight(catalog, matchup.Slots, seed, smart);
        if (csv is not null)
        {
            string ai = smart ? "smart" : "vanilla";
            string won = stats.Won ? "true" : "false";
            csv.WriteLine(FormattableString.Invariant($"{CsvCell(suite)},{CsvCell(school)},{CsvCell(matchup.Foe)},{seed},{ai},{won},{stats.Seconds:R},{stats.HpPct:R},{stats.FocusPct:R},{stats.EnemyHpPct:R},{stats.Kills},{stats.PillsTaken}"));
        }
        return stats;
    }

    private static string CsvCell(string value) => value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0
        ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

    // The game's own rule (CombatService.SideOf): driving the foes off or winning on judgment counts too.
    internal static bool SideWon(CombatSnapshot snap, int team) => snap.Status switch
    {
        CombatStatus.Won or CombatStatus.Judged => snap.ResultTeam == team,
        CombatStatus.Fled => snap.ResultTeam is { } left && left != team && snap.Units.Any(u => u.Team == team && !u.Defeated && !u.Fled),
        _ => false
    };

    private static FightStats RunFight(IContentCatalog catalog, BattleBenchSlot[] slots, long seed, bool smart)
    {
        ModConfig.Current.Enabled = smart;
        var fight = BattleBench.Begin(slots, BattleBenchMode.Spar, catalog, seed);
        fight.Session.RunToEnd();

        var snap = fight.Session.Snapshot;
        var playerId = fight.Session.PlayerId!;
        var playerUnit = snap.Units.First(u => u.Id == playerId);
        var enemies = snap.Units.Where(u => u.Team != playerUnit.Team).ToArray();
        bool won = SideWon(snap, playerUnit.Team);
        double hpPct = playerUnit.VitalityCap > 0 ? Math.Max(0.0, 100.0 * playerUnit.Vitality / playerUnit.VitalityCap) : 0.0;
        double focusPct = playerUnit.FocusCap > 0 ? Math.Max(0.0, 100.0 * playerUnit.Focus / playerUnit.FocusCap) : 0.0;
        double enemyCap = enemies.Sum(u => (double)u.VitalityCap);
        double enemyHpPct = enemyCap > 0
            ? Math.Clamp(100.0 * enemies.Sum(u => (double)u.Vitality + u.Shield) / enemyCap, 0.0, 100.0) : 0.0;
        int kills = enemies.Count(u => u.Defeated);
        return new FightStats(won, snap.Seconds, hpPct, focusPct, enemyHpPct, kills, playerUnit.PillsTaken);
    }

    private static bool VerifyHotkeyParsing()
    {
        var defaultHk = new SmarterAutoMod.HotkeyBinding(Godot.Key.F8, false, false, false, "F8");
        var cases = new (string? Input, SmarterAutoMod.HotkeyBinding Expected)[]
        {
            (null, defaultHk),
            ("", defaultHk),
            ("notakey", defaultHk),
            ("123", defaultHk),
            ("F7+F8", defaultHk),
            ("F8", defaultHk),
            ("Ctrl+F8", new(Godot.Key.F8, true, false, false, "Ctrl+F8")),
            ("Shift+F9", new(Godot.Key.F9, false, true, false, "Shift+F9")),
            ("ctrl+shift+c", new(Godot.Key.C, true, true, false, "Ctrl+Shift+C"))
        };

        foreach (var (input, expected) in cases)
        {
            var actual = SmarterAutoMod.ParseHotkey(input);
            if (actual != expected)
            {
                Console.Error.WriteLine($"Hotkey parse mismatch for '{input}': expected {expected}, got {actual}");
                return false;
            }
        }
        Console.WriteLine("Hotkey parsing OK.");
        return true;
    }
}
