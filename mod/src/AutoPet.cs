using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using HarmonyLib;
using Xgame.Application.Beasts;
using Xgame.Application.Contracts;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Audio;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Screens;
using Xgame.GodotPresentation.Ui;

namespace SmarterAutoCombat;

public static class AutoPet
{
    public sealed record PetAllOutcome(
        WorldSnapshot FinalWorld,
        IReadOnlyList<string> PettedNames,
        int SkippedMaxedCount,
        int FailedCount);

    public sealed record CollectBasketOutcome(
        WorldSnapshot FinalWorld,
        int CollectedCount,
        int RemainingCount,
        string? FailureReason);

    public sealed record PetCareSummary(
        bool AtHome,
        bool GardenRepaired,
        int PettableCount,
        int MaxedCount,
        int BasketCount,
        int BasketCap,
        IReadOnlyList<string> Alerts);

    private static bool _bound;
    private static bool _applied;

    private static MethodInfo _locationReady = null!;
    private static MethodInfo _adoptSim = null!;
    private static MethodInfo _adoptWorld = null!;

    private static FieldInfo _bootstrapRouter = null!;
    private static FieldInfo _routerContext = null!;
    private static FieldInfo _routerCurrentScreen = null!;
    private static FieldInfo _locUi = null!;
    private static FieldInfo _locBuildingRoom = null!;
    private static MethodInfo _buildingRoomRefresh = null!;
    private static MethodInfo _syncSocietyIntoWorld = null!;
    private static MethodInfo _adoptWorldMethod = null!;

    private static bool _checkScheduled;
    private static string _lastAutoRunKey = string.Empty;

    private static bool IsEnglish => _applied && UiText.English;

    private static string SafeT(string? zhText)
    {
        if (string.IsNullOrEmpty(zhText)) return string.Empty;
        if (!_applied) return zhText;
        try { return UiText.T(zhText); }
        catch { return zhText; }
    }

    private static bool EnsureBound()
    {
        if (_bound) return true;
        try
        {
            var loc = typeof(LocationScreen);
            _locationReady = AccessTools.Method(loc, nameof(LocationScreen._Ready))
                ?? throw new MissingMethodException(loc.FullName, nameof(LocationScreen._Ready));
            _locUi = AccessTools.Field(loc, "_ui")
                ?? throw new MissingFieldException(loc.FullName, "_ui");
            _locBuildingRoom = AccessTools.Field(loc, "_buildingRoom")
                ?? throw new MissingFieldException(loc.FullName, "_buildingRoom");
            _buildingRoomRefresh = AccessTools.Method(typeof(BuildingRoomScene), nameof(BuildingRoomScene.Refresh))
                ?? throw new MissingMethodException(typeof(BuildingRoomScene).FullName, nameof(BuildingRoomScene.Refresh));

            var boot = typeof(GameBootstrap);
            var simStepsType = boot.GetNestedType("SimSteps", BindingFlags.NonPublic);
            _adoptSim = (simStepsType != null
                    ? AccessTools.Method(boot, "AdoptSim", new[] { simStepsType, typeof(WorldSnapshot) })
                    : AccessTools.Method(boot, "AdoptSim"))
                ?? throw new MissingMethodException(boot.FullName, "AdoptSim");
            _adoptWorld = AccessTools.Method(boot, "AdoptWorld", new[] { typeof(WorldSnapshot), typeof(bool) })
                ?? throw new MissingMethodException(boot.FullName, "AdoptWorld");
            _adoptWorldMethod = _adoptWorld;
            _syncSocietyIntoWorld = AccessTools.Method(boot, "SyncSocietyIntoWorld", Type.EmptyTypes)
                ?? throw new MissingMethodException(boot.FullName, "SyncSocietyIntoWorld");
            _bootstrapRouter = AccessTools.Field(boot, "_screenRouter")
                ?? throw new MissingFieldException(boot.FullName, "_screenRouter");

            _routerContext = AccessTools.Field(typeof(ScreenRouter), "_context")
                ?? throw new MissingFieldException(typeof(ScreenRouter).FullName, "_context");
            _routerCurrentScreen = AccessTools.Field(typeof(ScreenRouter), "_currentScreen")
                ?? throw new MissingFieldException(typeof(ScreenRouter).FullName, "_currentScreen");

            _bound = true;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_PET_BIND_ERROR: " + ex.Message);
            return false;
        }
    }

    public static void Apply(Harmony harmony)
    {
        if (_applied) return;
        if (!EnsureBound())
        {
            throw new InvalidOperationException("AutoPet reflection binding failed.");
        }
        harmony.Patch(_locationReady, postfix: new HarmonyMethod(typeof(AutoPet), nameof(OnCaveOrTimeEvent)));
        harmony.Patch(_adoptSim, postfix: new HarmonyMethod(typeof(AutoPet), nameof(OnCaveOrTimeEvent)));
        harmony.Patch(_adoptWorld, postfix: new HarmonyMethod(typeof(AutoPet), nameof(OnCaveOrTimeEvent)));
        _applied = true;
    }

    private static void OnCaveOrTimeEvent()
    {
        if (!ModConfig.Current.AutoPet && !ModConfig.Current.AutoCollectBeastBasket)
        {
            return;
        }
        ScheduleDeferredCheck();
    }

    private static void ScheduleDeferredCheck()
    {
        if (_checkScheduled) return;
        _checkScheduled = true;
        Callable.From(TryRunDeferred).CallDeferred();
    }

    private static void TryRunDeferred()
    {
        _checkScheduled = false;
        GameBootstrap? host = SmarterAutoMod.Host;
        if (host == null || !GodotObject.IsInstanceValid(host) || !EnsureBound()) return;
        if (!ModConfig.Current.AutoPet && !ModConfig.Current.AutoCollectBeastBasket) return;

        try
        {
            var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
            var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
            var screen = router == null ? null : _routerCurrentScreen.GetValue(router) as ScreenController;
            if (context == null) return;

            bool busy = IsContextBusy(context);

            if (!busy && screen is LocationScreen locScreen && GodotObject.IsInstanceValid(locScreen))
            {
                if (_locUi.GetValue(locScreen) is ScreenUiManager ui)
                {
                    // Allow "building.room" so crafting/seclusion inside a cave room triggers petting immediately upon completion!
                    bool modalBlocking = ui.IsPopupOpen || (ui.IsPanelOpen && ui.CurrentPanelId != "building.room");
                    if (modalBlocking) busy = true;
                }
            }

            if (busy)
            {
                // Wait as long as it takes: loading a save can open a notice the player may leave up for a while.
                _checkScheduled = true;
                host.GetTree().CreateTimer(0.25).Connect(SceneTreeTimer.SignalName.Timeout, Callable.From(TryRunDeferred));
                return;
            }

            WorldSnapshot? world = _syncSocietyIntoWorld.Invoke(host, null) as WorldSnapshot ?? context.GetActiveWorld();
            if (world == null) return;

            string? home = FamilyBirths.PlayerHome(world, context.Content);
            if (string.IsNullOrEmpty(home) || world.PlayerLocationId != home || !world.PlayerCharacter.IsAlive || world.PlayerHovering || world.RealmRun != null)
            {
                return;
            }

            var pettable = ModConfig.Current.AutoPet
                ? FindPettableBeasts(world, context.Content, out _)
                : new List<BeastCompanion>();
            int basketCount = ModConfig.Current.AutoCollectBeastBasket
                ? BasketHeldCount(world)
                : 0;

            if (pettable.Count == 0 && basketCount == 0)
            {
                // All done: loading an earlier save of the same day must run again.
                _lastAutoRunKey = string.Empty;
                return;
            }

            string dedupKey = $"{world.WorldId}|{world.CurrentDate.TotalDays}|{string.Join(",", pettable.Select(b => b.BeastId))}|{basketCount}|{world.PlayerCharacter.Possessions?.Count ?? 0}";
            if (string.Equals(_lastAutoRunKey, dedupKey, StringComparison.Ordinal)) return;
            _lastAutoRunKey = dedupKey;

            RunBatchInternal(host, world, context.Content, ModConfig.Current.AutoPet, ModConfig.Current.AutoCollectBeastBasket, isManual: false);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_PET_ERR: " + ex.Message);
        }
    }

    // Pure testable core: find all eligible cave garden beasts that can benefit from petting today
    public static List<BeastCompanion> FindPettableBeasts(
        WorldSnapshot world,
        IContentCatalog content,
        out int alreadyMaxedCount)
    {
        alreadyMaxedCount = 0;
        var result = new List<BeastCompanion>();
        string? home = FamilyBirths.PlayerHome(world, content);
        if (string.IsNullOrEmpty(home)
            || world.PlayerLocationId != home
            || !world.PlayerCharacter.IsAlive
            || world.PlayerHovering
            || world.RealmRun != null)
        {
            return result;
        }

        foreach (BeastCompanion beast in BeastGardenService.InGarden(world))
        {
            if (world.IsBeastAway(beast.BeastId)) continue;
            if (BeastGardenService.PettedToday(world, beast)) continue;
            if (beast.Affinity >= 100)
            {
                alreadyMaxedCount++;
                continue;
            }
            result.Add(beast);
        }
        return result;
    }

    public static PetAllOutcome PetAllEligible(WorldSnapshot world, IContentCatalog content)
    {
        var eligible = FindPettableBeasts(world, content, out int maxed);
        if (eligible.Count == 0)
        {
            return new PetAllOutcome(world, Array.Empty<string>(), maxed, 0);
        }

        var svc = new BeastGardenService(content);
        WorldSnapshot cur = world;
        var pettedNames = new List<string>();
        int failed = 0;

        foreach (BeastCompanion b in eligible)
        {
            BeastGardenOutcome outcome = svc.Pet(cur, b.BeastId);
            if (outcome.Accepted)
            {
                cur = outcome.World;
                pettedNames.Add(SafeT(b.Name));
            }
            else
            {
                failed++;
            }
        }

        return new PetAllOutcome(cur, pettedNames, maxed, failed);
    }

    public static CollectBasketOutcome CollectGardenBasket(WorldSnapshot world, IContentCatalog content)
    {
        string? home = FamilyBirths.PlayerHome(world, content);
        if (string.IsNullOrEmpty(home)
            || world.PlayerLocationId != home
            || !world.PlayerCharacter.IsAlive
            || world.PlayerHovering
            || world.RealmRun != null)
        {
            return new CollectBasketOutcome(world, 0, BasketHeldCount(world), null);
        }
        int before = BasketHeldCount(world);
        if (before <= 0)
        {
            return new CollectBasketOutcome(world, 0, 0, null);
        }

        var svc = new BeastGardenService(content);
        BeastGardenOutcome outcome = svc.CollectBasket(world);
        if (!outcome.Accepted)
        {
            return new CollectBasketOutcome(world, 0, before, outcome.Message);
        }

        int after = BasketHeldCount(outcome.World);
        return new CollectBasketOutcome(outcome.World, Math.Max(0, before - after), after, after > 0 ? outcome.Message : null);
    }

    private static int BasketHeldCount(WorldSnapshot world)
        => world.BeastGarden?.BasketItems?.Sum(s => Math.Max(0, s.Quantity)) ?? 0;

    private static int BasketCapOf(IContentCatalog content)
        => Math.Max(1, content.BeastTamingModel.Garden.BasketCap);

    private static bool IsContextBusy(ScreenContext context)
        => (context.World.IsBusy?.Invoke() ?? false)
            || context.World.GetPendingChoice() != null
            || context.World.GetSeclusionBreakthroughAsk?.Invoke() != null
            || context.Combat.PendingBattle() != null
            || RecollectionLocks.Active(context);

    public static IReadOnlyList<string> GetPetCareAlerts(WorldSnapshot world, IContentCatalog content)
    {
        var alerts = new List<string>();
        var garden = world.BeastGarden;
        if (garden != null)
        {
            int basketCount = BasketHeldCount(world);
            int cap = BasketCapOf(content);
            int warnAt = Math.Max(1, (cap * 3) / 4);
            if (basketCount >= warnAt)
            {
                alerts.Add(IsEnglish
                    ? $"Garden basket nearly full ({basketCount}/{cap})"
                    : $"灵兽园储物篮将满（{basketCount}/{cap}）");
            }
        }

        int hungryCount = 0;
        int injuredNoMedCount = 0;
        int awakeningReady = 0;
        var speciesById = content.BeastCatalog.Species.ToDictionary(s => s.Id, StringComparer.Ordinal);

        foreach (BeastCompanion b in world.PlayerBeasts)
        {
            if (!b.IsAlive) continue;
            if (b.AwakeningPending) awakeningReady++;
            // Away (expedition) and sect-boarded beasts never eat/heal from the cave trough
            // (BeastCareService feed loop & BeastMedicine.Treat skip them); SkipTroughPill only
            // gates growth pills, so it must not suppress food/medicine alerts.
            if (b.IsSectBoarded || world.IsBeastAway(b.BeastId)) continue;
            string? diet = speciesById.TryGetValue(b.SpeciesId, out BeastSpecies? sp) ? sp.Diet : null;
            bool hasFoodForBeast = world.BeastTroughItems.Any(s => s.Quantity > 0
                && (!string.IsNullOrEmpty(diet) ? BeastSatiety.ValueFor(s, diet, content) > 0 : BeastSatiety.ValueOf(s, content) > 0));
            if (BeastSatiety.Hungry(b, content) && !hasFoodForBeast) hungryCount++;
            if (b.Injuries != null && b.Injuries.Any(w => !BeastMedicine.TroughCures(world.BeastTroughItems, w, content))) injuredNoMedCount++;
        }

        if (hungryCount > 0)
        {
            alerts.Add(IsEnglish
                ? $"{hungryCount} beast(s) hungry: no diet-compatible food in trough"
                : $"{hungryCount} 只灵兽饥饿：食槽无粮或口粮不合食性");
        }
        if (injuredNoMedCount > 0)
        {
            alerts.Add(IsEnglish
                ? $"{injuredNoMedCount} wounded/toxic beast(s): no matching medicine in trough"
                : $"{injuredNoMedCount} 只灵兽带伤/中毒：食槽缺药或药不对症");
        }
        if (awakeningReady > 0)
        {
            alerts.Add(IsEnglish
                ? $"{awakeningReady} beast(s) ready for awakening"
                : $"{awakeningReady} 只灵兽可化形/觉醒");
        }

        var expReady = world.BeastExpeditions?.Active?.Count(e => e.Phase == BeastExpeditionPhase.ReadyToClaim) ?? 0;
        if (expReady > 0)
        {
            alerts.Add(IsEnglish
                ? $"{expReady} expedition(s) ready to claim"
                : $"{expReady} 项灵兽历练待领取");
        }

        return alerts;
    }

    public static bool CanRunNow(GameBootstrap? host)
    {
        if (host == null || !EnsureBound()) return false;
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
        if (context == null || IsContextBusy(context)) return false;
        WorldSnapshot? world = context.GetActiveWorld();
        if (world == null || !world.PlayerCharacter.IsAlive || world.PlayerHovering || world.RealmRun != null) return false;
        string? home = FamilyBirths.PlayerHome(world, context.Content);
        return !string.IsNullOrEmpty(home) && world.PlayerLocationId == home;
    }

    public static PetCareSummary? TrySummarize(GameBootstrap? host)
    {
        if (host == null || !GodotObject.IsInstanceValid(host) || !EnsureBound()) return null;
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
        WorldSnapshot? world = context?.GetActiveWorld();
        if (world == null || context == null || !world.PlayerCharacter.IsAlive || world.PlayerHovering || world.RealmRun != null) return null;

        string? home = FamilyBirths.PlayerHome(world, context.Content);
        bool atHome = !string.IsNullOrEmpty(home) && world.PlayerLocationId == home;
        bool repaired = BeastGardenService.IsRepaired(world);
        int maxed = 0;
        var pettable = atHome ? FindPettableBeasts(world, context.Content, out maxed) : new List<BeastCompanion>();
        int basketCount = BasketHeldCount(world);
        int cap = BasketCapOf(context.Content);
        var alerts = GetPetCareAlerts(world, context.Content);

        return new PetCareSummary(atHome, repaired, pettable.Count, maxed, basketCount, cap, alerts);
    }

    public static void RunPetAllNow(GameBootstrap host)
    {
        if (!GodotObject.IsInstanceValid(host) || !EnsureBound()) return;
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
        if (context == null || IsContextBusy(context)) return;
        WorldSnapshot? world = (_syncSocietyIntoWorld.Invoke(host, null) as WorldSnapshot) ?? context.GetActiveWorld();
        if (world == null || !world.PlayerCharacter.IsAlive || world.PlayerHovering || world.RealmRun != null) return;
        RunBatchInternal(host, world, context.Content, doPet: true, doBasket: false, isManual: true);
    }

    public static void RunCollectBasketNow(GameBootstrap host)
    {
        if (!GodotObject.IsInstanceValid(host) || !EnsureBound()) return;
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
        if (context == null || IsContextBusy(context)) return;
        WorldSnapshot? world = (_syncSocietyIntoWorld.Invoke(host, null) as WorldSnapshot) ?? context.GetActiveWorld();
        if (world == null || !world.PlayerCharacter.IsAlive || world.PlayerHovering || world.RealmRun != null) return;
        string? home = FamilyBirths.PlayerHome(world, context.Content);
        if (string.IsNullOrEmpty(home) || world.PlayerLocationId != home) return;
        RunBatchInternal(host, world, context.Content, doPet: false, doBasket: true, isManual: true);
    }

    private static void RunBatchInternal(
        GameBootstrap host,
        WorldSnapshot world,
        IContentCatalog content,
        bool doPet,
        bool doBasket,
        bool isManual)
    {
        WorldSnapshot cur = world;
        var parts = new List<string>();

        if (doPet)
        {
            PetAllOutcome petRes = PetAllEligible(cur, content);
            cur = petRes.FinalWorld;
            if (petRes.PettedNames.Count > 0)
            {
                string sep = IsEnglish ? ", " : "、";
                string names = string.Join(sep, petRes.PettedNames.Take(5)) + (petRes.PettedNames.Count > 5 ? (IsEnglish ? ", ..." : "等") : "");
                parts.Add(IsEnglish
                    ? $"Petted {petRes.PettedNames.Count} beast(s) ({names})"
                    : $"已抚摸 {petRes.PettedNames.Count} 只灵兽（{names}）");
            }
            else if (isManual)
            {
                parts.Add(petRes.SkippedMaxedCount > 0
                    ? (IsEnglish ? "All garden beasts already at max affinity (100)" : "园中灵兽好感度均已满（100）")
                    : (IsEnglish ? "No eligible garden beasts to pet today" : "今日暂无可抚摸的园中灵兽"));
            }
        }

        if (doBasket)
        {
            CollectBasketOutcome basketRes = CollectGardenBasket(cur, content);
            cur = basketRes.FinalWorld;
            if (basketRes.CollectedCount > 0)
            {
                parts.Add(IsEnglish
                    ? $"Collected {basketRes.CollectedCount} item(s) from garden basket"
                    : $"已收取灵兽篮 {basketRes.CollectedCount} 件物品");
            }
            else if (isManual && !string.IsNullOrEmpty(basketRes.FailureReason))
            {
                parts.Add(SafeT(basketRes.FailureReason));
            }
        }

        if (!ReferenceEquals(cur, world))
        {
            _adoptWorldMethod.Invoke(host, new object?[] { cur, false });
            var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
            var screen = router == null ? null : _routerCurrentScreen.GetValue(router) as ScreenController;
            if (screen is LocationScreen locScreen && GodotObject.IsInstanceValid(locScreen))
            {
                if (_locBuildingRoom.GetValue(locScreen) is BuildingRoomScene room && GodotObject.IsInstanceValid(room) && room.IsVisibleInTree())
                {
                    _buildingRoomRefresh.Invoke(room, null);
                }
            }
            if (isManual)
            {
                try { GameAudio.Cue("use.ui_confirm.1"); } catch { }
            }
        }

        if (parts.Count > 0)
        {
            string notice = string.Join(IsEnglish ? "; " : "；", parts) + (IsEnglish ? "." : "。");
            Console.WriteLine("GUIXU_SMARTER_AUTO_PET: " + notice);
            AutoChat.RefreshScreenAndShowNotice(host, notice);
        }
    }
}
