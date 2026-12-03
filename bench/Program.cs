using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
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

internal static class Program
{
    private sealed record FightStats(bool Won, double Seconds, double HpPct, double FocusPct, int Kills);

    private static int Main(string[] args)
    {
        string gameDir = Environment.GetEnvironmentVariable("GUIXU_GAME_DIR")
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local/share/Steam/steamapps/common/GuixuMortalRealm");
        string pckPath = Path.Combine(gameDir, "GuixuMortalRealm.pck");
        string modDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../mod"));

        if (args.Contains("--verify-loader"))
        {
            return VerifyModLoader(modDir, gameDir);
        }

        Console.WriteLine($"Loading content from {pckPath}...");
        var sw = Stopwatch.StartNew();
        using var pck = new PckContentFileSystem(pckPath);
        var problems = new List<ContentProblem>();
        var catalog = new JsonContentCatalog("content", pck, problems: problems);
        Console.WriteLine($"Loaded content v{catalog.ContentVersion} in {sw.Elapsed.TotalSeconds:F2}s.");

        // Apply combat patches once, then toggle ModConfig.Current.Enabled for clean A/B comparisons
        ModConfig.Current.Enabled = true;
        ModConfig.Current.UsePills = true;
        ModConfig.Current.UseTalismans = true;
        ModConfig.Current.AllowAutoFlee = false;
        SmartCombatPatches.Apply(new Harmony("smarter.auto_combat.bench"));

        var kits = BattleBench.Kits(catalog);
        // Pick 1 representative kit per school (prefer vol 2 if available, else vol 1)
        var schoolKits = kits
            .GroupBy(k => k.Book.Class, StringComparer.Ordinal)
            .Select(g => g.OrderByDescending(k => k.Book.Volume).First())
            .OrderBy(k => k.Book.Class, StringComparer.Ordinal)
            .ToList();

        Console.WriteLine($"Selected {schoolKits.Count} school kits: {string.Join(", ", schoolKits.Select(k => k.Book.Class))}");

        // Suite 1: 1v1 Mirror Duels (All 13 schools x 5 seeds)
        Console.WriteLine("\n=== SUITE 1: 1v1 Mirror Duels (All 13 Schools x 5 seeds, Golden Core) ===");
        RunSuite(catalog, schoolKits, seeds: new[] { 101L, 202L, 303L, 404L, 505L }, mode: "1v1");

        // Suite 2: 1v3 Group Encounters (6 diverse schools x 3 seeds)
        var groupClasses = new HashSet<string>(StringComparer.Ordinal)
            { "sword", "fist", "fire", "ice", "dark", "five" };
        var groupKits = schoolKits.Where(k => groupClasses.Contains(k.Book.Class)).ToList();
        Console.WriteLine("\n=== SUITE 2: 1v3 Group Encounters (6 Schools x 3 seeds, Golden Core vs 3 Foundation foes) ===");
        RunSuite(catalog, groupKits, seeds: new[] { 404L, 505L, 808L }, mode: "1v3");

        // Suite 3: 1v1 Boss Beast Encounters (6 diverse schools x 3 seeds)
        Console.WriteLine("\n=== SUITE 3: 1v1 Boss Beast Encounters (6 Schools x 3 seeds, Golden Core vs Chief Beast) ===");
        RunSuite(catalog, groupKits, seeds: new[] { 606L, 707L, 909L }, mode: "boss");

        return 0;
    }

    private static void RunSuite(IContentCatalog catalog, List<BattleBenchKit> kits, long[] seeds, string mode)
    {
        var vanillaAll = new List<FightStats>();
        var smartAll = new List<FightStats>();

        foreach (var kit in kits)
        {
            var vList = new List<FightStats>();
            var sList = new List<FightStats>();
            foreach (long seed in seeds)
            {
                ModConfig.Current.Enabled = false;
                vList.Add(RunFight(catalog, kit, seed, mode));

                ModConfig.Current.Enabled = true;
                sList.Add(RunFight(catalog, kit, seed, mode));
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

    private static FightStats RunFight(IContentCatalog catalog, BattleBenchKit kit, long seed, string mode)
    {
        var slots = new BattleBenchSlot[8];
        for (int i = 0; i < 8; i++) slots[i] = new BattleBenchSlot { Kind = "empty" };

        slots[0] = new BattleBenchSlot
        {
            Kind = "human",
            Realm = "金丹",
            Stage = 5,
            Moves = kit.Moves,
            Movement = kit.Movement,
            Guard = kit.Guard,
            Trait = kit.Trait,
            Carry = new[] { "item.healing_pill_t03", "item.spirit_restore_pill_t03" }
        };

        if (mode == "1v1")
        {
            slots[4] = slots[0] with { Name = "MirrorFoe" };
        }
        else if (mode == "1v3")
        {
            var foeMoves = new[] { "method.spell.sample_fire1_basic", "method.spell.sample_fire1_skill" };
            for (int f = 4; f <= 6; f++)
            {
                slots[f] = new BattleBenchSlot
                {
                    Kind = "human",
                    Realm = "筑基",
                    Stage = 8,
                    Moves = foeMoves
                };
            }
        }
        else if (mode == "boss")
        {
            slots[4] = new BattleBenchSlot
            {
                Kind = "beast",
                Species = "beast.ember_tiger",
                Chief = true
            };
        }

        var fight = BattleBench.Begin(slots, BattleBenchMode.Spar, catalog, seed);
        fight.Session.RunToEnd();

        var snap = fight.Session.Snapshot;
        var playerId = fight.Session.PlayerId!;
        var playerUnit = snap.Units.First(u => u.Id == playerId);
        bool won = snap.Status == CombatStatus.Won && !playerUnit.Defeated && snap.Units.Where(u => u.Team != playerUnit.Team).All(u => u.Defeated || u.Fled);
        double hpPct = playerUnit.VitalityCap > 0 ? Math.Max(0.0, 100.0 * playerUnit.Vitality / playerUnit.VitalityCap) : 0.0;
        double focusPct = playerUnit.FocusCap > 0 ? Math.Max(0.0, 100.0 * playerUnit.Focus / playerUnit.FocusCap) : 0.0;
        int kills = snap.Units.Count(u => u.Team != playerUnit.Team && (u.Defeated || u.Fled));
        return new FightStats(won, snap.Seconds, hpPct, focusPct, kills);
    }

    private static int VerifyModLoader(string modDir, string gameDir)
    {
        var manifest = ModManifest.Parse(File.ReadAllText(Path.Combine(modDir, "mod.json")));
        if (!ModManifest.IsValidId(manifest.Id))
        {
            Console.Error.WriteLine($"Invalid mod ID: {manifest.Id}");
            return 1;
        }
        var mod = new InstalledMod(manifest, modDir);
        var gameBin = Path.Combine(gameDir, "data_Xgame_linuxbsd_x86_64");
        var alc = new AssemblyLoadContext("ModVerify", isCollectible: true);
        var res = ModCode.Load(new[] { mod }, alc, gameFolder: gameBin);
        if (res.Problems.Count > 0)
        {
            foreach (var p in res.Problems)
            {
                Console.Error.WriteLine($"PROBLEM [{p.Code}] {p.File}: {p.Message}");
            }
            return 1;
        }
        Console.WriteLine($"ModCode.Load OK: loaded=[{string.Join(", ", res.Loaded)}], problems=0");
        return 0;
    }
}
