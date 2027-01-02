using System.Text.Json;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using HarmonyLib;
using SmarterAutoCombat;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Items;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Characters;
using Xgame.Domain.Content;
using Xgame.Domain.Maps;
using Xgame.Domain.Society;
using Xgame.Domain.World;

namespace SmarterAutoBench;

internal static partial class Program
{
    private const long SelfTestSeed = 10001;
    private const int SelfTestSeedCount = 8;

    private static int RunSelfTest(IContentCatalog catalog, List<BattleBenchKit> kits)
    {
        int failures = 0;
        void Check(string name, Func<(bool Passed, string Reason)> test)
        {
            bool passed;
            string reason;
            try { (passed, reason) = test(); }
            catch (Exception ex) { (passed, reason) = (false, $"{ex.GetType().Name}: {ex.Message}"); }

            if (!passed) failures++;
            Console.WriteLine($"{(passed ? "PASS" : "FAIL")} {name}: {reason}");
        }

        foreach (string loadout in Loadouts)
        {
            Check($"bench loadout '{loadout}' covers 14 schools with the moves it names", () =>
            {
                var built = BuildKits(catalog, loadout);
                return (true, $"{built.Count} schools, {built.Min(k => k.Moves.Length)}-{built.Max(k => k.Moves.Length)} moves");
            });
        }
        Check("StageAccess binding", () => StageAccess.EnsureBound()
            ? (true, "reflection members bound") : (false, "EnsureBound returned false"));
        Check("damaged config is kept", () => GuixuBench.ConfigCheck.Run() is { } problem ? (false, problem) : (true, "backed up, or left in place"));
        Check("player brain lead", () =>
        {
            var brain = SmartBrainFactory.TuneForPlayer(new BrainSpec());
            return (brain.LeadMin == 0.2 && brain.LeadMax == 0.3,
                FormattableString.Invariant($"lead {brain.LeadMin:R}–{brain.LeadMax:R}s (expected 0.2–0.3s)"));
        });

        var kit = kits.Single(k => k.Book.Class == "fire");
        var foundation = new Tier("筑基", 5);
        var player = Human(kit, foundation);
        var qi = Human(kit, new Tier("炼气", 14));
        CombatSetup Setup(params BattleBenchSlot[] foes) => BattleBench.Begin(
            MakeMatchup("self-test", player, foes).Slots, BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup;
        var singleQi = new Lazy<CombatSetup>(() => Setup(qi));

        Check("one Qi foe is trash", () =>
        {
            var setup = singleQi.Value;
            return (Economy.IsTrash(setup), FormattableString.Invariant($"ratio {Economy.StrengthRatio(setup):F3}"));
        });
        Check("Foundation mirror is not trash", () =>
        {
            var setup = Setup(player);
            double ratio = Economy.StrengthRatio(setup);
            return (!Economy.IsTrash(setup) && Math.Abs(ratio - 1.0) <= 0.01,
                FormattableString.Invariant($"ratio {ratio:F3} (expected about 1)"));
        });
        Check("higher realm is not trash", () =>
        {
            var setup = Setup(Human(kit, new Tier("金丹", 1)));
            double ratio = Economy.StrengthRatio(setup);
            return (!Economy.IsTrash(setup) && double.IsPositiveInfinity(ratio),
                FormattableString.Invariant($"ratio {ratio} (expected +infinity)"));
        });
        Check("three identical foes scale quadratically", () =>
        {
            double multiplier = Economy.StrengthRatio(Setup(qi, qi, qi)) / Economy.StrengthRatio(singleQi.Value);
            return (Math.Abs(multiplier - 9.0) <= 9.0 * 0.05,
                FormattableString.Invariant($"{multiplier:F3}x the single-foe ratio (expected 9x within 5%)"));
        });
        var puppetKit = kits.Single(k => k.Book.Class == "puppet");
        var qiPuppeteerSpec = Human(puppetKit, new Tier("炼气", 14));
        var qiPuppeteer = new Lazy<CombatSetup>(() => Setup(qiPuppeteerSpec));
        CombatSetup WithSummons(CombatSetup setup, Func<IReadOnlyList<UnitStart>, IEnumerable<UnitStart>> map) =>
            setup with { Summons = setup.Summons.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<UnitStart>)map(kv.Value).ToList()) };
        Check("foe puppets can make an easy fight not easy", () =>
        {
            var setup = Setup(qiPuppeteerSpec, qiPuppeteerSpec);
            int puppets = setup.Summons.Values.Sum(list => list.Count);
            double with = Economy.StrengthRatio(setup);
            double without = Economy.StrengthRatio(setup with { Summons = new Dictionary<string, IReadOnlyList<UnitStart>>() });
            return (puppets > 0 && double.IsFinite(with) && Economy.IsTrash(setup with { Summons = new Dictionary<string, IReadOnlyList<UnitStart>>() }) && !Economy.IsTrash(setup),
                FormattableString.Invariant($"{puppets} puppet templates, ratio {with:F3} with them vs {without:F3} without"));
        });
        Check("foe puppet estimate ignores order, extras past the cap and allied puppets", () =>
        {
            var setup = qiPuppeteer.Value;
            // Fill the cap first: since 2.3.0 a kit can hold fewer puppets than may be on the field.
            setup = WithSummons(setup, list => list.Concat(Enumerable.Repeat(list[0], Math.Max(0, setup.SummonCapPerTeam - list.Count))));
            double baseline = Economy.StrengthRatio(setup);
            double reversed = Economy.StrengthRatio(WithSummons(setup, list => list.Reverse()));
            double extras = Economy.StrengthRatio(WithSummons(setup, list =>
                list.Concat(Enumerable.Repeat(list.OrderBy(u => u.VitalityCap).First(), setup.SummonCapPerTeam))));
            var playerStart = setup.Units.First(u => u.IsPlayer);
            var allied = new Dictionary<string, IReadOnlyList<UnitStart>>(setup.Summons)
            {
                [playerStart.Id] = setup.Summons.Values.First().Select(u => u with { Team = playerStart.Team }).ToList()
            };
            double withAllied = Economy.StrengthRatio(setup with { Summons = allied });
            bool same = Math.Abs(reversed - baseline) < 1e-9 && Math.Abs(extras - baseline) < 1e-9 && Math.Abs(withAllied - baseline) < 1e-9;
            return (same, FormattableString.Invariant($"ratio {baseline:F3}; reversed {reversed:F3}, extra weak copies {extras:F3}, allied kit {withAllied:F3}"));
        });

        var carry = new[] { "item.fireball_talisman", "item.lightning_talisman", "item.earth_shield_talisman" }
            .Concat(GoldenCorePills).ToArray();
        var trashSlots = MakeMatchup("self-test", Human(kit, foundation, carry), qi).Slots;
        var pillSlots = MakeMatchup("self-test", Human(kit, foundation, GoldenCorePills), player).Slots;
        var talismanSlots = MakeMatchup("self-test", Human(kit, foundation, carry), player).Slots;
        var cfg = ModConfig.Current;
        var saved = (cfg.Enabled, cfg.UsePills, cfg.UseTalismans, cfg.AllowAutoFlee, cfg.EconomyMode, cfg.ManaEconomyMode, cfg.EconomyLiftHpPct);
        try
        {
            cfg.Enabled = true;
            cfg.UsePills = true;
            cfg.UseTalismans = true;
            cfg.AllowAutoFlee = false;
            cfg.EconomyMode = Economy.Off;
            cfg.ManaEconomyMode = Economy.Off;
            cfg.EconomyLiftHpPct = 0;

            RunAutoHandoffSelfTests(() => BattleBench.Begin(MakeMatchup("self-test", Human(kit, foundation, carry), player).Slots,
                BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup, Check);

            Check("only kits whose free attacks are ranged keep their distance", () =>
            {
                bool Keeps(string school)
                {
                    var setup = BattleBench.Begin(MakeMatchup("self-test", Human(kits.Single(k => k.Book.Class == school), foundation), qi).Slots, BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup;
                    var me = setup.Units.First(u => u.IsPlayer);
                    return SmartBrainFactory.TuneForPlayer((me.Brain ?? setup.Brain) with { KeepRange = false }, me, setup).KeepRange;
                }
                var keeps = kits.Select(k => k.Book.Class).Where(Keeps).ToList();
                return (keeps.Contains("fire") && !keeps.Contains("sword") && !keeps.Contains("fist"), string.Join(", ", keeps));
            });
            Check("player dodges during a cast and attacks while dodging", () =>
            {
                var probe = new Harmony("bench.evade_probe");
                probe.Patch(AccessTools.Method(typeof(CombatWorld).Assembly.GetType("Guixu.Stage.Combat.Brains"), "Evade"),
                    postfix: new HarmonyMethod(typeof(EvadeProbe), nameof(EvadeProbe.Postfix)) { priority = Priority.Last });
                try
                {
                    EvadeProbe.MidCast = 0;
                    int attacks = 0;
                    for (long seed = SelfTestSeed; seed < SelfTestSeed + 4; seed++)
                    {
                        var setup = BattleBench.Begin(MakeMatchup("self-test", Human(kit, foundation), player).Slots, BattleBenchMode.Spar, catalog, seed).Session.Setup;
                        string me = setup.Units.First(u => u.IsPlayer).Id;
                        var world = new CombatWorld(setup);
                        for (int step = 0; step < 3600 && world.Status == CombatStatus.Running && world.Waiting == null; step++)
                        {
                            EvadeProbe.Dodging = false;
                            world.Advance(1.0 / world.Rate, CombatCommand.None with { Auto = true });
                            bool cast = world.DrainEvents().Any(e => e.Kind == CombatEventKind.Cast && e.Source == me);
                            if (cast && EvadeProbe.Dodging) attacks++;
                        }
                    }
                    return (EvadeProbe.MidCast > 0 && attacks > 0, $"{EvadeProbe.MidCast} dodge decisions during a cast, {attacks} casts started while dodging");
                }
                finally
                {
                    probe.UnpatchAll(probe.Id);
                }
            });

            (int Talismans, int Pills, int ManaCasts, int MinFocus, int FocusCap, int Wins) RunFights(
                string consumableMode, string manaMode, BattleBenchSlot[] slots, int seedCount = SelfTestSeedCount)
            {
                cfg.EconomyMode = consumableMode;
                cfg.ManaEconomyMode = manaMode;
                int talismans = 0, pills = 0, manaCasts = 0, minFocus = int.MaxValue, focusCap = 0, wins = 0;
                for (long seed = SelfTestSeed; seed < SelfTestSeed + seedCount; seed++)
                {
                    var fight = BattleBench.Begin(slots, BattleBenchMode.Spar, catalog, seed);
                    var session = fight.Session;
                    string playerId = session.PlayerId ?? throw new InvalidOperationException("Missing player in spar setup.");
                    var manaSkills = session.Setup.Skills.Values
                        .Where(s => Economy.FocusCost(s) > 0)
                        .Select(s => s.Id)
                        .ToHashSet(StringComparer.Ordinal);
                    // Run like CombatSession.RunToEnd, but count raw casts before the session discards them.
                    while (!session.Ended)
                    {
                        IReadOnlyList<CombatEvent> events;
                        if (session.World.Waiting is { } waiting)
                        {
                            string? choice = session.DefersToPlea(waiting) ? "spare" : fight.Driver!.Choose(waiting);
                            events = choice is null ? session.Decline() : session.Answer(choice);
                        }
                        else
                        {
                            events = session.RunUntilAsked();
                        }

                        foreach (var e in events)
                        {
                            if (e.Kind != CombatEventKind.Cast || e.Source != playerId || e.Skill == null)
                            {
                                continue;
                            }
                            if (e.Skill.Contains("talisman", StringComparison.Ordinal))
                            {
                                talismans++;
                            }
                            if (manaSkills.Contains(e.Skill))
                            {
                                manaCasts++;
                            }
                        }
                    }
                    var playerView = session.Snapshot.Units.Single(u => u.Id == playerId);
                    pills += playerView.PillsTaken;
                    minFocus = Math.Min(minFocus, playerView.Focus);
                    focusCap = Math.Max(focusCap, playerView.FocusCap);
                    if (session.Snapshot.ResultTeam == playerView.Team)
                    {
                        wins++;
                    }
                }
                return (talismans, pills, manaCasts, minFocus == int.MaxValue ? 0 : minFocus, focusCap, wins);
            }

            Check("economy off uses talismans", () =>
            {
                var r = RunFights(Economy.Off, Economy.Off, trashSlots);
                return (r.Talismans > 0, $"{r.Talismans} talisman casts, {r.Pills} pills across {SelfTestSeedCount} seeds");
            });
            Check("trash economy saves consumables", () =>
            {
                var r = RunFights(Economy.Trash, Economy.Off, trashSlots);
                return (r.Talismans == 0 && r.Pills == 0,
                    $"{r.Talismans} talisman casts, {r.Pills} pills across {SelfTestSeedCount} seeds");
            });
            Check("economy off uses pills in a mirror", () =>
            {
                var r = RunFights(Economy.Off, Economy.Off, pillSlots);
                return (r.Pills > 0, $"{r.Pills} pills across {SelfTestSeedCount} seeds");
            });
            Check("always economy suppresses pills in a mirror", () =>
            {
                var r = RunFights(Economy.Always, Economy.Off, pillSlots);
                return (r.Pills == 0, $"{r.Pills} pills across {SelfTestSeedCount} seeds");
            });

            Check("mana economy off spends mana on trash", () =>
            {
                var r = RunFights(Economy.Off, Economy.Off, trashSlots);
                return (r.ManaCasts > 0 && r.MinFocus < r.FocusCap,
                    $"{r.ManaCasts} mana casts, min focus {r.MinFocus}/{r.FocusCap}");
            });
            Check("mana trash economy saves all mana on fire trash", () =>
            {
                var r = RunFights(Economy.Off, Economy.Trash, trashSlots);
                return (r.ManaCasts == 0 && r.MinFocus == r.FocusCap && r.Wins == SelfTestSeedCount,
                    $"{r.ManaCasts} mana casts, min focus {r.MinFocus}/{r.FocusCap}, wins {r.Wins}/{SelfTestSeedCount}");
            });
            Check("mana trash economy does not deadlock sword beat gate", () =>
            {
                var swordKit = kits.Single(k => k.Book.Class == "sword");
                var swordTrash = MakeMatchup("self-test-sword", Human(swordKit, foundation), qi).Slots;
                var r = RunFights(Economy.Off, Economy.Trash, swordTrash, 4);
                return (r.ManaCasts == 0 && r.MinFocus == r.FocusCap && r.Wins == 4,
                    $"{r.ManaCasts} mana casts, min focus {r.MinFocus}/{r.FocusCap}, wins {r.Wins}/4");
            });
            Check("mana trash economy suppresses light beam mana drain", () =>
            {
                var lightKit = kits.Single(k => k.Book.Class == "light");
                var lightTrash = MakeMatchup("self-test-light", Human(lightKit, foundation), qi).Slots;
                var r = RunFights(Economy.Off, Economy.Trash, lightTrash, 4);
                return (r.ManaCasts == 0 && r.MinFocus == r.FocusCap && r.Wins == 4,
                    $"{r.ManaCasts} mana casts, min focus {r.MinFocus}/{r.FocusCap}, wins {r.Wins}/4");
            });
            Check("mana trash economy wins across all 14 schools", () =>
            {
                int totalWins = 0, totalFights = 0, unexpectedMana = 0;
                foreach (var k in kits)
                {
                    var slots = MakeMatchup($"self-test-{k.Book.Class}", Human(k, foundation), qi).Slots;
                    var r = RunFights(Economy.Off, Economy.Trash, slots, 2);
                    totalWins += r.Wins;
                    totalFights += 2;
                    unexpectedMana += r.ManaCasts;
                }
                return (totalWins == totalFights && unexpectedMana == 0,
                    $"{totalWins}/{totalFights} wins across {kits.Count} schools, {unexpectedMana} mana casts");
            });
            Check("mana trash leaves mirror mana on while mana always blocks mana and keeps HP pills", () =>
            {
                var rTrash = RunFights(Economy.Off, Economy.Trash, pillSlots);
                var rAlways = RunFights(Economy.Off, Economy.Always, pillSlots);
                return (rTrash.ManaCasts > 0 && rAlways.ManaCasts == 0 && rAlways.MinFocus == rAlways.FocusCap && rAlways.Pills > 0,
                    $"trash manaCasts={rTrash.ManaCasts}; always manaCasts={rAlways.ManaCasts}, focus={rAlways.MinFocus}/{rAlways.FocusCap}, hpPills={rAlways.Pills}");
            });
            Check("mana always lifts at HP threshold and resumes mana skills", () =>
            {
                cfg.EconomyLiftHpPct = 75;
                var r = RunFights(Economy.Off, Economy.Always, pillSlots);
                cfg.EconomyLiftHpPct = 0;
                return (r.ManaCasts > 0, $"{r.ManaCasts} mana casts after lift at 75% HP");
            });
            Check("mana economy auto-ignores when player has no 0-mana attack", () =>
            {
                cfg.EconomyMode = Economy.Off;
                cfg.ManaEconomyMode = Economy.Always;
                cfg.EconomyLiftHpPct = 0;
                var baseSetup = BattleBench.Begin(pillSlots, BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup;
                var manaOnlyIds = baseSetup.Skills.Values
                    .Where(s => Economy.FocusCost(s) > 0 && s.Damage > 0.0)
                    .Select(s => s.Id)
                    .ToList();
                var playerId = baseSetup.Units.First(u => u.IsPlayer).Id;
                var modifiedUnits = baseSetup.Units.Select(u => !u.IsPlayer ? u : u with
                {
                    Spec = new UnitSpec
                    {
                        Id = u.Spec.Id,
                        Actor = u.Spec.Actor,
                        Height = u.Spec.Height,
                        Speed = u.Spec.Speed,
                        Hover = u.Spec.Hover,
                        Skills = manaOnlyIds,
                        Behavior = u.Spec.Behavior,
                        Pounce = u.Spec.Pounce
                    }
                }).ToArray();
                var world = new CombatWorld(baseSetup with { Units = modifiedUnits });
                int manaCasts = 0;
                for (int step = 0; step < 300 && world.Status == CombatStatus.Running; step++)
                {
                    world.Advance(0.05, CombatCommand.None with { Auto = true });
                    var events = world.DrainEvents();
                    manaCasts += events.Count(e => e.Kind == CombatEventKind.Cast && e.Source == playerId
                        && e.Skill != null && manaOnlyIds.Contains(e.Skill));
                }
                return (manaCasts > 0, $"{manaCasts} mana casts when no 0-mana attack is equipped");
            });
            Check("mana economy does not stall when the only 0-mana attack is a talisman and auto may use no items", () =>
            {
                cfg.EconomyMode = Economy.Off;
                cfg.ManaEconomyMode = Economy.Always;
                cfg.EconomyLiftHpPct = 0;
                var baseSetup = BattleBench.Begin(talismanSlots, BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup;
                var manaOnlyIds = baseSetup.Skills.Values
                    .Where(s => Economy.FocusCost(s) > 0 && s.Damage > 0.0)
                    .Select(s => s.Id)
                    .ToList();
                var mineStart = baseSetup.Units.First(u => u.IsPlayer);
                string talisman = mineStart.Talismans.Keys.First(id => baseSetup.Skills[id].Damage > 0.0 && Economy.FocusCost(baseSetup.Skills[id]) == 0);
                var equipped = manaOnlyIds.Append(talisman).ToList();
                var playerId = baseSetup.Units.First(u => u.IsPlayer).Id;
                var modifiedUnits = baseSetup.Units.Select(u => !u.IsPlayer ? u : u with
                {
                    Spec = new UnitSpec
                    {
                        Id = u.Spec.Id,
                        Actor = u.Spec.Actor,
                        Height = u.Spec.Height,
                        Speed = u.Spec.Speed,
                        Hover = u.Spec.Hover,
                        Skills = equipped,
                        Behavior = u.Spec.Behavior,
                        Pounce = u.Spec.Pounce
                    }
                }).ToArray();
                var world = new CombatWorld(baseSetup with { Units = modifiedUnits, PlayerNoAutoConsumables = true });
                int manaCasts = 0;
                for (int step = 0; step < 300 && world.Status == CombatStatus.Running; step++)
                {
                    world.Advance(0.05, CombatCommand.None with { Auto = true });
                    var events = world.DrainEvents();
                    manaCasts += events.Count(e => e.Kind == CombatEventKind.Cast && e.Source == playerId
                        && e.Skill != null && manaOnlyIds.Contains(e.Skill));
                }
                return (manaCasts > 0, $"{manaCasts} mana casts of {manaOnlyIds.Count} mana skills");
            });
        }
        finally
        {
            (cfg.Enabled, cfg.UsePills, cfg.UseTalismans, cfg.AllowAutoFlee, cfg.EconomyMode, cfg.ManaEconomyMode, cfg.EconomyLiftHpPct) = saved;
        }

        Check("AutoChat reflection binding", () => AutoChat.EnsureBound()
            ? (true, "AutoChat reflection members bound") : (false, "AutoChat.EnsureBound returned false"));

        Check("AutoGifts reflection binding", () => AutoGifts.EnsureBound()
            ? (true, "AutoGifts reflection members bound") : (false, "AutoGifts.EnsureBound returned false"));

        RunAutoChatSelfTests(catalog, Check);
        RunAutoGiftsSelfTests(catalog, Check);
        RunTreasureCacheSelfTests(catalog, Check);

        return failures == 0 ? 0 : 1;
    }

    private static class EvadeProbe
    {
        public static bool Dodging;
        public static int MidCast;

        public static void Postfix(object self, Spot? __result)
        {
            if (!__result.HasValue || !StageAccess.IsPlayer(self)) return;
            Dodging = true;
            if (StageAccess.Phase(self) == 1) MidCast++;
        }
    }

    private static void RunAutoChatSelfTests(IContentCatalog catalog, Action<string, Func<(bool Passed, string Reason)>> check)
    {
        const string siteId = "test.site";
        const string otherSiteId = "test.other_site";
        var now = WorldDate.Initial;

        static WorldCharacter MakePerson(string id, string name, string loc, bool alive = true,
            NpcSeclusion? seclusion = null, IReadOnlyList<Injury>? injuries = null)
        {
            var look = new LookRecord
            {
                Base = "human_male",
                Race = "human",
                Choice = new Dictionary<string, string?>(),
                Colors = new Dictionary<string, string?>(),
                Shape = new Dictionary<string, int>(),
                SkinTraits = new Dictionary<string, string?>(),
                HairMirror = false,
                EyeMirror = false,
                BrowMirror = false,
                MarkStyles = new Dictionary<string, JsonElement>(),
                Extra = new Dictionary<string, JsonElement>()
            };
            var profile = new CharacterProfile(
                name, "男", look,
                Array.Empty<string>(), Array.Empty<string>(),
                new Dictionary<string, int>(), new Dictionary<string, double>(),
                "method.basic");
            return new WorldCharacter(
                id, profile, 20, "origin.test", "balanced", "炼气", 3, 0, loc, "group.test", "散修",
                DeathAt: alive ? null : WorldDate.Initial,
                Injuries: injuries)
            {
                Seclusion = seclusion
            };
        }

        var player = MakePerson("player", "Player", siteId);
        var eligible = MakePerson("npc.eligible", "Eligible", siteId);
        var secluded = MakePerson("npc.secluded", "Secluded", siteId,
            seclusion: new NpcSeclusion(now, now.AdvanceDays(60), "闭关"));
        var hostile = MakePerson("npc.hostile", "Hostile", siteId);
        var laidUp = MakePerson("npc.laidup", "LaidUp", siteId,
            injuries: new[] { new Injury(InjuryGrade.Severe, "重伤", now) });
        var elsewhere = MakePerson("npc.elsewhere", "Elsewhere", otherSiteId);
        var dead = MakePerson("npc.dead", "Dead", siteId, alive: false);

        var characters = new[] { player, eligible, secluded, hostile, laidUp, elsewhere, dead };
        var relationsList = new[]
        {
            new WorldRelation("general", new RelationState(hostile.PersonId, player.PersonId, AffinityValue: -200))
        };

        var world = new WorldSnapshot(
            156, catalog.ContentVersion, Guid.NewGuid(), DateTimeOffset.UtcNow,
            "scenario.test", "country.test", new[] { "county.test" }, "county.test",
            player.PersonId, now, 12345, characters, relationsList,
            new Dictionary<string, int>(), Array.Empty<WorldMessage>());

        var interactions = new InteractionService(catalog.Interactions, world: () => world);
        var relations = RelationLedger.FromSnapshot(world.Relations, world.Favours);
        var kinds = RelationKindGraph.Import(world.RelationKinds);

        check("AutoChat eligibility filtering", () =>
        {
            var targets = AutoChat.FindEligibleTargets(world, catalog, interactions, relations, kinds, siteId);
            bool ok = targets.Count == 1 && targets[0].PersonId == eligible.PersonId;
            return (ok, $"targets=[{string.Join(",", targets.Select(t => t.PersonId))}] (expected [npc.eligible])");
        });

        check("AutoChat monthly cooldown & next-month reset", () =>
        {
            var msgProp = new MessagePropagationService();
            var attempt = interactions.BeginAttempt(world, msgProp);
            var ctx = PlayerConsent.Context(world, catalog, attempt,
                catalog.Interactions.Single(i => i.Id == AutoChat.ChatInteractionId),
                eligible, null, true, null);
            var decision = attempt.Service.Submit(AutoChat.ChatInteractionId, player.PersonId, eligible.PersonId, now, ctx, true, siteId);
            attempt.CommitCooldowns();

            var afterSameMonth = AutoChat.FindEligibleTargets(world, catalog, interactions, relations, kinds, siteId);
            var nextMonth = now.AdvanceDays(35);
            var worldNextMonth = world with { CurrentDate = nextMonth };
            var afterNextMonth = AutoChat.FindEligibleTargets(worldNextMonth, catalog, interactions, relations, kinds, siteId);

            bool ok = decision.IsAccepted
                && afterSameMonth.Count == 0
                && afterNextMonth.Count == 1 && afterNextMonth[0].PersonId == eligible.PersonId;
            return (ok, $"accepted={decision.IsAccepted}, sameMonth={afterSameMonth.Count}, nextMonth={afterNextMonth.Count}");
        });

        check("AutoChat hovering & wrong-site guard", () =>
        {
            var hoveringWorld = world with { PlayerAir = new PlayerAirState(Hover: new MapPoint(0, 0), Near: false) };
            var whenHovering = AutoChat.FindEligibleTargets(hoveringWorld, catalog, interactions, relations, kinds, siteId);
            var whenWrongSite = AutoChat.FindEligibleTargets(world, catalog, interactions, relations, kinds, otherSiteId);
            bool ok = whenHovering.Count == 0 && whenWrongSite.Count == 0;
            return (ok, $"hovering={whenHovering.Count}, wrongSite={whenWrongSite.Count}");
        });
    }

    private static void RunAutoGiftsSelfTests(IContentCatalog catalog, Action<string, Func<(bool Passed, string Reason)>> check)
    {
        const string siteId = "test.site";
        var now = WorldDate.Initial;

        static WorldCharacter MakePerson(string id, string name, string loc)
        {
            var look = new LookRecord
            {
                Base = "human_male",
                Race = "human",
                Choice = new Dictionary<string, string?>(),
                Colors = new Dictionary<string, string?>(),
                Shape = new Dictionary<string, int>(),
                SkinTraits = new Dictionary<string, string?>(),
                HairMirror = false,
                EyeMirror = false,
                BrowMirror = false,
                MarkStyles = new Dictionary<string, JsonElement>(),
                Extra = new Dictionary<string, JsonElement>()
            };
            var profile = new CharacterProfile(
                name, "男", look,
                Array.Empty<string>(), Array.Empty<string>(),
                new Dictionary<string, int>(), new Dictionary<string, double>(),
                "method.basic");
            return new WorldCharacter(id, profile, 20, "origin.test", "balanced", "炼气", 3, 0, loc, "group.test", "散修");
        }

        static bool IsSellableDef(ItemDefinition d) =>
            !d.IsBound
            && MarketRules.IsShopTradeable(d)
            && d.BaseValueStones > 0
            && d.Equipment == null
            && d.Container == null
            && !string.Equals(d.Id, "item.identity_token", StringComparison.Ordinal);

        ItemDefinition herbA = catalog.Items.All.First(d => d.Category == "herb" && IsSellableDef(d));
        ItemDefinition distinctSellable = catalog.Items.All.First(d => d.Id != herbA.Id && IsSellableDef(d));
        ItemDefinition unsellable = catalog.Items.All.First(d =>
            d.Equipment == null
            && d.Container == null
            && !string.Equals(d.Id, "item.identity_token", StringComparison.Ordinal)
            && (d.IsBound || !MarketRules.IsShopTradeable(d) || d.BaseValueStones <= 0));
        ItemDefinition[] fillers = catalog.Items.All
            .Where(d => d.Id != herbA.Id && d.Id != distinctSellable.Id && d.Id != unsellable.Id
                && d.Equipment == null && d.Container == null
                && !EquipmentRules.TakesNoCarrySlot(new ItemStack(d.Id, 1), catalog.Items))
            .Take(EquipmentRules.BaseCarrySlots)
            .ToArray();

        var sender = MakePerson("npc.sender", "Sender", siteId);
        var blocked = MakePerson("npc.blocked", "Blocked", siteId);
        var playerBase = MakePerson("player", "Player", siteId);
        int bagCap = fillers.Length;
        var nearlyFull = playerBase;
        for (int i = 0; i < bagCap - 1; i++)
        {
            nearlyFull = ItemOperations.Grant(nearlyFull, fillers[i].Id, 1);
        }

        WorldSnapshot BuildWorld(WorldCharacter p, IReadOnlyList<PlayerLetter> letters, IReadOnlyList<string>? blockedIds = null) =>
            new WorldSnapshot(
                156, catalog.ContentVersion, Guid.NewGuid(), DateTimeOffset.UtcNow,
                "scenario.test", "country.test", new[] { "county.test" }, "county.test",
                p.PersonId, now, 12345, new[] { p, sender, blocked }, Array.Empty<WorldRelation>(),
                new Dictionary<string, int>(), Array.Empty<WorldMessage>(),
                Letters: letters,
                Comms: blockedIds == null ? null : new CommsState(Blocked: blockedIds));

        check("AutoGifts AcceptAll handles bag overflow and recovery", () =>
        {
            int startUsed = EquipmentRules.UsedCarrySlotsNow(nearlyFull, catalog.Items);
            int cap = EquipmentRules.CarryCapacity(nearlyFull, catalog.Items, catalog.Effects, catalog.Engravings);
            if (startUsed != bagCap - 1 || cap != bagCap)
            {
                return (false, $"unexpected starting bag {startUsed}/{cap} (expected {bagCap - 1}/{bagCap})");
            }

            var letters = new[]
            {
                new PlayerLetter("gift.1", "gift", sender.PersonId, now, "craft:made", Gift: new ItemStack(herbA.Id, 1)),
                new PlayerLetter("gift.2", "gift", sender.PersonId, now.AdvanceDays(1), "craft:made", Gift: new ItemStack(herbA.Id, 1)),
                new PlayerLetter("gift.3", "gift", sender.PersonId, now.AdvanceDays(2), "craft:made", Gift: new ItemStack(distinctSellable.Id, 1)),
                new PlayerLetter("gift.4", "repay", sender.PersonId, now.AdvanceDays(3), "repay", GiftStones: 150),
                new PlayerLetter("gift.5", "gift", blocked.PersonId, now.AdvanceDays(4), "craft:made", Gift: new ItemStack(distinctSellable.Id, 1))
            };
            var world = BuildWorld(nearlyFull, letters, new[] { blocked.PersonId });
            var relations = RelationLedger.FromSnapshot(world.Relations, world.Favours);
            var messages = new MessageLedger(new MessagePropagationService());
            var outcomes = new InteractionOutcomeService(catalog);

            var r1 = AutoGifts.AcceptAll(world, catalog, relations, messages, outcomes);
            bool phase1 = r1.AcceptedItemCount == 2
                && r1.AcceptedStoneGiftCount == 1
                && r1.StonesGained == 150
                && r1.OverflowCount == 1
                && r1.BagUsed == bagCap && r1.BagCapacity == bagCap
                && r1.RemainingPendingCount == 1
                && r1.World.LetterList.Single(l => l.Id == "gift.3").Reply == null
                && r1.World.LetterList.Single(l => l.Id == "gift.1").Reply == GiftLetterService.Taken
                && r1.World.LetterList.Single(l => l.Id == "gift.2").Reply == GiftLetterService.Taken
                && r1.World.LetterList.Single(l => l.Id == "gift.4").Reply == GiftLetterService.Taken
                && r1.World.LetterList.Single(l => l.Id == "gift.5").Reply == null;

            var freedPlayer = ItemOperations.Remove(r1.World.PlayerCharacter, fillers[0].Id, 1).Person;
            var worldFreed = BuildWorld(freedPlayer, r1.World.LetterList, new[] { blocked.PersonId });
            var r2 = AutoGifts.AcceptAll(worldFreed, catalog, relations, messages, outcomes);
            bool phase2 = r2.AcceptedItemCount == 1
                && r2.OverflowCount == 0
                && r2.RemainingPendingCount == 0
                && r2.World.LetterList.Single(l => l.Id == "gift.3").Reply == GiftLetterService.Taken;

            return (phase1 && phase2,
                $"p1(acc={r1.AcceptedItemCount},stone={r1.AcceptedStoneGiftCount},ovf={r1.OverflowCount},bag={r1.BagUsed}/{r1.BagCapacity}), p2(acc={r2.AcceptedItemCount},rem={r2.RemainingPendingCount})");
        });

        check("AutoGifts SellAll sells at market rate on full bag and skips unsellable", () =>
        {
            var fullBag = ItemOperations.Grant(nearlyFull, fillers[^1].Id, 1);
            int startUsed = EquipmentRules.UsedCarrySlotsNow(fullBag, catalog.Items);
            int cap = EquipmentRules.CarryCapacity(fullBag, catalog.Items, catalog.Effects, catalog.Engravings);
            if (startUsed != bagCap || cap != bagCap)
            {
                return (false, $"unexpected full bag {startUsed}/{cap} (expected {bagCap}/{bagCap})");
            }

            var letters = new[]
            {
                new PlayerLetter("sell.1", "gift", sender.PersonId, now, "craft:made", Gift: new ItemStack(herbA.Id, 2)),
                new PlayerLetter("sell.2", "repay", sender.PersonId, now.AdvanceDays(1), "repay", GiftStones: 80),
                new PlayerLetter("sell.3", "gift", sender.PersonId, now.AdvanceDays(2), "craft:made", Gift: new ItemStack(unsellable.Id, 1))
            };
            var world = BuildWorld(fullBag, letters);
            var summary = AutoGifts.SummarizePending(world, catalog);
            long marketQuote = new MarketService(catalog).QuoteTotal(world, playerBase.PersonId, herbA.Id, 2, slotId: "");

            var relations = RelationLedger.FromSnapshot(world.Relations, world.Favours);
            var messages = new MessageLedger(new MessagePropagationService());
            var outcomes = new InteractionOutcomeService(catalog);
            var res = AutoGifts.SellAll(world, catalog, relations, messages, outcomes);

            long expectedTotal = marketQuote + 80;
            bool ok = summary.TotalCount == 3
                && summary.SellableItemCount == 1
                && summary.StoneGiftCount == 1
                && summary.UnsellableItemCount == 1
                && summary.EstimatedSellStones == marketQuote
                && res.SoldItemCount == 1
                && res.AcceptedStoneGiftCount == 1
                && res.SkippedUnsellableCount == 1
                && res.StonesGained == expectedTotal
                && res.World.PlayerCharacter.SpiritStones == fullBag.SpiritStones + expectedTotal
                && res.BagUsed == bagCap && res.BagCapacity == bagCap
                && res.World.LetterList.Single(l => l.Id == "sell.1").Reply == GiftLetterService.Taken
                && res.World.LetterList.Single(l => l.Id == "sell.2").Reply == GiftLetterService.Taken
                && GiftLetterService.IsPending(res.World.LetterList.Single(l => l.Id == "sell.3"));

            return (ok,
                $"summary(est={summary.EstimatedSellStones},quote={marketQuote}), sold={res.SoldItemCount}, stone={res.AcceptedStoneGiftCount}, skip={res.SkippedUnsellableCount}, gained={res.StonesGained}");
        });

        check("AutoPet pets eligible garden beasts, skips maxed/away/already-petted, resets next day, and collects basket", () =>
        {
            var homeCounty = catalog.Counties.First(c => c.ScenarioHomeLocations != null && c.ScenarioHomeLocations.Count > 0);
            var homePair = homeCounty.ScenarioHomeLocations!.First();
            string scenarioId = homePair.Key;
            string home = homePair.Value;
            var homePlayer = playerBase with { LocationId = home };
            string spId = catalog.BeastCatalog.Species.First().Id;

            BeastCompanion MakeBeast(string id, string name, int affinity, long pettedDay, bool inGarden, bool alive = true, bool sectBoarded = false) =>
                new(
                    BeastId: id,
                    SpeciesId: spId,
                    Name: name,
                    OwnerId: playerBase.PersonId,
                    Realm: "炼气",
                    Stage: 3,
                    Contract: BeastContract.Companion,
                    BondedAt: now,
                    Injuries: Array.Empty<Injury>(),
                    DeathAt: alive ? null : now,
                    CurrentVitality: 100,
                    BoardedAt: inGarden ? home : (sectBoarded ? "sect.slot" : ""),
                    Satiety: 80,
                    InGarden: inGarden,
                    Affinity: affinity,
                    PettedDay: pettedDay);

            var bEligible = MakeBeast("b.elig", "小狐", 40, -1, inGarden: true);
            var bAlready = MakeBeast("b.done", "小狼", 40, now.TotalDays, inGarden: true);
            var bMaxed = MakeBeast("b.max", "满好感", 100, -1, inGarden: true);
            var bAway = MakeBeast("b.away", "外出兽", 40, -1, inGarden: true);
            var bDead = MakeBeast("b.dead", "故去兽", 40, -1, inGarden: true, alive: false);
            var bSect = MakeBeast("b.sect", "宗门兽", 40, -1, inGarden: false, sectBoarded: true);

            var expBook = new BeastExpeditionBook(new[]
            {
                new BeastExpeditionRecord(
                    ExpeditionId: "exp.1",
                    RouteId: "route.1",
                    WeatherId: "clear",
                    MainBeastId: bAway.BeastId,
                    SubBeastId: "",
                    DepartedOn: now,
                    NextOn: now.AdvanceDays(3),
                    Phase: BeastExpeditionPhase.Traveling,
                    StepIndex: 0,
                    TotalLegs: 2,
                    Hp: 100,
                    MaxHp: 100)
            });

            var garden = new BeastGardenState(
                Repaired: true,
                Basket: new[] { new ItemStack(herbA.Id, 2) });

            var testWorld = BuildWorld(homePlayer, Array.Empty<PlayerLetter>()) with
            {
                ScenarioId = scenarioId,
                HomeCountyId = homeCounty.Id,
                Beasts = new[] { bEligible, bAlready, bMaxed, bAway, bDead, bSect },
                BeastGarden = garden,
                BeastExpeditions = expBook,
                PlayerHoldings = new[] { home }
            };

            var found = AutoPet.FindPettableBeasts(testWorld, catalog, out int maxed);
            var petOutcome = AutoPet.PetAllEligible(testWorld, catalog);
            var afterBeast = petOutcome.FinalWorld.Beasts!.Single(b => b.BeastId == "b.elig");

            // Next day reset check
            var nextDayWorld = petOutcome.FinalWorld with { CurrentDate = now.AdvanceDays(1) };
            var nextDayFound = AutoPet.FindPettableBeasts(nextDayWorld, catalog, out _);

            // Away from cave check
            var awayWorld = testWorld with
            {
                Characters = testWorld.Characters.Select(c => c.PersonId == playerBase.PersonId ? c with { LocationId = "other.loc" } : c).ToArray()
            };
            var awayFound = AutoPet.FindPettableBeasts(awayWorld, catalog, out _);

            // Basket collect check
            var basketOutcome = AutoPet.CollectGardenBasket(petOutcome.FinalWorld, catalog);

            // Hungry alert check
            var hungryWorld = testWorld with
            {
                Beasts = new[] { bEligible with { Satiety = 0 } },
                BeastTrough = Array.Empty<ItemStack>()
            };
            var alerts = AutoPet.GetPetCareAlerts(hungryWorld, catalog);

            bool ok = found.Count == 1 && found[0].BeastId == "b.elig"
                && maxed == 1
                && petOutcome.PettedNames.Count == 1
                && afterBeast.Affinity == 41
                && afterBeast.PettedDay == now.TotalDays
                && nextDayFound.Count == 2 // b.elig and b.done both reset next day
                && awayFound.Count == 0
                && basketOutcome.CollectedCount == 2
                && (basketOutcome.FinalWorld.BeastGarden?.Basket?.Count ?? 0) == 0
                && alerts.Count > 0;

            return (ok,
                $"found={found.Count}, maxed={maxed}, aff={afterBeast.Affinity}, nextDay={nextDayFound.Count}, away={awayFound.Count}, basket={basketOutcome.CollectedCount}, alerts={alerts.Count}");
        });

        check("SmartPetAi & SmartAllyAi never modify enemy units (wild beasts, NPC beasts, enemy humans, enemy puppets)", () =>
        {
            var localKits = BattleBench.Kits(catalog);
            var baseSetup = BattleBench.Begin(
                MakeMatchup("self-test-iso", Human(localKits.First(k => k.Book.Class == "fire"), new Tier("筑基", 5)),
                    Human(localKits.First(k => k.Book.Class == "sword"), new Tier("筑基", 5))).Slots,
                BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup;

            var playerUnit = baseSetup.Units.First(u => u.IsPlayer);
            var enemyHuman = baseSetup.Units.First(u => u.Team != playerUnit.Team);
            var origBrain = enemyHuman.Brain ?? baseSetup.Brain;

            var beastSpec = new UnitSpec
            {
                Id = enemyHuman.Spec.Id,
                Actor = UnitActor.Static,
                Height = enemyHuman.Spec.Height,
                Speed = enemyHuman.Spec.Speed,
                Hover = enemyHuman.Spec.Hover,
                Skills = enemyHuman.Spec.Skills,
                Behavior = enemyHuman.Spec.Behavior,
                Pounce = enemyHuman.Spec.Pounce
            };
            var enemyWildBeast = enemyHuman with
            {
                Id = "foe.wild",
                IsPlayer = false,
                OwnerId = null,
                Principal = false,
                Spec = beastSpec,
                Brain = origBrain with { LeadMin = 0.7, LeadMax = 0.9, PlantToCast = true }
            };
            var enemyNpcBeast = enemyWildBeast with { Id = "foe.npc_beast", OwnerId = "npc.owner" };
            var playerBeast = enemyWildBeast with { Id = "ally.pet", Team = playerUnit.Team, OwnerId = playerUnit.Id };
            var enemyPuppet = enemyHuman with { Id = "foe.puppet", Principal = false };

            bool prevEnabled = ModConfig.Current.Enabled;
            bool prevPet = ModConfig.Current.SmartPetAi;
            bool prevAlly = ModConfig.Current.SmartAllyAi;
            try
            {
                ModConfig.Current.Enabled = true;
                ModConfig.Current.SmartPetAi = true;
                ModConfig.Current.SmartAllyAi = true;

                var testSetup = baseSetup with
                {
                    Units = new[] { playerUnit, playerBeast, enemyHuman, enemyWildBeast, enemyNpcBeast },
                    Summons = new Dictionary<string, IReadOnlyList<UnitStart>>
                    {
                        [enemyHuman.Id] = new[] { enemyPuppet }
                    }
                };
                var world = new CombatWorld(testSetup);
                var outSetup = (CombatSetup)AccessTools.Field(typeof(CombatWorld), "_setup")!.GetValue(world)!;
                var outWild = outSetup.Units.First(u => u.Id == "foe.wild").Brain!;
                var outNpcBeast = outSetup.Units.First(u => u.Id == "foe.npc_beast").Brain!;
                var outEnemyHuman = outSetup.Units.First(u => u.Id == enemyHuman.Id).Brain!;
                var outEnemyPuppet = outSetup.Summons[enemyHuman.Id][0].Brain!;
                var outPlayerBeast = outSetup.Units.First(u => u.Id == "ally.pet").Brain!;

                bool isolated = outWild.LeadMin == 0.7 && outWild.PlantToCast
                    && outNpcBeast.LeadMin == 0.7 && outNpcBeast.PlantToCast
                    && outEnemyHuman.LeadMin == origBrain.LeadMin
                    && outEnemyPuppet.LeadMin == origBrain.LeadMin
                    && outPlayerBeast.LeadMin == 0.2 && !outPlayerBeast.PlantToCast;

                var npcOnlySetup = testSetup with
                {
                    Units = new[] { enemyHuman with { Team = 0 }, enemyWildBeast },
                    Summons = new Dictionary<string, IReadOnlyList<UnitStart>>()
                };
                var npcWorld = new CombatWorld(npcOnlySetup);
                var npcUnits = (System.Collections.IList)AccessTools.Field(typeof(CombatWorld), "_units")!.GetValue(npcWorld)!;
                var npcUnit = npcUnits[0]!;
                bool noPlayerLeak = !SmartPetAi.IsRuntimeAlliedCompanion(npcUnit, npcOnlySetup);

                return (isolated && noPlayerLeak,
                    $"wildLead={outWild.LeadMin}, npcBeastLead={outNpcBeast.LeadMin}, petLead={outPlayerBeast.LeadMin}, petNoPlant={!outPlayerBeast.PlantToCast}, noPlayerLeak={noPlayerLeak}");
            }
            finally
            {
                ModConfig.Current.Enabled = prevEnabled;
                ModConfig.Current.SmartPetAi = prevPet;
                ModConfig.Current.SmartAllyAi = prevAlly;
            }
        });

        check("AutoPet basket alerts count summed stack quantities against BasketCap", () =>
        {
            var baseWorld = BuildWorld(playerBase, Array.Empty<PlayerLetter>());
            var singleStacks = Enumerable.Range(0, 15)
                .Select(i => new ItemStack($"item.test_{i}", 1))
                .ToArray();
            var doubleStacks = Enumerable.Range(0, 15)
                .Select(i => new ItemStack($"item.test_{i}", 2))
                .ToArray();
            var wLow = baseWorld with { BeastGarden = new BeastGardenState(Repaired: true, Basket: singleStacks) };
            var wHigh = baseWorld with { BeastGarden = new BeastGardenState(Repaired: true, Basket: doubleStacks) };

            var lowAlerts = AutoPet.GetPetCareAlerts(wLow, catalog);
            var highAlerts = AutoPet.GetPetCareAlerts(wHigh, catalog);
            bool ok = lowAlerts.Count == 0 && highAlerts.Any(a => a.Contains($"30/{catalog.BeastTamingModel.Garden.BasketCap}"));
            return (ok, $"low={lowAlerts.Count}, high=[{string.Join("; ", highAlerts)}]");
        });

        check("AutoPet trough food & medicine alerts use BeastSatiety/BeastMedicine rules", () =>
        {
            var wound = new Injury(InjuryGrade.Light, "伤", WorldDate.Initial);
            var hungryInjured = new BeastCompanion("beast.test_1", "beast.ember_tiger", "Tiger", playerBase.PersonId, "金丹", 1, BeastContract.Companion, WorldDate.Initial)
            {
                Satiety = 0,
                Injuries = new[] { wound }
            };
            // Random non-food/non-med items in trough must NOT silence alerts
            string nonFoodId = catalog.Items.All.First(i => i.Category != "food" && catalog.BeastTamingModel.Satiety.FoodValue(i.Id) == 0 && !Xgame.Application.Beasts.BeastMedicine.IsMedicine(new ItemStack(i.Id, 1), catalog)).Id;
            string nonMedPillId = catalog.Items.All.First(i => i.Category == "pill" && !Xgame.Application.Beasts.BeastMedicine.IsMedicine(new ItemStack(i.Id, 1), catalog)).Id;
            var wFalseSupply = BuildWorld(playerBase, Array.Empty<PlayerLetter>()) with
            {
                Beasts = new[] { hungryInjured },
                BeastTrough = new[] { new ItemStack(nonFoodId, 1), new ItemStack(nonMedPillId, 1) }
            };
            var alertsBad = AutoPet.GetPetCareAlerts(wFalseSupply, catalog);
            bool triggersBoth = alertsBad.Any(a => a.Contains("hungry") || a.Contains("饥饿"))
                && alertsBad.Any(a => a.Contains("medicine") || a.Contains("缺药"));

            // Real diet-compatible food + wound-healing pill DO silence alerts
            string tigerDiet = catalog.BeastCatalog.Species.First(s => s.Id == "beast.ember_tiger").Diet;
            string realFoodId = catalog.Items.All.First(i => Xgame.Application.Beasts.BeastSatiety.ValueFor(new ItemStack(i.Id, 1), tigerDiet, catalog) > 0).Id;
            string realMedId = "item.golden_bone_pill";
            var wRealSupply = wFalseSupply with
            {
                BeastTrough = new[] { new ItemStack(realFoodId, 1), new ItemStack(realMedId, 1) }
            };
            var alertsGood = AutoPet.GetPetCareAlerts(wRealSupply, catalog);
            bool clearsBoth = alertsGood.Count == 0;
            return (triggersBoth && clearsBoth, $"triggersBoth={triggersBoth}, clearsBoth={clearsBoth}, bad=[{string.Join("; ", alertsBad)}], good=[{string.Join("; ", alertsGood)}]");
        });

        check("AutoPet trough alerts skip away/sect-boarded beasts, keep their awakenings, and ignore SkipTroughPill", () =>
        {
            var wound = new Injury(InjuryGrade.Light, "伤", WorldDate.Initial);
            BeastCompanion Needy(string id) => new(id, "beast.ember_tiger", id, playerBase.PersonId, "金丹", 1, BeastContract.Companion, WorldDate.Initial)
            {
                Satiety = 0,
                Injuries = new[] { wound },
                AwakeningPending = true
            };
            var away = Needy("beast.test_away");
            var sect = Needy("beast.test_sect") with { BoardedAt = "sect.slot", InGarden = false };
            var skipPill = Needy("beast.test_skip") with { SkipTroughPill = true, AwakeningPending = false };
            var expBook = new BeastExpeditionBook(new[]
            {
                new BeastExpeditionRecord("exp.test", "route.1", "clear", away.BeastId, "", WorldDate.Initial,
                    WorldDate.Initial.AdvanceDays(3), BeastExpeditionPhase.Traveling, 0, 2, 100, 100)
            });
            var baseWorld = BuildWorld(playerBase, Array.Empty<PlayerLetter>()) with
            {
                BeastExpeditions = expBook,
                BeastTrough = Array.Empty<ItemStack>()
            };

            static bool Has(IReadOnlyList<string> a, string en, string zh, int n)
                => a.Any(x => (x.Contains(en) || x.Contains(zh)) && x.StartsWith($"{n} ", StringComparison.Ordinal));
            static bool Lacks(IReadOnlyList<string> a, string en, string zh)
                => !a.Any(x => x.Contains(en) || x.Contains(zh));

            var awayOnly = AutoPet.GetPetCareAlerts(baseWorld with { Beasts = new[] { away } }, catalog);
            var sectOnly = AutoPet.GetPetCareAlerts(baseWorld with { Beasts = new[] { sect } }, catalog);
            var skipOnly = AutoPet.GetPetCareAlerts(baseWorld with { Beasts = new[] { skipPill } }, catalog);
            var mixed = AutoPet.GetPetCareAlerts(baseWorld with { Beasts = new[] { away, sect, skipPill } }, catalog);

            bool awayOk = baseWorld.IsBeastAway(away.BeastId)
                && Lacks(awayOnly, "hungry", "饥饿") && Lacks(awayOnly, "medicine", "缺药") && Has(awayOnly, "awakening", "觉醒", 1);
            bool sectOk = sect.IsSectBoarded
                && Lacks(sectOnly, "hungry", "饥饿") && Lacks(sectOnly, "medicine", "缺药") && Has(sectOnly, "awakening", "觉醒", 1);
            bool skipOk = skipPill.SkipTroughPill
                && Has(skipOnly, "hungry", "饥饿", 1) && Has(skipOnly, "medicine", "缺药", 1);
            bool mixedOk = Has(mixed, "hungry", "饥饿", 1) && Has(mixed, "medicine", "缺药", 1) && Has(mixed, "awakening", "觉醒", 2);

            return (awayOk && sectOk && skipOk && mixedOk,
                $"away={awayOk} [{string.Join("; ", awayOnly)}], sect={sectOk} [{string.Join("; ", sectOnly)}], skip={skipOk} [{string.Join("; ", skipOnly)}], mixed={mixedOk} [{string.Join("; ", mixed)}]");
        });
    }
}
