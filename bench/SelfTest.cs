using Guixu.Stage.Combat;
using SmarterAutoCombat;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;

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

        return failures == 0 ? 0 : 1;
    }
}
