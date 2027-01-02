using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using SmarterAutoCombat;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.World;

namespace SmarterAutoBench;

internal static class PetBench
{
    public sealed record PetScenario(
        string Name,
        string PlayerSchool,
        string PlayerRealm,
        int PlayerStage,
        string StanceId,
        IReadOnlyList<(string SpeciesId, string Realm, int Stage)> Pets,
        IReadOnlyList<(string Kind, string IdOrSchool, string Realm, int Stage, bool Chief)> Foes,
        bool HasHumanCompanion = false,
        bool CompanionOnly = false,
        bool PuppetOnly = false);

    public readonly record struct ScenarioSummary(
        string Name,
        int Fights,
        double WinPct,
        double PlayerSurvPct,
        double PlayerEndHpPct,
        double PetSurvPct,
        double PetAlivePct,
        double PetFledPct,
        double PetSlainPct,
        double PetEndHpPct,
        double PetDmgDealt,
        double PetDmgTaken,
        double PetTeamDmgSharePct,
        double DurationSec);

    private static readonly System.Reflection.MethodInfo PickedMoves = HarmonyLib.AccessTools.Method(typeof(BattleBench), "PickedMoves")
        ?? throw new MissingMethodException(nameof(BattleBench), "PickedMoves");

    public static IReadOnlyList<PetScenario> Scenarios { get; } = new[]
    {
        new PetScenario("melee_tiger_found_1v1", "sword", "筑基", 5, "aggressive",
            new[] { ("beast.ember_tiger", "筑基", 4) },
            new[] { ("human", "fist", "筑基", 6, false) }),
        new PetScenario("melee_boar_qi_2v2", "fist", "炼气", 6, "aggressive",
            new[] { ("beast.ironback_boar", "炼气", 6) },
            new[] { ("beast", "beast.grey_wolf", "炼气", 9, false), ("beast", "beast.grey_wolf", "炼气", 9, false), ("beast", "beast.grey_wolf", "炼气", 9, false) }),
        new PetScenario("ranged_owl_found_2v2", "fire", "筑基", 5, "aggressive",
            new[] { ("beast.pine_heart_owl", "筑基", 4) },
            new[] { ("human", "sword", "筑基", 4, false), ("human", "metal", "筑基", 3, false) }),
        new PetScenario("ranged_fox_core_2v2", "wood", "金丹", 5, "aggressive",
            new[] { ("beast.mist_fox", "金丹", 4) },
            new[] { ("human", "sword", "金丹", 4, false), ("human", "fire", "金丹", 3, false) }),
        new PetScenario("nododge_gharial_core", "water", "金丹", 5, "aggressive",
            new[] { ("beast.dan_river_gharial", "金丹", 4) },
            new[] { ("human", "thunder", "金丹", 5, false) }),
        new PetScenario("nododge_jiao_core", "sword", "金丹", 5, "aggressive",
            new[] { ("beast.ice_bound_jiao", "金丹", 4) },
            new[] { ("human", "earth", "金丹", 4, false), ("human", "fire", "金丹", 3, false) }),
        new PetScenario("nododge_luan_found", "light", "筑基", 6, "aggressive",
            new[] { ("beast.crimson_fire_luan", "筑基", 5) },
            new[] { ("human", "wind", "筑基", 5, false), ("human", "sword", "筑基", 4, false) }),
        new PetScenario("weak_pet_qi_in_found", "sword", "筑基", 6, "aggressive",
            new[] { ("beast.ember_tiger", "炼气", 10) },
            new[] { ("human", "fist", "筑基", 5, false) }),
        new PetScenario("weak_pet_found_in_core", "fire", "金丹", 5, "aggressive",
            new[] { ("beast.mist_fox", "筑基", 5) },
            new[] { ("human", "sword", "金丹", 4, false) }),
        new PetScenario("group_2pets_vs_3foes", "sword", "筑基", 6, "aggressive",
            new[] { ("beast.ember_tiger", "筑基", 5), ("beast.pine_heart_owl", "筑基", 5) },
            new[] { ("human", "fist", "筑基", 2, false), ("human", "fire", "筑基", 2, false), ("human", "water", "筑基", 2, false) }),
        new PetScenario("boss_chief_2v1", "sword", "金丹", 4, "aggressive",
            new[] { ("beast.ember_tiger", "金丹", 3) },
            new[] { ("human", "fist", "筑基", 7, true) }),
        new PetScenario("stance_decisive", "fire", "筑基", 5, "decisive",
            new[] { ("beast.ember_tiger", "筑基", 4) },
            new[] { ("human", "sword", "筑基", 4, false), ("human", "fist", "筑基", 4, false) }),
        new PetScenario("ally_human_companion", "sword", "金丹", 5, "aggressive",
            Array.Empty<(string, string, int)>(),
            new[] { ("human", "fire", "金丹", 4, false), ("human", "fist", "金丹", 4, false) },
            HasHumanCompanion: true, CompanionOnly: true),
        new PetScenario("ally_puppet_summons", "puppet", "金丹", 5, "aggressive",
            Array.Empty<(string, string, int)>(),
            new[] { ("human", "sword", "筑基", 8, false), ("human", "fire", "筑基", 8, false) },
            PuppetOnly: true),
    };

    public static int RunPetBench(IContentCatalog catalog, int seeds, int seedBase, bool sweep)
    {
        if (sweep)
        {
            return RunLeverSweep(catalog, seeds, seedBase);
        }

        Console.WriteLine($"\n=== Pet & Ally AI Benchmark (seeds={seeds}, base={seedBase}, stakes=Lethal) ===");
        var baseline = EvaluateConfig(catalog, Scenarios, seeds, seedBase, enabled: false, smartPet: false, smartAlly: false);
        // Each step adds one layer, so a pet gain is never credited with what the player AI did.
        var player = EvaluateConfig(catalog, Scenarios, seeds, seedBase, enabled: true, smartPet: false, smartAlly: false);
        var pets = EvaluateConfig(catalog, Scenarios, seeds, seedBase, enabled: true, smartPet: true, smartAlly: false);
        var allies = EvaluateConfig(catalog, Scenarios, seeds, seedBase, enabled: true, smartPet: true, smartAlly: true);

        PrintComparisonTable("Player AI: vanilla vs smart player", baseline, player);
        PrintComparisonTable("Pet AI on top of the player AI", player, pets, s => s.Pets.Count > 0);
        PrintComparisonTable("Companion and puppet AI on top of both (opt-in)", pets, allies, s => s.Pets.Count == 0);
        return 0;
    }

    private static int RunLeverSweep(IContentCatalog catalog, int seeds, int seedBase)
    {
        Console.WriteLine($"\n=== Pet AI Lever Sweep & Ablations (seeds={seeds}, base={seedBase}) ===");
        var petScenarios = Scenarios.Where(s => s.Pets.Count > 0).ToList();

        var configs = new List<(string Label, Action Apply)>
        {
            ("PureVanilla", () => { ModConfig.Current.Enabled = false; ModConfig.Current.SmartPetAi = false; ModConfig.Current.SmartAllyAi = false; }),
            ("Base(SmartPl+VanPet)", () => { SetAllOff(); ModConfig.Current.SmartPetAi = false; }),
            ("L1:DodgeOnly", () => { SetAllOff(); SmartPetAi.EnableDodge = true; }),
            ("L2:EscapeOnly", () => { SetAllOff(); SmartPetAi.EnableEscape = true; }),
            ("L3:LeadOpenOnly", () => { SetAllOff(); SmartPetAi.EnableLeadAndOpen = true; }),
            ("L4:NoPlantOnly", () => { SetAllOff(); SmartPetAi.DisablePlantToCast = true; }),
            ("L5:TargetingOnly", () => { SetAllOff(); SmartPetAi.EnableTargeting = true; }),
            ("L6:SuppressOutOnly", () => { SetAllOff(); SmartPetAi.LowHpKitePct = 40.0; SmartPetAi.SuppressWantsOutWhenPlayerAlive = true; }),
            ("Full(NoKite)", () => { SetDefaults(0.0, false); }),
            ("Abl:-Dodge", () => { SetDefaults(0.0, false); SmartPetAi.EnableDodge = false; }),
            ("Full+Escape", () => { SetDefaults(0.0, false); SmartPetAi.EnableEscape = true; }),
            ("Abl:-LeadOpen", () => { SetDefaults(0.0, false); SmartPetAi.EnableLeadAndOpen = false; }),
            ("Abl:-NoPlant", () => { SetDefaults(0.0, false); SmartPetAi.DisablePlantToCast = false; }),
            ("Abl:-Targeting", () => { SetDefaults(0.0, false); SmartPetAi.EnableTargeting = false; }),
            ("Full+Kite35%", () => { SetDefaults(35.0, false); }),
            ("Full+UnderlvlRanged", () => { SetDefaults(0.0, true); }),
        };

        Console.WriteLine($"{"Config",-22} | {"Win%",6} | {"PlSurv",6} | {"PetSurv",7} | {"Alive%",6} | {"Fled%",6} | {"Slain%",6} | {"PetHP%",6} | {"PetDmg",7} | {"DmgSh%",6} | {"Sec",5}");
        Console.WriteLine(new string('-', 114));

        foreach (var (label, apply) in configs)
        {
            apply();
            bool isPureVan = label == "PureVanilla";
            bool isVanPet = label is "PureVanilla" or "Base(SmartPl+VanPet)";
            var rows = EvaluateConfig(catalog, petScenarios, seeds, seedBase, enabled: !isPureVan, smartPet: !isVanPet, smartAlly: !isPureVan);
            var agg = Aggregate(label, rows);
            Console.WriteLine(FormattableString.Invariant(
                $"{agg.Name,-22} | {agg.WinPct,5:F1}% | {agg.PlayerSurvPct,5:F1}% | {agg.PetSurvPct,6:F1}% | {agg.PetAlivePct,5:F1}% | {agg.PetFledPct,5:F1}% | {agg.PetSlainPct,5:F1}% | {agg.PetEndHpPct,5:F1}% | {agg.PetDmgDealt,7:F0} | {agg.PetTeamDmgSharePct,5:F1}% | {agg.DurationSec,5:F1}"));
        }

        // Restore defaults
        SetDefaults(0.0, false);
        return 0;

        static void SetAllOff()
        {
            ModConfig.Current.Enabled = true;
            ModConfig.Current.SmartPetAi = true;
            ModConfig.Current.SmartAllyAi = false;
            SmartPetAi.EnableDodge = false;
            SmartPetAi.EnableEscape = false;
            SmartPetAi.EnableLeadAndOpen = false;
            SmartPetAi.DisablePlantToCast = false;
            SmartPetAi.EnableTargeting = false;
            SmartPetAi.LowHpKitePct = 0.0;
            SmartPetAi.SuppressWantsOutWhenPlayerAlive = false;
            SmartPetAi.UnderleveledRangedDiscipline = false;
        }

        static void SetDefaults(double kitePct, bool underlvl)
        {
            ModConfig.Current.Enabled = true;
            ModConfig.Current.SmartPetAi = true;
            ModConfig.Current.SmartAllyAi = true;
            SmartPetAi.EnableDodge = true;
            SmartPetAi.EnableEscape = false;
            SmartPetAi.EnableLeadAndOpen = true;
            SmartPetAi.DisablePlantToCast = true;
            SmartPetAi.EnableTargeting = true;
            SmartPetAi.LowHpKitePct = kitePct;
            SmartPetAi.SuppressWantsOutWhenPlayerAlive = kitePct > 0;
            SmartPetAi.UnderleveledRangedDiscipline = underlvl;
        }
    }

    private static List<ScenarioSummary> EvaluateConfig(
        IContentCatalog catalog,
        IReadOnlyList<PetScenario> scenarios,
        int seeds,
        int seedBase,
        bool enabled,
        bool smartPet,
        bool smartAlly)
    {
        ModConfig.Current.Enabled = enabled;
        ModConfig.Current.SmartPetAi = smartPet;
        ModConfig.Current.SmartAllyAi = smartAlly;
        ModConfig.Current.UsePills = true;
        ModConfig.Current.UseTalismans = true;
        ModConfig.Current.AllowAutoFlee = false;

        var list = new List<ScenarioSummary>(scenarios.Count);
        foreach (var sc in scenarios)
        {
            list.Add(RunScenario(catalog, sc, seeds, seedBase));
        }
        return list;
    }

    // string.GetHashCode changes on every start, which made runs impossible to repeat.
    private static int StableHash(string text) => text.Aggregate(17, (hash, c) => unchecked(hash * 31 + c)) & 0xFFFFFF;

    private static ScenarioSummary RunScenario(IContentCatalog catalog, PetScenario sc, int seeds, int seedBase)
    {
        int wins = 0, pSurv = 0, unfinished = 0;
        double sumPHp = 0, sumDur = 0;
        int totalPets = 0, petSurv = 0, petAlive = 0, petFled = 0, petSlain = 0;
        double sumPetHp = 0, sumPetDmg = 0, sumPetTaken = 0, sumTeamDmg = 0;

        for (int i = 0; i < seeds; i++)
        {
            long seed = seedBase + i * 31L + StableHash(sc.Name);
            var (session, driver) = BuildSession(catalog, sc, seed);
            var events = new List<CombatEvent>();
            for (int step = 0; step < 3600 && !session.Ended; step++)
            {
                // An unanswered finish-or-spare prompt freezes the fight, which used to count as not won.
                if (session.World.Waiting is { } waiting)
                {
                    string? choice = session.DefersToPlea(waiting) ? "spare" : driver.Choose(waiting);
                    events.AddRange(choice is null ? session.Decline() : session.Answer(choice));
                    continue;
                }
                events.AddRange(session.Advance(0.05, CombatCommand.None with { Auto = true }));
            }
            if (!session.Ended)
            {
                unfinished++;
            }
            var snap = session.Snapshot;

            var leftUnits = snap.Units.Where(u => u.Team == 0).ToList();
            var playerUnit = leftUnits.First(u => u.IsPlayer);
            var rightUnits = snap.Units.Where(u => u.Team == 1).ToList();

            bool won = Program.SideWon(snap, playerUnit.Team);
            if (won) wins++;
            if (!playerUnit.Defeated) pSurv++;
            sumPHp += playerUnit.VitalityCap > 0 ? Math.Max(0.0, 100.0 * playerUnit.Vitality / playerUnit.VitalityCap) : 0.0;
            sumDur += snap.Seconds;

            double teamDmgThisFight = 0.0;
            var dmgByUnit = new Dictionary<string, double>(StringComparer.Ordinal);
            var takenByUnit = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (CombatEvent ev in events)
            {
                if (ev.Kind == CombatEventKind.Damaged && ev.Amount > 0)
                {
                    if (!string.IsNullOrEmpty(ev.Source))
                    {
                        dmgByUnit[ev.Source] = dmgByUnit.GetValueOrDefault(ev.Source) + ev.Amount;
                        if (leftUnits.Any(u => u.Id == ev.Source))
                        {
                            teamDmgThisFight += ev.Amount;
                        }
                    }
                    if (!string.IsNullOrEmpty(ev.Target))
                    {
                        takenByUnit[ev.Target] = takenByUnit.GetValueOrDefault(ev.Target) + ev.Amount;
                    }
                }
            }
            sumTeamDmg += teamDmgThisFight;

            // Track target allied units (pets, or companion/puppets for ally scenarios)
            var tracked = sc.Pets.Count > 0
                ? leftUnits.Where(u => !u.IsPlayer && u.Id.StartsWith("pet.", StringComparison.Ordinal)).ToList()
                : leftUnits.Where(u => !u.IsPlayer).ToList();

            foreach (var u in tracked)
            {
                totalPets++;
                if (!u.Defeated) petSurv++;
                if (!u.Defeated && !u.Fled) petAlive++;
                if (u.Fled) petFled++;
                if (u.Fate == Fate.Slain) petSlain++;
                sumPetHp += u.VitalityCap > 0 ? Math.Max(0.0, 100.0 * u.Vitality / u.VitalityCap) : 0.0;
                sumPetDmg += dmgByUnit.GetValueOrDefault(u.Id);
                sumPetTaken += takenByUnit.GetValueOrDefault(u.Id);
            }
        }

        if (unfinished > 0)
        {
            Console.WriteLine($"{sc.Name}: {unfinished} of {seeds} fights did not finish in 180 s");
        }
        int pDen = Math.Max(1, totalPets);
        return new ScenarioSummary(
            sc.Name,
            seeds,
            100.0 * wins / seeds,
            100.0 * pSurv / seeds,
            sumPHp / seeds,
            100.0 * petSurv / pDen,
            100.0 * petAlive / pDen,
            100.0 * petFled / pDen,
            100.0 * petSlain / pDen,
            sumPetHp / pDen,
            sumPetDmg / pDen,
            sumPetTaken / pDen,
            sumTeamDmg > 0 ? 100.0 * sumPetDmg / sumTeamDmg : 0.0,
            sumDur / seeds);
    }

    private static (CombatSession Session, DuelDriver Driver) BuildSession(IContentCatalog catalog, PetScenario sc, long seed)
    {
        CombatStanceDefinition stance = catalog.CombatModel.AllStances[sc.StanceId];
        var kits = BattleBench.Kits(catalog)
            .GroupBy(k => k.Book.Class, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(k => k.Book.Volume).First(), StringComparer.Ordinal);
        var ctx = new CombatContext(catalog.Items, catalog.Effects, null, null, catalog.CultivationMethods, catalog.CombatModel, null, catalog.Engravings);
        var left = new List<CombatSide>();
        var right = new List<CombatSide>();

        CombatSide MakeHumanSide(string personId, string school, string realm, int stage, int slotIdx, bool chief = false)
        {
            if (!kits.TryGetValue(school, out var kit)) throw new InvalidOperationException($"No school '{school}' (scenario {sc.Name}).");
            var slot = new BattleBenchSlot
            {
                Kind = "human",
                Realm = realm,
                Stage = stage,
                Moves = kit.Moves,
                Movement = kit.Movement,
                Guard = kit.Guard,
                Trait = kit.Trait,
                Chief = chief
            };
            WorldCharacter wc = BattleBench.PersonOf(slot, slotIdx, catalog) with { PersonId = personId };
            DuelLoadout loadout = CombatService.LoadoutFor(wc, catalog.CombatMethods, stance, catalog.CultivationModel,
                catalog.Items, catalog.Effects, catalog.CombatModel, catalog.CultivationMethods, catalog.Engravings);
            // LoadoutFor only knows the arts the benchmark person has learned, which is a bare punch. Equip the school's moves
            // the way BattleBench.Begin does.
            var held = loadout.CarriedItems.Select(c => c.MethodId).ToHashSet(StringComparer.Ordinal);
            loadout = loadout with
            {
                Methods = loadout.Methods.Where(m => !m.IsActive || held.Contains(m.Id))
                    .Concat((IEnumerable<CombatMethodDefinition>)PickedMoves.Invoke(null, new object[] { kit.Moves, wc, catalog })!).ToList()
            };
            var who = CombatService.ToCombatant(wc, catalog.CultivationModel, ctx);
            if (chief)
            {
                who = who with { VitalityCap = who.VitalityCap * 4, StartingVitality = 0 };
            }
            return new CombatSide(who, loadout, null, null, Wild: false, Idle: false, null, 1.0, BossLike: chief, 0.0, HoldsGround: chief, Untargeted: false, null, NoQuarter: false, ToTheEnd: false, null);
        }

        string playerId = "bench.player";
        left.Add(MakeHumanSide(playerId, sc.PlayerSchool, sc.PlayerRealm, sc.PlayerStage, 0));

        if (sc.HasHumanCompanion)
        {
            left.Add(MakeHumanSide("bench.ally", "fire", sc.PlayerRealm, sc.PlayerStage, 1));
        }

        for (int i = 0; i < sc.Pets.Count; i++)
        {
            var (spId, realm, stage) = sc.Pets[i];
            BeastSpecies species = catalog.BeastCatalog.Species.First(s => s.Id == spId);
            var beast = new BeastCompanion(
                BeastId: $"pet.{i}",
                SpeciesId: spId,
                Name: species.Name,
                OwnerId: playerId,
                Realm: realm,
                Stage: stage,
                Contract: BeastContract.Companion,
                BondedAt: WorldDate.Initial,
                Affinity: 50);
            left.Add(BeastCombatRules.CompanionSide(beast, species, catalog, stance));
        }

        for (int i = 0; i < sc.Foes.Count; i++)
        {
            var (kind, idOrSchool, realm, stage, chief) = sc.Foes[i];
            if (kind == "beast")
            {
                BeastSpecies species = catalog.BeastCatalog.Species.First(s => s.Id == idOrSchool);
                var comb = BeastCombatRules.ToCombatant(species, stage, catalog.CultivationModel) with { PersonId = $"foe.{i}" };
                right.Add(BeastCombatRules.WildSide(comb, species, catalog, stance, boss: chief, solo: false, realmBoss: false));
            }
            else
            {
                right.Add(MakeHumanSide($"foe.{i}", idOrSchool, realm, stage, 4 + i, chief));
            }
        }

        if (sc.PuppetOnly)
        {
            var pKit = kits["puppet"];
            var fKit1 = kits["sword"];
            var fKit2 = kits["fire"];
            var slots = new BattleBenchSlot[]
            {
                new() { Kind = "human", Realm = sc.PlayerRealm, Stage = sc.PlayerStage, Moves = pKit.Moves, Movement = pKit.Movement, Guard = pKit.Guard, Trait = pKit.Trait },
                new(), new(), new(),
                new() { Kind = "human", Realm = "筑基", Stage = 8, Moves = fKit1.Moves, Movement = fKit1.Movement, Guard = fKit1.Guard, Trait = fKit1.Trait },
                new() { Kind = "human", Realm = "筑基", Stage = 8, Moves = fKit2.Moves, Movement = fKit2.Movement, Guard = fKit2.Guard, Trait = fKit2.Trait },
                new(), new()
            };
            var fight = BattleBench.Begin(slots, BattleBenchMode.Spar, catalog, seed);
            return (fight.Session, fight.Driver!);
        }

        var driver = new DuelDriver(playerId, true);
        CombatSession session = CombatService.Begin(
            left, right,
            catalog.CombatModel, catalog.Effects, catalog.CombatFxCatalog,
            DuelStakes.Lethal, ambush: false, seed: seed, driver: driver);
        driver.Session = session;
        return (session, driver);
    }

    private static ScenarioSummary Aggregate(string label, IReadOnlyList<ScenarioSummary> rows)
    {
        int n = Math.Max(1, rows.Count);
        return new ScenarioSummary(
            label,
            rows.Sum(r => r.Fights),
            rows.Average(r => r.WinPct),
            rows.Average(r => r.PlayerSurvPct),
            rows.Average(r => r.PlayerEndHpPct),
            rows.Average(r => r.PetSurvPct),
            rows.Average(r => r.PetAlivePct),
            rows.Average(r => r.PetFledPct),
            rows.Average(r => r.PetSlainPct),
            rows.Average(r => r.PetEndHpPct),
            rows.Average(r => r.PetDmgDealt),
            rows.Average(r => r.PetDmgTaken),
            rows.Average(r => r.PetTeamDmgSharePct),
            rows.Average(r => r.DurationSec));
    }

    private static void PrintComparisonTable(string title, IReadOnlyList<ScenarioSummary> baseRows, IReadOnlyList<ScenarioSummary> smartRows, Func<PetScenario, bool>? only = null)
    {
        if (only != null)
        {
            var names = Scenarios.Where(only).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
            baseRows = baseRows.Where(r => names.Contains(r.Name)).ToList();
            smartRows = smartRows.Where(r => names.Contains(r.Name)).ToList();
        }
        Console.WriteLine($"\n--- {title} ---");
        Console.WriteLine($"{"Scenario",-24} | {"Win%(V->S)",13} | {"PetSurv%(V->S)",15} | {"Slain%(V->S)",13} | {"PetHP%(V->S)",13} | {"PetDmg(V->S)",13}");
        Console.WriteLine(new string('-', 105));
        for (int i = 0; i < baseRows.Count; i++)
        {
            var b = baseRows[i];
            var s = smartRows[i];
            Console.WriteLine(FormattableString.Invariant(
                $"{b.Name,-24} | {b.WinPct,5:F1}->{s.WinPct,5:F1}% | {b.PetSurvPct,5:F1}->{s.PetSurvPct,5:F1}% | {b.PetSlainPct,5:F1}->{s.PetSlainPct,5:F1}% | {b.PetEndHpPct,5:F1}->{s.PetEndHpPct,5:F1}% | {b.PetDmgDealt,5:F0}->{s.PetDmgDealt,5:F0}"));
        }
        var aggB = Aggregate("OVERALL", baseRows);
        var aggS = Aggregate("OVERALL", smartRows);
        Console.WriteLine(new string('-', 105));
        Console.WriteLine(FormattableString.Invariant(
            $"{"OVERALL",-24} | {aggB.WinPct,5:F1}->{aggS.WinPct,5:F1}% | {aggB.PetSurvPct,5:F1}->{aggS.PetSurvPct,5:F1}% | {aggB.PetSlainPct,5:F1}->{aggS.PetSlainPct,5:F1}% | {aggB.PetEndHpPct,5:F1}->{aggS.PetEndHpPct,5:F1}% | {aggB.PetDmgDealt,5:F0}->{aggS.PetDmgDealt,5:F0}"));
    }
}
