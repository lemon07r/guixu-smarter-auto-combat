using System.Text.Json;
using HarmonyLib;
using SmarterAutoCombat;
using Xgame.Application.Cognition;
using Xgame.Application.Contracts;
using Xgame.Application.NewGame;
using Xgame.Application.World;
using Xgame.Domain.Cultivation;
using Xgame.Domain.World;

namespace SmarterAutoBench;

internal static partial class Program
{
    private const string WorkRequiredTag = "container.work_required";
    private const string PurchaseRequiredTag = "container.purchase_required";

    // Exercises the real Harmony-patched TreasureCacheService on a game-generated world.
    private static void RunTreasureCacheSelfTests(IContentCatalog catalog, Action<string, Func<(bool Passed, string Reason)>> check)
    {
        var harmony = new Harmony("smarter.auto_combat.bench.treasure");
        TreasureCaches.Apply(harmony);
        check("TreasureCaches hooks bound", () => TreasureCaches.Active
            ? (true, "Act and KnownCaches prefixes applied") : (false, "TreasureCaches.Active is false"));
        if (!TreasureCaches.Active)
        {
            return;
        }

        var cfg = ModConfig.Current;
        bool savedReveal = cfg.RevealTreasureCaches;
        bool savedEnabled = cfg.Enabled;
        try
        {
            var profile = new CharacterRollService(catalog).Roll("测试", "男", 12345);
            var country = catalog.Countries.First(c => c.Playable);
            var county = catalog.Counties.First(c => c.Playable && c.CountryId == country.Id);
            var baseWorld = new WorldCreationService(catalog).Create(
                new NewGameDraft("old_cave_heir", country.Id, county.Id, profile), worldSeed: 424242);

            var caches = TreasureCaches.CurrentCaches(baseWorld);
            LootContainerState? FirstGuard(string guard) => caches.FirstOrDefault(c =>
                TreasureCacheLot.Of(c)!.Guard == guard && !TreasureCacheService.Known(baseWorld, c));
            var plain = FirstGuard("none");
            var craft = FirstGuard("craft");
            var beast = FirstGuard("beast");
            string elsewhere = caches.Select(c => c.LocationId).FirstOrDefault(l => l != plain?.LocationId) ?? "";

            check("TreasureCaches fixture has unknown none/craft/beast caches", () =>
                (plain != null && craft != null && beast != null && elsewhere.Length > 0,
                    $"{caches.Count} current caches; none={plain?.Id}, craft={craft?.Id}, beast={beast?.Id}"));
            if (plain == null || craft == null || beast == null || elsewhere.Length == 0)
            {
                return;
            }

            WorldSnapshot WithPlayer(WorldSnapshot w, Func<WorldCharacter, WorldCharacter> map)
            {
                var p = map(w.PlayerCharacter);
                return w with { Characters = w.Characters.Select(c => c.PersonId == p.PersonId ? p : c).ToArray() };
            }
            WorldSnapshot AtSite(WorldSnapshot w, string loc) => WithPlayer(w, p => p with { LocationId = loc });
            int Vitality(WorldSnapshot w) => VitalsModel.CurrentVitality(w.PlayerCharacter, catalog.CultivationModel, catalog.CultivationMethods);
            int VitalityCap(WorldSnapshot w) => VitalsModel.VitalityCap(w.PlayerCharacter, catalog.CultivationModel, catalog.CultivationMethods);
            int Focus(WorldSnapshot w) => VitalsModel.CurrentFocus(w.PlayerCharacter, catalog.CultivationModel, catalog.CultivationMethods,
                catalog.Items, catalog.Effects, catalog.Engravings, catalog.CombatMethods);
            int FocusCap(WorldSnapshot w) => VitalsModel.FocusCap(w.PlayerCharacter, catalog.CultivationModel, catalog.CultivationMethods,
                catalog.Items, catalog.Effects, catalog.Engravings, catalog.CombatMethods);
            WorldSnapshot WithVitality(WorldSnapshot w, int v) => WithPlayer(w, p => VitalsModel.WithVitality(p, catalog.CultivationModel, v, catalog.CultivationMethods));
            WorldSnapshot WithFullFocus(WorldSnapshot w) => WithPlayer(w, p => VitalsModel.WithFocus(p, catalog.CultivationModel, FocusCap(w),
                catalog.CultivationMethods, catalog.Items, catalog.Effects, catalog.Engravings, catalog.CombatMethods));
            int Facts(WorldSnapshot w) => ItemInstanceKnowledge.FactsOf(w, w.PlayerPersonId, TreasureCacheService.KnownFact).Count();
            LootContainerState CacheIn(WorldSnapshot w, string id) => w.LootContainerList.Single(c => c.Id == id);
            bool Sealed(WorldSnapshot w, string id) => CacheIn(w, id).Body!.Tags.Contains(WorkRequiredTag);
            bool Unsealed(WorldSnapshot w, string id) => CacheIn(w, id).Body!.Tags.All(t => t != WorkRequiredTag && t != PurchaseRequiredTag);
            bool Known(WorldSnapshot w, string id) => TreasureCacheService.Known(w, CacheIn(w, id));
            int NativeKnownCount(WorldSnapshot w) => TreasureCaches.CurrentCaches(w).Count(c => TreasureCacheService.Known(w, c));
            string Refused(TreasureCacheOutcome o, WorldSnapshot input, string id) =>
                $"accepted={o.Accepted}, sameWorld={ReferenceEquals(o.World, input)}, known={Known(o.World, id)}, msg={o.Message}";

            var atPlain = WithVitality(AtSite(baseWorld, plain.LocationId), VitalityCap(baseWorld));
            var atBeast = AtSite(baseWorld, beast.LocationId);
            var atCraft = WithFullFocus(AtSite(baseWorld, craft.LocationId));

            void CheckOff(string name, WorldSnapshot reference)
            {
                check(name, () =>
                {
                    cfg.RevealTreasureCaches = false;
                    var known = TreasureCacheService.KnownCaches(atPlain);
                    var brief = TreasureCacheService.At(atPlain, catalog, plain.Id);
                    var outcome = TreasureCacheService.Act(atPlain, catalog, plain.Id, "open");
                    var stillKnown = TreasureCacheService.KnownCaches(reference);
                    bool ok = known.Count == NativeKnownCount(atPlain) && brief == null
                        && !outcome.Accepted && ReferenceEquals(outcome.World, atPlain)
                        && stillKnown.Count == NativeKnownCount(reference);
                    return (ok, $"known={known.Count} (native {NativeKnownCount(atPlain)}), brief={brief != null}, open: {Refused(outcome, atPlain, plain.Id)}, referenceKnown={stillKnown.Count}");
                });
            }

            cfg.Enabled = false; // Reveal is independent of the combat AI switch.
            CheckOff("TreasureCaches off is vanilla", atPlain);

            check("TreasureCaches reveal lists current caches without recording", () =>
            {
                cfg.RevealTreasureCaches = true;
                string before = JsonSerializer.Serialize(atPlain);
                int factsBefore = Facts(atPlain);
                var known = TreasureCacheService.KnownCaches(atPlain);
                var brief = TreasureCacheService.At(atPlain, catalog, plain.Id);
                var remote = TreasureCacheService.At(atPlain, catalog, beast.Id);
                bool ok = known.Count == caches.Count && known.All(c => c.Id.StartsWith(TreasureCacheService.IdPrefix, StringComparison.Ordinal))
                    && brief != null && brief.Actions.Select(a => a.Id).SequenceEqual(new[] { "open", "leave" })
                    && remote == null && Facts(atPlain) == factsBefore && JsonSerializer.Serialize(atPlain) == before;
                return (ok, $"listed {known.Count}/{caches.Count}, actions=[{string.Join(",", brief?.Actions.Select(a => a.Id) ?? Array.Empty<string>())}], remoteBrief={remote != null}, facts {factsBefore}->{Facts(atPlain)}");
            });

            check("TreasureCaches reveal leaves leave/refusal/remote/held/expired/claim untouched", () =>
            {
                cfg.RevealTreasureCaches = true;
                var leave = TreasureCacheService.Act(atPlain, catalog, plain.Id, "leave");
                var weak = WithVitality(atPlain, Math.Max(1, VitalityCap(atPlain) / 20));
                var refused = TreasureCacheService.Act(weak, catalog, plain.Id, "open");
                var away = AtSite(atPlain, elsewhere);
                var remote = TreasureCacheService.Act(away, catalog, plain.Id, "open");
                var held = WithPlayer(atPlain, p => p with { HeldBy = "npc.captor" });
                var heldOut = TreasureCacheService.Act(held, catalog, plain.Id, "open");
                var expired = atPlain with { CurrentDate = atPlain.CurrentDate.AdvanceDays(400) };
                var expiredOut = TreasureCacheService.Act(expired, catalog, plain.Id, "open");
                var claim = TreasureCacheService.Act(atPlain, catalog, plain.Id, "claim");
                var wrongVerb = TreasureCacheService.Act(atPlain, catalog, plain.Id, "unseal");
                bool ok = leave.Accepted && ReferenceEquals(leave.World, atPlain) && !Known(leave.World, plain.Id)
                    && !refused.Accepted && ReferenceEquals(refused.World, weak) && !Known(refused.World, plain.Id)
                    && !remote.Accepted && ReferenceEquals(remote.World, away)
                    && !heldOut.Accepted && ReferenceEquals(heldOut.World, held)
                    && expiredOut.World.CurrentDate.Year != atPlain.CurrentDate.Year && !expiredOut.Accepted && ReferenceEquals(expiredOut.World, expired)
                    && !claim.Accepted && ReferenceEquals(claim.World, atPlain)
                    && !wrongVerb.Accepted && ReferenceEquals(wrongVerb.World, atPlain);
                return (ok, $"leave[{Refused(leave, atPlain, plain.Id)}] refusal[{Refused(refused, weak, plain.Id)}] remote[{Refused(remote, away, plain.Id)}] " +
                    $"held={heldOut.Accepted}/{ReferenceEquals(heldOut.World, held)} expired={expiredOut.Accepted}/{ReferenceEquals(expiredOut.World, expired)} " +
                    $"claim={claim.Accepted} unseal-on-plain={wrongVerb.Accepted}");
            });

            check("TreasureCaches failed discovery cannot spend resources or start a fight", () =>
            {
                var method = AccessTools.Method(typeof(TreasureCacheService), nameof(TreasureCacheService.Discover));
                var prefix = AccessTools.Method(typeof(Program), nameof(RejectDiscovery));
                harmony.Patch(method, prefix: new HarmonyMethod(prefix));
                try
                {
                    var open = TreasureCacheService.Act(atPlain, catalog, plain.Id, "open");
                    var fight = TreasureCacheService.Act(atBeast, catalog, beast.Id, "fight");
                    return (!open.Accepted && open.Days == 0 && ReferenceEquals(open.World, atPlain)
                        && !fight.Accepted && !fight.Fight && fight.Days == 0 && ReferenceEquals(fight.World, atBeast),
                        $"open={open.Accepted}, fight={fight.Fight}, days={open.Days + fight.Days}");
                }
                finally { harmony.Unpatch(method, prefix); }
            });

            WorldSnapshot? opened = null;
            check("TreasureCaches open charges the normal cost once, then claim", () =>
            {
                cfg.RevealTreasureCaches = true;
                var action = TreasureCacheService.At(atPlain, catalog, plain.Id)!.Actions.Single(a => a.Id == "open");
                int before = Vitality(atPlain);
                var open = TreasureCacheService.Act(atPlain, catalog, plain.Id, "open");
                opened = open.World;
                int after = Vitality(open.World);
                var claimBrief = TreasureCacheService.At(open.World, catalog, plain.Id);
                var claim = TreasureCacheService.Act(open.World, catalog, plain.Id, "claim");
                bool ok = action.Vitality > 0 && open.Accepted && !open.Fight && open.Days == action.Days
                    && before - after == action.Vitality && Known(open.World, plain.Id) && Unsealed(open.World, plain.Id)
                    && Sealed(atPlain, plain.Id) && !Known(atPlain, plain.Id)
                    && claimBrief?.Actions[0].Id == "claim" && claim.Accepted && claim.Days == 0
                    && Vitality(claim.World) == after && Unsealed(claim.World, plain.Id);
                return (ok, $"open accepted={open.Accepted} days={open.Days}, vitality {before}->{after} (cost {action.Vitality}), " +
                    $"known={Known(open.World, plain.Id)}, unsealed={Unsealed(open.World, plain.Id)}, next={claimBrief?.Actions[0].Id}, " +
                    $"claim accepted={claim.Accepted} vitality={Vitality(claim.World)}");
            });

            check("TreasureCaches guardian stays sealed until victory Unseal", () =>
            {
                cfg.RevealTreasureCaches = true;
                var fight = TreasureCacheService.Act(atBeast, catalog, beast.Id, "fight");
                var guardBrief = TreasureCacheService.At(fight.World, catalog, beast.Id);
                var victory = TreasureCacheService.Unseal(fight.World, beast.Id);
                var retreat = TreasureCacheService.Unseal(atBeast, beast.Id);
                bool ok = fight.Accepted && fight.Fight && guardBrief?.Lot.Guard == "beast"
                    && Known(fight.World, beast.Id) && Sealed(fight.World, beast.Id)
                    && Unsealed(victory, beast.Id) && Sealed(retreat, beast.Id) && !Known(atBeast, beast.Id);
                return (ok, $"fight accepted={fight.Accepted} fight={fight.Fight} days={fight.Days}, guard={guardBrief?.Lot.Guard}, " +
                    $"sealedAfterAct={Sealed(fight.World, beast.Id)}, unsealedAfterVictory={Unsealed(victory, beast.Id)}, retreatSealed={Sealed(retreat, beast.Id)}");
            });

            check("TreasureCaches craft cache keeps tier gate and focus cost", () =>
            {
                cfg.RevealTreasureCaches = true;
                var lot = TreasureCacheLot.Of(craft)!;
                var noTier = WithPlayer(atCraft, p => p with { Crafts = CraftState.Empty });
                var gated = TreasureCacheService.Act(noTier, catalog, craft.Id, "unseal");
                var skilled = WithPlayer(atCraft, p => p with
                {
                    Crafts = (p.Crafts ?? CraftState.Empty) with
                    {
                        Tiers = new Dictionary<string, int>(p.Crafts?.Tiers ?? new Dictionary<string, int>(), StringComparer.Ordinal) { [lot.Craft] = lot.Tier }
                    }
                });
                var action = TreasureCacheService.At(skilled, catalog, craft.Id)!.Actions.Single(a => a.Id == "unseal");
                int before = Focus(skilled);
                var unseal = TreasureCacheService.Act(skilled, catalog, craft.Id, "unseal");
                int after = Focus(unseal.World);
                bool ok = lot.Tier > 0 && !gated.Accepted && ReferenceEquals(gated.World, noTier) && !Known(gated.World, craft.Id)
                    && action.Refusal == null && action.Focus == lot.Tier * 5
                    && unseal.Accepted && before - after == action.Focus && Known(unseal.World, craft.Id) && Unsealed(unseal.World, craft.Id);
                return (ok, $"tier {lot.Tier} {lot.Craft}: gated[{Refused(gated, noTier, craft.Id)}], focus {before}->{after} (cost {action.Focus}, refusal={action.Refusal ?? "none"}), " +
                    $"accepted={unseal.Accepted}, unsealed={Unsealed(unseal.World, craft.Id)}");
            });

            CheckOff("TreasureCaches toggled back off is vanilla", opened ?? atPlain);
            check("TreasureCaches toggled off keeps caches discovered while on", () =>
            {
                cfg.RevealTreasureCaches = false;
                var known = opened == null ? Array.Empty<LootContainerState>() : TreasureCacheService.KnownCaches(opened);
                return (known.Count == 1 && known[0].Id == plain.Id, $"known after opening=[{string.Join(",", known.Select(c => c.Id))}] (expected [{plain.Id}])");
            });
        }
        finally
        {
            cfg.RevealTreasureCaches = savedReveal;
            cfg.Enabled = savedEnabled;
        }
    }

    // Simulate a conflicting mod suppressing the discovery write.
    private static bool RejectDiscovery(WorldSnapshot __0, ref WorldSnapshot __result)
    {
        __result = __0;
        return false;
    }
}
