using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using Xgame.Application.Cognition;
using Xgame.Application.Contracts;
using Xgame.Application.Society;
using Xgame.Domain.Content;
using Xgame.Domain.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Screens;
using Xgame.GodotPresentation.Ui;

namespace SmarterAutoCombat;

internal static class AutoChat
{
    internal const string ChatInteractionId = "interaction.chat";

    internal readonly record struct ChatTarget(string PersonId, string DisplayName);

    private static bool _bound;
    private static bool _applied;
    private static bool _running;

    private static MethodInfo _locationReady = null!;
    private static FieldInfo _locSiteId = null!;
    private static FieldInfo _locWorld = null!;
    private static FieldInfo _locUi = null!;
    private static FieldInfo _locBottomBar = null!;
    private static MethodInfo _locRefreshWorldTime = null!;

    private static MethodInfo _orphanageReady = null!;
    private static FieldInfo _orphSite = null!;
    private static FieldInfo _orphUi = null!;
    private static FieldInfo _orphBusy = null!;
    private static FieldInfo _orphReceipt = null!;
    private static FieldInfo _orphReceiptPanel = null!;
    private static MethodInfo _orphRefresh = null!;

    private static FieldInfo _mapBottomBar = null!;
    private static FieldInfo _mapUi = null!;
    private static PropertyInfo _mapJourneyInProgress = null!;
    private static MethodInfo _mapRefreshAfterWorldChange = null!;

    private static PropertyInfo _screenContext = null!;
    private static FieldInfo _bootstrapRouter = null!;
    private static FieldInfo _routerContext = null!;
    private static FieldInfo _routerCurrentScreen = null!;

    internal static bool EnsureBound()
    {
        if (_bound)
        {
            return true;
        }
        try
        {
            var loc = typeof(LocationScreen);
            _locationReady = AccessTools.Method(loc, nameof(LocationScreen._Ready)) ?? throw new MissingMethodException(loc.FullName, nameof(LocationScreen._Ready));
            _locSiteId = AccessTools.Field(loc, "_siteId") ?? throw new MissingFieldException(loc.FullName, "_siteId");
            _locWorld = AccessTools.Field(loc, "_world") ?? throw new MissingFieldException(loc.FullName, "_world");
            _locUi = AccessTools.Field(loc, "_ui") ?? throw new MissingFieldException(loc.FullName, "_ui");
            _locBottomBar = AccessTools.Field(loc, "_bottomBar") ?? throw new MissingFieldException(loc.FullName, "_bottomBar");
            _locRefreshWorldTime = AccessTools.Method(loc, "RefreshWorldTime") ?? throw new MissingMethodException(loc.FullName, "RefreshWorldTime");

            var orph = typeof(OrphanageScreen);
            _orphanageReady = AccessTools.Method(orph, nameof(OrphanageScreen._Ready)) ?? throw new MissingMethodException(orph.FullName, nameof(OrphanageScreen._Ready));
            _orphSite = AccessTools.Field(orph, "_site") ?? throw new MissingFieldException(orph.FullName, "_site");
            _orphUi = AccessTools.Field(orph, "_ui") ?? throw new MissingFieldException(orph.FullName, "_ui");
            _orphBusy = AccessTools.Field(orph, "_busy") ?? throw new MissingFieldException(orph.FullName, "_busy");
            _orphReceipt = AccessTools.Field(orph, "_receipt") ?? throw new MissingFieldException(orph.FullName, "_receipt");
            _orphReceiptPanel = AccessTools.Field(orph, "_receiptPanel") ?? throw new MissingFieldException(orph.FullName, "_receiptPanel");
            _orphRefresh = AccessTools.Method(orph, "Refresh") ?? throw new MissingMethodException(orph.FullName, "Refresh");

            var map = typeof(EastRidgeMapScreen);
            _mapBottomBar = AccessTools.Field(map, "_bottomBar") ?? throw new MissingFieldException(map.FullName, "_bottomBar");
            _mapUi = AccessTools.Field(map, "_ui") ?? throw new MissingFieldException(map.FullName, "_ui");
            _mapJourneyInProgress = AccessTools.Property(map, "IsJourneyInProgress") ?? throw new MissingMemberException(map.FullName, "IsJourneyInProgress");
            _mapRefreshAfterWorldChange = AccessTools.Method(map, "RefreshAfterWorldChange") ?? throw new MissingMethodException(map.FullName, "RefreshAfterWorldChange");

            _screenContext = AccessTools.Property(typeof(ScreenController), "Context") ?? throw new MissingMemberException(typeof(ScreenController).FullName, "Context");
            _bootstrapRouter = AccessTools.Field(typeof(GameBootstrap), "_screenRouter") ?? throw new MissingFieldException(typeof(GameBootstrap).FullName, "_screenRouter");
            _routerContext = AccessTools.Field(typeof(ScreenRouter), "_context") ?? throw new MissingFieldException(typeof(ScreenRouter).FullName, "_context");
            _routerCurrentScreen = AccessTools.Field(typeof(ScreenRouter), "_currentScreen") ?? throw new MissingFieldException(typeof(ScreenRouter).FullName, "_currentScreen");

            _bound = true;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CHAT_BIND_ERROR: " + ex.Message);
            return false;
        }
    }

    public static void Apply(Harmony harmony)
    {
        if (_applied)
        {
            return;
        }
        if (!EnsureBound())
        {
            throw new InvalidOperationException("AutoChat reflection binding failed.");
        }
        harmony.Patch(_locationReady, postfix: new HarmonyMethod(typeof(AutoChat), nameof(OnLocationReady)));
        harmony.Patch(_orphanageReady, postfix: new HarmonyMethod(typeof(AutoChat), nameof(OnOrphanageReady)));
        _applied = true;
    }

    private static void OnLocationReady(LocationScreen __instance)
    {
        if (!ModConfig.Current.AutoChat)
        {
            return;
        }
        // Keep the callback void: Godot cannot convert a returned Task to a Variant.
        Callable.From(() => { _ = RunForScreenAsync(__instance, isOrphanage: false, isManual: false); }).CallDeferred();
    }

    private static void OnOrphanageReady(OrphanageScreen __instance)
    {
        if (!ModConfig.Current.AutoChat)
        {
            return;
        }
        Callable.From(() => { _ = RunForScreenAsync(__instance, isOrphanage: true, isManual: false); }).CallDeferred();
    }

    internal static List<ChatTarget> FindEligibleTargets(
        WorldSnapshot world,
        IContentCatalog content,
        InteractionService interactions,
        RelationLedger relations,
        RelationKindGraph kinds,
        string siteId,
        bool includeAllAtSite = false)
    {
        var results = new List<ChatTarget>();
        if (!world.PlayerCharacter.IsAlive || world.PlayerHovering || string.IsNullOrEmpty(siteId)
            || !string.Equals(world.PlayerLocationId, siteId, StringComparison.Ordinal))
        {
            return results;
        }

        InteractionTemplateDefinition? chat = content.Interactions.FirstOrDefault(i => i.Id == ChatInteractionId);
        if (chat == null || !chat.PlayerAllowed || chat.RegisteredOnly)
        {
            return results;
        }

        IEnumerable<WorldCharacter> candidates;
        if (includeAllAtSite)
        {
            candidates = world.Characters.Where(p =>
                p.IsAlive && p.PersonId != world.PlayerPersonId && string.Equals(p.LocationId, siteId, StringComparison.Ordinal));
        }
        else
        {
            var byId = world.Characters.ToDictionary(p => p.PersonId, StringComparer.Ordinal);
            candidates = CognitionService.KnownResidentsAt(world, content, world.PlayerPersonId, siteId)
                .Where(entry => byId.ContainsKey(entry.PersonId))
                .Select(entry => byId[entry.PersonId]);
        }

        foreach (var person in candidates)
        {
            if (IsEligiblePerson(world, interactions, relations, kinds, chat, siteId, person))
            {
                results.Add(new ChatTarget(person.PersonId, person.Profile.Name));
            }
        }
        return results;
    }

    private static bool IsEligiblePerson(
        WorldSnapshot world,
        InteractionService interactions,
        RelationLedger relations,
        RelationKindGraph kinds,
        InteractionTemplateDefinition chat,
        string siteId,
        WorldCharacter person)
    {
        if (!person.IsAlive || person.PersonId == world.PlayerPersonId
            || !string.Equals(person.LocationId, siteId, StringComparison.Ordinal))
        {
            return false;
        }
        if (!chat.NoMonthlyLimit && interactions.IsOnCooldown(world.PlayerPersonId, person.PersonId, chat.MutexGroup, world.CurrentDate))
        {
            return false;
        }
        if (person.IsSecludedOn(world.CurrentDate))
        {
            return false;
        }
        if (person.Wounds.Any(w => w.LaysUp))
        {
            return false;
        }
        if (InteractionAttitude.ChatBlockReason(world, world.PlayerPersonId, person.PersonId, relations, kinds) != null)
        {
            return false;
        }
        return interactions.Available(world.PlayerPersonId, person.PersonId, world.CurrentDate)
            .Any(a => a.Template.Id == ChatInteractionId && a.Available);
    }

    public static bool CanRunNow(GameBootstrap? host)
    {
        if (host == null || _running || !EnsureBound())
        {
            return false;
        }
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        if (router == null)
        {
            return false;
        }
        var screen = _routerCurrentScreen.GetValue(router) as ScreenController;
        var context = _routerContext.GetValue(router) as ScreenContext;
        if (screen == null || context == null || !GodotObject.IsInstanceValid(screen) || !screen.IsInsideTree())
        {
            return false;
        }
        if (RecollectionLocks.Active(context)
            || context.World.IsBusy?.Invoke() == true
            || context.World.GetPendingChoice() != null
            || context.World.GetSeclusionBreakthroughAsk?.Invoke() != null
            || context.Combat.PendingBattle() != null)
        {
            return false;
        }
        var world = context.GetActiveWorld();
        if (world == null || !world.PlayerCharacter.IsAlive || world.PlayerHovering)
        {
            return false;
        }
        if (screen is LocationScreen loc)
        {
            string siteId = _locSiteId.GetValue(loc) as string ?? string.Empty;
            return string.Equals(siteId, world.PlayerLocationId, StringComparison.Ordinal);
        }
        if (screen is OrphanageScreen)
        {
            if (_orphBusy.GetValue(screen) is true)
            {
                return false;
            }
            string siteId = _orphSite.GetValue(screen) as string ?? string.Empty;
            return string.Equals(siteId, world.PlayerLocationId, StringComparison.Ordinal);
        }
        if (screen is EastRidgeMapScreen)
        {
            return _mapJourneyInProgress.GetValue(screen) is not true;
        }
        return false;
    }

    public static void RunNow(GameBootstrap host)
    {
        if (!CanRunNow(host))
        {
            return;
        }
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        if (router == null)
        {
            return;
        }
        var screen = _routerCurrentScreen.GetValue(router) as ScreenController;
        if (screen == null)
        {
            return;
        }
        _ = RunForScreenAsync(screen, isOrphanage: screen is OrphanageScreen, isManual: true);
    }

    private static async Task RunForScreenAsync(ScreenController screen, bool isOrphanage, bool isManual)
    {
        if (!EnsureBound() || !IsScreenAlive(screen))
        {
            return;
        }
        var context = _screenContext.GetValue(screen) as ScreenContext;
        if (context == null || RecollectionLocks.Active(context))
        {
            return;
        }

        string? siteId = GetSiteId(screen, context);
        if (string.IsNullOrEmpty(siteId))
        {
            return;
        }

        if (!isManual)
        {
            var ui = GetUi(screen);
            while (IsScreenAlive(screen))
            {
                if (!ModConfig.Current.AutoChat)
                {
                    return;
                }
                bool busy = context.World.IsBusy?.Invoke() == true
                    || (ui != null && (ui.IsPanelOpen || ui.IsPopupOpen))
                    || context.World.GetPendingChoice() != null
                    || context.World.GetSeclusionBreakthroughAsk?.Invoke() != null
                    || context.Combat.PendingBattle() != null
                    || (isOrphanage && _orphBusy.GetValue(screen) is true);
                if (!busy)
                {
                    break;
                }
                await screen.ToSignal(screen.GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            if (!IsScreenAlive(screen) || !ModConfig.Current.AutoChat)
            {
                return;
            }
        }
        else if (context.World.IsBusy?.Invoke() == true
            || context.World.GetPendingChoice() != null
            || context.World.GetSeclusionBreakthroughAsk?.Invoke() != null
            || context.Combat.PendingBattle() != null
            || (isOrphanage && _orphBusy.GetValue(screen) is true)
            || (screen is EastRidgeMapScreen && _mapJourneyInProgress.GetValue(screen) is true))
        {
            return;
        }

        if (_running)
        {
            return;
        }

        _running = true;
        var chattedNames = new List<string>();
        try
        {
            var initialWorld = context.GetActiveWorld();
            if (initialWorld == null)
            {
                return;
            }
            var targets = FindEligibleTargets(
                initialWorld,
                context.Content,
                context.Social.Interactions,
                context.Social.Relations(),
                context.Social.RelationKinds(),
                siteId,
                includeAllAtSite: isOrphanage);

            InteractionTemplateDefinition? chat = context.Content.Interactions.FirstOrDefault(i => i.Id == ChatInteractionId);
            if (chat != null)
            {
                var ui = GetUi(screen);
                foreach (var target in targets)
                {
                    if (!IsScreenAlive(screen) || (!isManual && !ModConfig.Current.AutoChat))
                    {
                        break;
                    }
                    var world = context.GetActiveWorld();
                    if (world == null || !world.PlayerCharacter.IsAlive || world.PlayerHovering
                        || !string.Equals(world.PlayerLocationId, siteId, StringComparison.Ordinal)
                        || (ui != null && (ui.IsPanelOpen || ui.IsPopupOpen))
                        || context.World.IsBusy?.Invoke() == true
                        || context.World.GetPendingChoice() != null
                        || context.World.GetSeclusionBreakthroughAsk?.Invoke() != null
                        || context.Combat.PendingBattle() != null)
                    {
                        break;
                    }
                    var person = world.PersonById(target.PersonId);
                    if (person == null || !IsEligiblePerson(world, context.Social.Interactions, context.Social.Relations(), context.Social.RelationKinds(), chat, siteId, person))
                    {
                        continue;
                    }

                    try
                    {
                        var submission = await context.Social.SubmitInteraction(
                            new InteractionRequest(ChatInteractionId, target.PersonId, siteId));
                        if (submission.Decision?.IsAccepted == true)
                        {
                            chattedNames.Add(UiText.NpcName(target.DisplayName));
                        }
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"GUIXU_SMARTER_AUTO_CHAT_ERR ({target.PersonId}): {ex.Message}");
                    }
                }
            }

            if (IsScreenAlive(screen))
            {
                if (chattedNames.Count > 0)
                {
                    RefreshScreenAndNotice(screen, context, FormatSummary(chattedNames));
                    Console.WriteLine($"GUIXU_SMARTER_AUTO_CHAT: site={siteId} chatted={chattedNames.Count}");
                }
                else if (isManual)
                {
                    string noneMsg = UiText.English
                        ? "Auto-Chat: no eligible NPCs left to chat with here this month."
                        : "自动闲谈：此处本月已无可闲谈人物。";
                    ShowNotice(screen, noneMsg);
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CHAT_RUN_ERROR: " + ex.Message);
        }
        finally
        {
            _running = false;
        }
    }

    private static bool IsScreenAlive(ScreenController screen) =>
        GodotObject.IsInstanceValid(screen) && screen.IsInsideTree() && !screen.IsQueuedForDeletion();

    private static string? GetSiteId(ScreenController screen, ScreenContext context) => screen switch
    {
        LocationScreen => _locSiteId.GetValue(screen) as string,
        OrphanageScreen => _orphSite.GetValue(screen) as string,
        EastRidgeMapScreen => context.GetActiveWorld()?.PlayerLocationId,
        _ => null
    };

    private static ScreenUiManager? GetUi(ScreenController screen) => screen switch
    {
        LocationScreen => _locUi.GetValue(screen) as ScreenUiManager,
        OrphanageScreen => _orphUi.GetValue(screen) as ScreenUiManager,
        EastRidgeMapScreen => _mapUi.GetValue(screen) as ScreenUiManager,
        _ => null
    };

    internal static void RefreshScreenAndShowNotice(GameBootstrap host, string notice)
    {
        if (host == null || !EnsureBound())
        {
            return;
        }
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        var screen = router == null ? null : _routerCurrentScreen.GetValue(router) as ScreenController;
        var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
        if (screen == null || context == null || !IsScreenAlive(screen))
        {
            return;
        }
        RefreshScreenAndNotice(screen, context, notice);
    }

    private static void RefreshScreenAndNotice(ScreenController screen, ScreenContext context, string notice)
    {
        switch (screen)
        {
            case LocationScreen:
                _locWorld.SetValue(screen, context.GetActiveWorld());
                _locRefreshWorldTime.Invoke(screen, null);
                break;
            case OrphanageScreen:
                _orphRefresh.Invoke(screen, null);
                break;
            case EastRidgeMapScreen:
                _mapRefreshAfterWorldChange.Invoke(screen, null);
                break;
        }
        ShowNotice(screen, notice);
    }

    private static void ShowNotice(ScreenController screen, string notice)
    {
        switch (screen)
        {
            case LocationScreen:
                (_locBottomBar.GetValue(screen) as HudBottomBar)?.SetReceipt(notice);
                break;
            case EastRidgeMapScreen:
                (_mapBottomBar.GetValue(screen) as HudBottomBar)?.SetReceipt(notice);
                break;
            case OrphanageScreen:
                if (_orphReceipt.GetValue(screen) is Label label && GodotObject.IsInstanceValid(label))
                {
                    label.Text = notice;
                }
                if (_orphReceiptPanel.GetValue(screen) is Control panel && GodotObject.IsInstanceValid(panel))
                {
                    panel.Visible = true;
                }
                break;
        }
    }

    private static string FormatSummary(IReadOnlyList<string> names)
    {
        const int maxShown = 5;
        string sep = UiText.English ? ", " : "、";
        string shown = string.Join(sep, names.Take(maxShown));
        bool more = names.Count > maxShown;
        if (UiText.English)
        {
            string unit = names.Count == 1 ? "NPC" : "NPCs";
            string tail = more ? ", ..." : "";
            return $"Auto-Chat: chatted with {names.Count} {unit} ({shown}{tail}).";
        }
        string zhTail = more ? "等" : "";
        return $"自动闲谈：已与 {names.Count} 人闲谈（{shown}{zhTail}）。";
    }
}
