using System.Text.Json;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using SmarterAutoCombat;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Application.Society;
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

        Check("StageAccess binding", () => StageAccess.EnsureBound()
            ? (true, "reflection members bound") : (false, "EnsureBound returned false"));
        Check("player brain lead", () =>
        {
            var brain = SmartBrainFactory.TuneForPlayer(new BrainSpec());
            return (brain.LeadMin == 0.2 && brain.LeadMax == 0.3,
                FormattableString.Invariant($"lead {brain.LeadMin:R}–{brain.LeadMax:R}s (expected 0.2–0.3s)"));
        });
        Check("flying human is not classified as beast-only", () =>
        {
            var baseSetup = BattleBench.Begin(
                MakeMatchup("self-test-fly", Human(kits.Single(k => k.Book.Class == "fire"), new Tier("筑基", 5)),
                    Human(kits.Single(k => k.Book.Class == "fire"), new Tier("筑基", 5))).Slots,
                BattleBenchMode.Spar, catalog, SelfTestSeed).Session.Setup;
            var flyingUnits = baseSetup.Units.Select(u => u.IsPlayer ? u : u with { Body = StageSpace.Flying }).ToArray();
            bool beastsOnly = SmartCombatPatches.IsBeastsOnly(baseSetup with { Units = flyingUnits });
            return (!beastsOnly, $"beastsOnly={beastsOnly} (expected False for flying UnitActor.Sprite)");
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
        var cfg = ModConfig.Current;
        var saved = (cfg.Enabled, cfg.UsePills, cfg.UseTalismans, cfg.AllowAutoFlee, cfg.EconomyMode, cfg.EconomyLiftHpPct);
        try
        {
            cfg.Enabled = true;
            cfg.UsePills = true;
            cfg.UseTalismans = true;
            cfg.AllowAutoFlee = false;
            cfg.EconomyLiftHpPct = 0;

            (int Talismans, int Pills) RunFights(string mode, BattleBenchSlot[] slots)
            {
                cfg.EconomyMode = mode;
                int talismans = 0, pills = 0;
                for (long seed = SelfTestSeed; seed < SelfTestSeed + SelfTestSeedCount; seed++)
                {
                    var fight = BattleBench.Begin(slots, BattleBenchMode.Spar, catalog, seed);
                    var session = fight.Session;
                    string playerId = session.PlayerId ?? throw new InvalidOperationException("Missing player in spar setup.");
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

                        talismans += events.Count(e => e.Kind == CombatEventKind.Cast && e.Source == playerId &&
                            e.Skill?.Contains("talisman", StringComparison.Ordinal) == true);
                    }
                    pills += session.Snapshot.Units.Single(u => u.Id == playerId).PillsTaken;
                }
                return (talismans, pills);
            }

            Check("economy off uses talismans", () =>
            {
                var (talismans, pills) = RunFights(Economy.Off, trashSlots);
                return (talismans > 0, $"{talismans} talisman casts, {pills} pills across {SelfTestSeedCount} seeds");
            });
            Check("trash economy saves consumables", () =>
            {
                var (talismans, pills) = RunFights(Economy.Trash, trashSlots);
                return (talismans == 0 && pills == 0,
                    $"{talismans} talisman casts, {pills} pills across {SelfTestSeedCount} seeds");
            });
            Check("economy off uses pills in a mirror", () =>
            {
                var (_, pills) = RunFights(Economy.Off, pillSlots);
                return (pills > 0, $"{pills} pills across {SelfTestSeedCount} seeds");
            });
            Check("always economy suppresses pills in a mirror", () =>
            {
                var (_, pills) = RunFights(Economy.Always, pillSlots);
                return (pills == 0, $"{pills} pills across {SelfTestSeedCount} seeds");
            });
        }
        finally
        {
            (cfg.Enabled, cfg.UsePills, cfg.UseTalismans, cfg.AllowAutoFlee, cfg.EconomyMode, cfg.EconomyLiftHpPct) = saved;
        }

        Check("AutoChat reflection binding", () => AutoChat.EnsureBound()
            ? (true, "AutoChat reflection members bound") : (false, "AutoChat.EnsureBound returned false"));

        RunAutoChatSelfTests(catalog, Check);

        return failures == 0 ? 0 : 1;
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
}
