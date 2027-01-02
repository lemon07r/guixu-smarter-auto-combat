using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using Xgame.Application.Cognition;
using Xgame.Application.Contracts;
using Xgame.Application.Items;
using Xgame.Application.Society;
using Xgame.Application.World;
using Xgame.Domain.Content;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Audio;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;

namespace SmarterAutoCombat;

internal static class AutoGifts
{
    internal readonly record struct PendingGiftSummary(
        int TotalCount,
        int ItemGiftCount,
        int StoneGiftCount,
        int SellableItemCount,
        int UnsellableItemCount,
        long EstimatedSellStones,
        long PendingGiftStones,
        int BagUsed,
        int BagCapacity)
    {
        public long TotalCollectibleStonesOnSell => EstimatedSellStones + PendingGiftStones;
    }

    internal readonly record struct GiftBatchResult(
        WorldSnapshot World,
        bool IsSellMode,
        int AcceptedItemCount,
        int AcceptedStoneGiftCount,
        int SoldItemCount,
        long StonesGained,
        int OverflowCount,
        IReadOnlyList<string> OverflowNames,
        int SkippedUnsellableCount,
        IReadOnlyList<string> UnsellableNames,
        int BagUsed,
        int BagCapacity,
        int RemainingPendingCount)
    {
        public bool HasOverflow => OverflowCount > 0;
        public bool AnyChanged => AcceptedItemCount > 0 || AcceptedStoneGiftCount > 0 || SoldItemCount > 0;
    }

    private sealed class PanelWidgets
    {
        public VBoxContainer Bar = null!;
        public Button AcceptBtn = null!;
        public Button SellBtn = null!;
        public PanelContainer Banner = null!;
        public Label BannerLabel = null!;
        public bool SellArmed;
        public string? BannerText;
        public bool BannerIsWarning;
    }

    private static readonly ConditionalWeakTable<CommsPanel, PanelWidgets> Widgets = new();

    private static bool _bound;
    private static bool _applied;

    private static FieldInfo _bootstrapRouter = null!;
    private static FieldInfo _bootstrapContent = null!;
    private static FieldInfo _bootstrapRelations = null!;
    private static FieldInfo _bootstrapMessages = null!;
    private static FieldInfo _bootstrapOutcomes = null!;
    private static MethodInfo _bootstrapSyncSociety = null!;
    private static MethodInfo _bootstrapSocietySnapshot = null!;
    private static MethodInfo _bootstrapAdoptWorld = null!;
    private static FieldInfo _routerContext = null!;

    private static MethodInfo _commsReady = null!;
    private static MethodInfo _commsPresent = null!;
    private static MethodInfo _commsPresentList = null!;
    private static MethodInfo _commsPresentThreadPane = null!;
    private static FieldInfo _commsContext = null!;
    private static FieldInfo _commsContacts = null!;

    internal static bool EnsureBound()
    {
        if (_bound)
        {
            return true;
        }
        try
        {
            var boot = typeof(GameBootstrap);
            _bootstrapRouter = AccessTools.Field(boot, "_screenRouter")
                ?? throw new MissingFieldException(boot.FullName, "_screenRouter");
            _bootstrapContent = AccessTools.Field(boot, "_content")
                ?? throw new MissingFieldException(boot.FullName, "_content");
            _bootstrapRelations = AccessTools.Field(boot, "_relations")
                ?? throw new MissingFieldException(boot.FullName, "_relations");
            _bootstrapMessages = AccessTools.Field(boot, "_messages")
                ?? throw new MissingFieldException(boot.FullName, "_messages");
            _bootstrapOutcomes = AccessTools.Field(boot, "_interactionOutcomes")
                ?? throw new MissingFieldException(boot.FullName, "_interactionOutcomes");
            _bootstrapSyncSociety = AccessTools.Method(boot, "SyncSocietyIntoWorld", Type.EmptyTypes)
                ?? throw new MissingMethodException(boot.FullName, "SyncSocietyIntoWorld");
            _bootstrapSocietySnapshot = AccessTools.Method(boot, "SocietySnapshot", new[] { typeof(WorldSnapshot) })
                ?? throw new MissingMethodException(boot.FullName, "SocietySnapshot");
            _bootstrapAdoptWorld = AccessTools.Method(boot, "AdoptWorld", new[] { typeof(WorldSnapshot), typeof(bool) })
                ?? throw new MissingMethodException(boot.FullName, "AdoptWorld");
            _routerContext = AccessTools.Field(typeof(ScreenRouter), "_context")
                ?? throw new MissingFieldException(typeof(ScreenRouter).FullName, "_context");

            var comms = typeof(CommsPanel);
            _commsReady = AccessTools.Method(comms, nameof(CommsPanel._Ready))
                ?? throw new MissingMethodException(comms.FullName, nameof(CommsPanel._Ready));
            _commsPresent = AccessTools.Method(comms, nameof(CommsPanel.Present), Type.EmptyTypes)
                ?? throw new MissingMethodException(comms.FullName, nameof(CommsPanel.Present));
            _commsPresentList = AccessTools.Method(comms, "PresentList", Type.EmptyTypes)
                ?? throw new MissingMethodException(comms.FullName, "PresentList");
            _commsPresentThreadPane = AccessTools.Method(comms, "PresentThreadPane", Type.EmptyTypes)
                ?? throw new MissingMethodException(comms.FullName, "PresentThreadPane");
            _commsContext = AccessTools.Field(comms, "_context")
                ?? throw new MissingFieldException(comms.FullName, "_context");
            _commsContacts = AccessTools.Field(comms, "_contacts")
                ?? throw new MissingFieldException(comms.FullName, "_contacts");

            if (!GameCompat.CanRecordGift)
            {
                throw new MissingMethodException(nameof(InteractionOutcomeService), "RecordGift");
            }

            _bound = true;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_GIFTS_BIND_ERROR: " + ex.Message);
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
            throw new InvalidOperationException("AutoGifts reflection binding failed.");
        }
        harmony.Patch(_commsReady, postfix: new HarmonyMethod(typeof(AutoGifts), nameof(OnCommsReady)));
        harmony.Patch(_commsPresent, prefix: new HarmonyMethod(typeof(AutoGifts), nameof(OnCommsPresentPrefix)));
        harmony.Patch(_commsPresentList, postfix: new HarmonyMethod(typeof(AutoGifts), nameof(OnCommsPresentList)));
        _applied = true;
    }

    internal static List<PlayerLetter> FindPendingGiftLetters(WorldSnapshot world)
    {
        ArgumentNullException.ThrowIfNull(world);
        return world.LetterList
            .Where(letter =>
                GiftLetterService.IsPending(letter)
                && !CommsService.IsBlocked(world, letter.PersonId)
                && world.PersonById(letter.PersonId) != null)
            .OrderBy(letter => letter.At.TotalDays)
            .ToList();
    }

    internal static bool TryQuoteGiftSell(WorldSnapshot world, IContentCatalog content, ItemStack gift, out int totalStones)
    {
        totalStones = 0;
        if (gift == null)
        {
            return false;
        }
        ItemDefinition? def = content.Items.Find(gift.ItemId);
        if (def == null || def.IsBound || !MarketRules.IsShopTradeable(def) || def.BaseValueStones <= 0)
        {
            return false;
        }
        if (RecollectionService.SellBlock(world, def) != null)
        {
            return false;
        }
        if (ItemOperations.IsFilledContainer(gift) || NatalArtifactRules.IsNatal(gift))
        {
            return false;
        }
        if (StolenGoods.CounterRefusal(world, gift, world.PlayerPersonId) != null)
        {
            return false;
        }

        WorldCharacter player = world.PlayerCharacter;
        double knows = CognitionService.SellKnowledgeMultiplier(world, content, player.PersonId, gift.ItemId);
        double trust = new ReputationLedger(world.ReputationList, world.CurrentDate)
            .SellTrustMultiplier(player.LocationId, player.PersonId, content.ReputationModel);
        double rate = MarketRules.SellRateOf(content.EconomyModel, player.PersonId);
        if (rate > 0.0)
        {
            double buyFactor = MarketRules.BuyerDiscount(
                player,
                MarketRules.LocalBuyFactor(world, content, player.LocationId, player.PersonId));
            trust = Math.Min(trust, buyFactor / rate);
        }

        int unitPrice = Math.Abs(rate - content.EconomyModel.MarketSellMultiplier) < 1E-09
            ? MarketRules.SellPrice(def, content.EconomyModel, knows, trust, gift, content.Engravings, 1.0)
            : MarketRules.SellPriceAtRate(def, content.EconomyModel, rate, knows, trust, gift, content.Engravings, 1.0);
        if (unitPrice <= 0)
        {
            return false;
        }

        long proceeds = (long)unitPrice * Math.Max(1, gift.Quantity);
        totalStones = (int)Math.Min(int.MaxValue, proceeds);
        return totalStones > 0;
    }

    internal static PendingGiftSummary SummarizePending(WorldSnapshot world, IContentCatalog content)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);

        List<PlayerLetter> pending = FindPendingGiftLetters(world);
        int itemGifts = 0;
        int stoneGifts = 0;
        int sellableItems = 0;
        int unsellableItems = 0;
        long estimatedSellStones = 0;
        long pendingGiftStones = 0;

        foreach (PlayerLetter letter in pending)
        {
            if (letter.Gift != null)
            {
                itemGifts++;
                if (TryQuoteGiftSell(world, content, letter.Gift, out int stones))
                {
                    sellableItems++;
                    estimatedSellStones += stones;
                    pendingGiftStones += Math.Max(0, letter.GiftStones);
                }
                else
                {
                    unsellableItems++;
                }
            }
            else if (letter.GiftStones > 0)
            {
                stoneGifts++;
                pendingGiftStones += letter.GiftStones;
            }
        }

        WorldCharacter player = world.PlayerCharacter;
        int bagUsed = EquipmentRules.UsedCarrySlotsNow(player, content.Items);
        int bagCap = EquipmentRules.CarryCapacity(player, content.Items, content.Effects, content.Engravings);
        return new PendingGiftSummary(
            pending.Count,
            itemGifts,
            stoneGifts,
            sellableItems,
            unsellableItems,
            estimatedSellStones,
            pendingGiftStones,
            bagUsed,
            bagCap);
    }

    internal static GiftBatchResult AcceptAll(
        WorldSnapshot world,
        IContentCatalog content,
        RelationLedger relations,
        MessageLedger messages,
        InteractionOutcomeService outcomes)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(relations);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(outcomes);

        List<PlayerLetter> pending = FindPendingGiftLetters(world);
        int acceptedItems = 0;
        int acceptedStoneGifts = 0;
        long stonesGained = 0;
        int overflowCount = 0;
        var overflowNames = new List<string>();

        foreach (PlayerLetter letter in pending)
        {
            GiftLetterAnswer answer = GiftLetterService.Take(world, content, letter.Id, relations, messages, outcomes);
            if (answer.Refusal == null)
            {
                world = answer.World;
                if (letter.Gift != null)
                {
                    acceptedItems++;
                }
                else if (letter.GiftStones > 0)
                {
                    acceptedStoneGifts++;
                }
                stonesGained += Math.Max(0, letter.GiftStones);
            }
            else if (string.Equals(answer.Refusal, GiftLetterService.Full, StringComparison.Ordinal))
            {
                overflowCount++;
                if (letter.Gift != null)
                {
                    overflowNames.Add(ItemDisplayName(content, letter.Gift));
                }
            }
        }

        WorldCharacter player = world.PlayerCharacter;
        int bagUsed = EquipmentRules.UsedCarrySlotsNow(player, content.Items);
        int bagCap = EquipmentRules.CarryCapacity(player, content.Items, content.Effects, content.Engravings);
        int remaining = FindPendingGiftLetters(world).Count;
        return new GiftBatchResult(
            world,
            IsSellMode: false,
            acceptedItems,
            acceptedStoneGifts,
            SoldItemCount: 0,
            stonesGained,
            overflowCount,
            overflowNames,
            SkippedUnsellableCount: 0,
            Array.Empty<string>(),
            bagUsed,
            bagCap,
            remaining);
    }

    internal static GiftBatchResult SellAll(
        WorldSnapshot world,
        IContentCatalog content,
        RelationLedger relations,
        MessageLedger messages,
        InteractionOutcomeService outcomes)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(relations);
        ArgumentNullException.ThrowIfNull(messages);
        ArgumentNullException.ThrowIfNull(outcomes);

        List<PlayerLetter> pending = FindPendingGiftLetters(world);
        int acceptedStoneGifts = 0;
        int soldItems = 0;
        long stonesGained = 0;
        int skippedUnsellable = 0;
        var unsellableNames = new List<string>();

        foreach (PlayerLetter letter in pending)
        {
            if (letter.Gift == null)
            {
                if (letter.GiftStones > 0)
                {
                    GiftLetterAnswer answer = GiftLetterService.Take(world, content, letter.Id, relations, messages, outcomes);
                    if (answer.Refusal == null)
                    {
                        world = answer.World;
                        acceptedStoneGifts++;
                        stonesGained += letter.GiftStones;
                    }
                }
                continue;
            }

            ItemStack gift = letter.Gift;
            if (!TryQuoteGiftSell(world, content, gift, out int sellStones))
            {
                skippedUnsellable++;
                unsellableNames.Add(ItemDisplayName(content, gift));
                continue;
            }

            WorldCharacter player = world.PlayerCharacter;
            WorldCharacter? sender = world.PersonById(letter.PersonId);
            WorldDate currentDate = world.CurrentDate;
            ItemDefinition? def = content.Items.Find(gift.ItemId);

            if (sender != null && sender.IsAlive && letter.Kind != "repay")
            {
                GameCompat.RecordGift(outcomes, relations, messages, currentDate, letter.PersonId, player, gift.ItemId, world.WorldSeed, player.PersonId, sender);
            }

            if (letter.GiftStones > 0)
            {
                int withGiftStones = (int)Math.Min(int.MaxValue, (long)player.SpiritStones + letter.GiftStones);
                player = SpiritStoneLedger.Set(
                    player,
                    withGiftStones,
                    new StoneNote(world.PlayerPersonId, currentDate, "收礼", sender?.Profile.Name ?? ""));
            }

            int withSale = (int)Math.Min(int.MaxValue, (long)player.SpiritStones + sellStones);
            player = SpiritStoneLedger.Set(
                player,
                withSale,
                new StoneNote(world.PlayerPersonId, currentDate, "卖出", def?.DisplayName ?? gift.ItemId));

            if (letter.Kind == "repay")
            {
                SocialVisitService.SettleRepayable(relations, letter.PersonId, world.PlayerPersonId, currentDate);
            }

            world = SwapPlayer(world, player);
            if (letter.Ref.Length > 0 && letter.Subject.StartsWith("seen:", StringComparison.Ordinal))
            {
                world = SourceKnowledge.NoteHeard(world, gift.ItemId, letter.Ref, SourceKind.Gather, 0);
            }
            world = LetterboxService.Reply(world, letter.Id, GiftLetterService.Taken);

            soldItems++;
            stonesGained += (long)sellStones + Math.Max(0, letter.GiftStones);
        }

        WorldCharacter finalPlayer = world.PlayerCharacter;
        int bagUsed = EquipmentRules.UsedCarrySlotsNow(finalPlayer, content.Items);
        int bagCap = EquipmentRules.CarryCapacity(finalPlayer, content.Items, content.Effects, content.Engravings);
        int remaining = FindPendingGiftLetters(world).Count;
        return new GiftBatchResult(
            world,
            IsSellMode: true,
            AcceptedItemCount: 0,
            acceptedStoneGifts,
            soldItems,
            stonesGained,
            OverflowCount: 0,
            Array.Empty<string>(),
            skippedUnsellable,
            unsellableNames,
            bagUsed,
            bagCap,
            remaining);
    }

    internal static string FormatResultSummary(GiftBatchResult result)
    {
        bool en = IsEnglish;
        if (!result.IsSellMode)
        {
            int totalAccepted = result.AcceptedItemCount + result.AcceptedStoneGiftCount;
            string stonesPart = result.StonesGained > 0
                ? (en ? $" (+{result.StonesGained:N0} Spirit Stones)" : $"（+{result.StonesGained:N0} 灵石）")
                : "";
            if (result.AnyChanged && result.HasOverflow)
            {
                string preview = FormatNamePreview(result.OverflowNames);
                return en
                    ? $"Accepted {totalAccepted} gift(s){stonesPart}. Bag full ({result.BagUsed}/{result.BagCapacity}): {result.OverflowCount} left pending ({preview}) — free up bag space and try again."
                    : $"已收下 {totalAccepted} 份赠礼{stonesPart}。行囊已满（{result.BagUsed}/{result.BagCapacity}）：余 {result.OverflowCount} 份未收（{preview}），请腾出空格后再收。";
            }
            if (!result.AnyChanged && result.HasOverflow)
            {
                string preview = FormatNamePreview(result.OverflowNames);
                return en
                    ? $"Bag full ({result.BagUsed}/{result.BagCapacity}): {result.OverflowCount} gift(s) could not be accepted ({preview}). Free up bag space and try again."
                    : $"行囊已满（{result.BagUsed}/{result.BagCapacity}）：{result.OverflowCount} 份赠礼未能收下（{preview}），请腾出空格后再试。";
            }
            if (result.AnyChanged)
            {
                return en
                    ? $"Accepted {totalAccepted} gift(s){stonesPart}. Bag: {result.BagUsed}/{result.BagCapacity}."
                    : $"已收下全部 {totalAccepted} 份赠礼{stonesPart}。行囊：{result.BagUsed}/{result.BagCapacity}。";
            }
            return en ? "No pending gifts." : "暂无待收赠礼。";
        }

        if (result.AnyChanged)
        {
            string soldPart = result.SoldItemCount > 0
                ? (en ? $"sold {result.SoldItemCount} gift(s)" : $"售出 {result.SoldItemCount} 件赠礼")
                : "";
            string stoneGiftPart = result.AcceptedStoneGiftCount > 0
                ? (en ? $"collected {result.AcceptedStoneGiftCount} Spirit Stone gift(s)" : $"收下 {result.AcceptedStoneGiftCount} 份灵石赠礼")
                : "";
            string actionDesc = string.Join(en ? " and " : "并", new[] { soldPart, stoneGiftPart }.Where(s => s.Length > 0));

            if (result.SkippedUnsellableCount > 0)
            {
                string preview = FormatNamePreview(result.UnsellableNames);
                return en
                    ? $"Gift Sale: {actionDesc} for +{result.StonesGained:N0} Spirit Stones. Skipped {result.SkippedUnsellableCount} unsellable gift(s) ({preview}), kept pending."
                    : $"赠礼折现：{actionDesc}，共得 +{result.StonesGained:N0} 灵石。已跳过 {result.SkippedUnsellableCount} 件不可售赠礼（{preview}），保留在灵符中。";
            }
            return en
                ? $"Gift Sale: {actionDesc} for +{result.StonesGained:N0} Spirit Stones."
                : $"赠礼折现：{actionDesc}，共得 +{result.StonesGained:N0} 灵石。";
        }

        if (result.SkippedUnsellableCount > 0)
        {
            string preview = FormatNamePreview(result.UnsellableNames);
            return en
                ? $"No sellable gifts ({result.SkippedUnsellableCount} unsellable kept pending: {preview})."
                : $"没有可出售的赠礼（{result.SkippedUnsellableCount} 件不可售赠礼已保留：{preview}）。";
        }
        return en ? "No pending gifts." : "暂无待收赠礼。";
    }

    public static bool CanRunNow(GameBootstrap? host)
    {
        if (host == null || !EnsureBound())
        {
            return false;
        }
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        if (router == null)
        {
            return false;
        }
        var context = _routerContext.GetValue(router) as ScreenContext;
        if (context == null)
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
        WorldSnapshot? world = context.GetActiveWorld();
        return world != null && world.PlayerCharacter.IsAlive && context.Social.Comms?.AnswerGift != null;
    }

    internal static PendingGiftSummary? TrySummarize(GameBootstrap? host)
    {
        if (host == null || !EnsureBound())
        {
            return null;
        }
        var router = _bootstrapRouter.GetValue(host) as ScreenRouter;
        var context = router == null ? null : _routerContext.GetValue(router) as ScreenContext;
        WorldSnapshot? world = context?.GetActiveWorld();
        if (world == null || context == null || !world.PlayerCharacter.IsAlive)
        {
            return null;
        }
        return SummarizePending(world, context.Content);
    }

    internal static GiftBatchResult? RunAcceptAll(GameBootstrap host) => RunBatch(host, sellMode: false);

    internal static GiftBatchResult? RunSellAll(GameBootstrap host) => RunBatch(host, sellMode: true);

    private static GiftBatchResult? RunBatch(GameBootstrap host, bool sellMode)
    {
        if (!CanRunNow(host))
        {
            return null;
        }
        var content = _bootstrapContent.GetValue(host) as IContentCatalog;
        var relations = _bootstrapRelations.GetValue(host) as RelationLedger;
        var messages = _bootstrapMessages.GetValue(host) as MessageLedger;
        var outcomes = _bootstrapOutcomes.GetValue(host) as InteractionOutcomeService;
        if (content == null || relations == null || messages == null || outcomes == null)
        {
            return null;
        }

        WorldSnapshot? world = _bootstrapSyncSociety.Invoke(host, null) as WorldSnapshot;
        if (world == null)
        {
            return null;
        }

        GiftBatchResult result = sellMode
            ? SellAll(world, content, relations, messages, outcomes)
            : AcceptAll(world, content, relations, messages, outcomes);

        if (result.AnyChanged)
        {
            GameAudio.Cue("use.ui_confirm.1");
            WorldSnapshot? projected = _bootstrapSocietySnapshot.Invoke(host, new object[] { result.World }) as WorldSnapshot;
            _bootstrapAdoptWorld.Invoke(host, new object?[] { projected ?? result.World, false });
        }
        else if (result.HasOverflow || result.SkippedUnsellableCount > 0)
        {
            GameAudio.Cue("use.ui_denied.0");
        }

        string notice = FormatResultSummary(result);
        SceneTree? tree = host.GetTree();
        tree?.CallGroup("comms_panels", "NotifyLettersChanged");
        if (tree != null)
        {
            foreach (Node node in tree.GetNodesInGroup("comms_panels"))
            {
                if (node is CommsPanel panel && GodotObject.IsInstanceValid(panel) && panel.Visible)
                {
                    RefreshCommsPanel(panel);
                }
            }
        }
        AutoChat.RefreshScreenAndShowNotice(host, notice);
        return result;
    }

    private static void RefreshCommsPanel(CommsPanel panel)
    {
        if (!EnsureBound() || !GodotObject.IsInstanceValid(panel))
        {
            return;
        }
        var context = _commsContext.GetValue(panel) as ScreenContext;
        if (context?.Social.Comms == null)
        {
            return;
        }
        _commsContacts.SetValue(panel, context.Social.Comms.Contacts());
        _commsPresentList.Invoke(panel, null);
        _commsPresentThreadPane.Invoke(panel, null);
        panel.NotifyLettersChanged();
    }

    private static void OnCommsReady(CommsPanel __instance)
    {
        try
        {
            BuildCommsWidgets(__instance);
        }
        catch (Exception ex)
        {
            RemoveCommsWidgets(__instance, ex);
        }
    }

    // Not inlined, for the same reason as UpdateCommsWidgets.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void BuildCommsWidgets(CommsPanel panel)
    {
        var left = panel.FindChild("CommsLeft", recursive: true, owned: false) as VBoxContainer;
        var scroll = left?.FindChild("CommsListScroll", recursive: false, owned: false) as Control;
        if (left == null || scroll == null)
        {
            return;
        }

        var widgets = Widgets.GetOrCreateValue(panel);
        if (widgets.Bar != null && GodotObject.IsInstanceValid(widgets.Bar))
        {
            return;
        }

        var bar = new VBoxContainer
        {
            Name = "SmarterAutoGiftsBar",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bar.AddThemeConstantOverride("separation", 8);
        left.AddChild(bar);
        left.MoveChild(bar, scroll.GetIndex());

        var row = new HBoxContainer
        {
            Name = "SmarterAutoGiftsRow",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        row.AddThemeConstantOverride("separation", 8);
        bar.AddChild(row);

        var acceptBtn = new Button
        {
            Name = "SmarterAcceptAllGifts",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0f, 52f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true
        };
        UiType.Apply(acceptBtn, UiType.Tier.Body, UiType.Role.Body);
        acceptBtn.Pressed += () => OnCommsAcceptPressed(panel);
        row.AddChild(acceptBtn);

        var sellBtn = new Button
        {
            Name = "SmarterSellAllGifts",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0f, 52f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            ClipText = true
        };
        UiType.Apply(sellBtn, UiType.Tier.Body, UiType.Role.Body);
        sellBtn.Pressed += () => OnCommsSellPressed(panel);
        row.AddChild(sellBtn);

        var banner = new PanelContainer
        {
            Name = "SmarterGiftsBanner",
            Visible = false,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bar.AddChild(banner);

        var bannerRow = new HBoxContainer
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        bannerRow.AddThemeConstantOverride("separation", 8);
        banner.AddChild(bannerRow);

        var bannerLabel = new Label
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        UiType.Apply(bannerLabel, UiType.Tier.Caption, UiType.Role.Body);
        bannerRow.AddChild(bannerLabel);

        var dismissBtn = new Button
        {
            Text = "×",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(36f, 36f),
            SizeFlagsVertical = Control.SizeFlags.ShrinkBegin
        };
        UiType.Apply(dismissBtn, UiType.Tier.Body, UiType.Role.Body);
        InkSkin.VenueButton(dismissBtn);
        dismissBtn.Pressed += () =>
        {
            widgets.BannerText = null;
            UpdateCommsWidgets(panel);
        };
        bannerRow.AddChild(dismissBtn);

        widgets.Bar = bar;
        widgets.AcceptBtn = acceptBtn;
        widgets.SellBtn = sellBtn;
        widgets.Banner = banner;
        widgets.BannerLabel = bannerLabel;

        UpdateCommsWidgets(panel);
    }

    private static void OnCommsPresentPrefix(CommsPanel __instance)
    {
        if (Widgets.TryGetValue(__instance, out var widgets))
        {
            widgets.SellArmed = false;
            widgets.BannerText = null;
        }
    }

    private static void OnCommsPresentList(CommsPanel __instance)
    {
        // Runs inside the game's own open routine, so an escaping exception would keep the Comms Talisman from opening.
        try
        {
            UpdateCommsWidgets(__instance);
        }
        catch (Exception ex)
        {
            RemoveCommsWidgets(__instance, ex);
        }
    }

    private static void RemoveCommsWidgets(CommsPanel panel, Exception ex)
    {
        Console.WriteLine("GUIXU_SMARTER_AUTO_GIFTS_UI_ERROR: " + ex.Message);
        Widgets.Remove(panel);
        if (panel.FindChild("SmarterAutoGiftsBar", recursive: true, owned: false) is Control bar)
        {
            bar.Hide();
            bar.QueueFree();
        }
    }

    private static void OnCommsAcceptPressed(CommsPanel panel)
    {
        if (!Widgets.TryGetValue(panel, out var widgets))
        {
            return;
        }
        widgets.SellArmed = false;
        GameBootstrap? host = ResolveBootstrap(panel);
        if (host == null || !CanRunNow(host))
        {
            UpdateCommsWidgets(panel);
            return;
        }
        GiftBatchResult? result = RunAcceptAll(host);
        if (result.HasValue)
        {
            widgets.BannerText = FormatResultSummary(result.Value);
            widgets.BannerIsWarning = result.Value.HasOverflow || result.Value.SkippedUnsellableCount > 0;
        }
        UpdateCommsWidgets(panel);
    }

    private static void OnCommsSellPressed(CommsPanel panel)
    {
        if (!Widgets.TryGetValue(panel, out var widgets))
        {
            return;
        }
        GameBootstrap? host = ResolveBootstrap(panel);
        if (host == null || !CanRunNow(host))
        {
            return;
        }
        PendingGiftSummary? summary = TrySummarize(host);
        if (!summary.HasValue || (summary.Value.SellableItemCount == 0 && summary.Value.StoneGiftCount == 0))
        {
            widgets.SellArmed = false;
            UpdateCommsWidgets(panel);
            return;
        }
        if (!widgets.SellArmed)
        {
            widgets.SellArmed = true;
            UpdateCommsWidgets(panel);
            return;
        }
        widgets.SellArmed = false;
        GiftBatchResult? result = RunSellAll(host);
        if (result.HasValue)
        {
            widgets.BannerText = FormatResultSummary(result.Value);
            widgets.BannerIsWarning = result.Value.HasOverflow || result.Value.SkippedUnsellableCount > 0;
        }
        UpdateCommsWidgets(panel);
    }

    // Not inlined: a member missing from this game build must throw inside the caller's try block.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void UpdateCommsWidgets(CommsPanel panel)
    {
        if (!EnsureBound() || !GodotObject.IsInstanceValid(panel) || !Widgets.TryGetValue(panel, out var widgets))
        {
            return;
        }
        if (!GodotObject.IsInstanceValid(widgets.Bar) || !GodotObject.IsInstanceValid(widgets.AcceptBtn))
        {
            return;
        }

        var context = _commsContext.GetValue(panel) as ScreenContext;
        WorldSnapshot? world = context?.GetActiveWorld();
        if (context == null || world == null || !world.PlayerCharacter.IsAlive || context.Social.Comms?.AnswerGift == null)
        {
            widgets.Bar.Visible = false;
            return;
        }

        widgets.Bar.Visible = true;
        PendingGiftSummary summary = SummarizePending(world, context.Content);
        bool hasPending = summary.TotalCount > 0;
        bool hasSellable = summary.SellableItemCount > 0 || summary.StoneGiftCount > 0;
        if (!hasSellable)
        {
            widgets.SellArmed = false;
        }

        widgets.AcceptBtn.Disabled = !hasPending;
        widgets.AcceptBtn.Text = UiText.English
            ? $"Accept All ({summary.TotalCount})"
            : $"一键收礼 ({summary.TotalCount})";
        if (hasPending)
        {
            GameCompat.Golden(widgets.AcceptBtn);
        }
        else
        {
            InkSkin.VenueButton(widgets.AcceptBtn);
        }
        widgets.AcceptBtn.TooltipText = UiText.English
            ? $"Accept all pending gifts that fit in your bag ({summary.BagUsed}/{summary.BagCapacity} slots used). Overflowing gifts stay safely in the Comms Talisman."
            : $"收下所有行囊放得下的待收赠礼（当前行囊 {summary.BagUsed}/{summary.BagCapacity} 格）。放不下的赠礼会保留在灵符中，腾出空位后再收即可。";

        widgets.SellBtn.Disabled = !hasSellable;
        widgets.SellBtn.RemoveThemeColorOverride("font_color");
        InkSkin.VenueButton(widgets.SellBtn);
        long totalStones = summary.TotalCollectibleStonesOnSell;
        if (widgets.SellArmed)
        {
            widgets.SellBtn.Text = UiText.English
                ? $"Confirm (~{totalStones:N0})?"
                : $"确认 (~{totalStones:N0})？";
            widgets.SellBtn.AddThemeColorOverride("font_color", InkSkin.Rooms.Warning);
        }
        else
        {
            widgets.SellBtn.Text = UiText.English
                ? (hasSellable ? $"Sell All (~{totalStones:N0})" : "Sell All (0)")
                : (hasSellable ? $"一键出售 (~{totalStones:N0})" : "一键出售 (0)");
        }
        widgets.SellBtn.TooltipText = UiText.English
            ? $"Sell {summary.SellableItemCount} sellable gift(s) at your normal market rate + collect {summary.StoneGiftCount} Spirit Stone gift(s) (~{totalStones:N0} stones total, no bag space needed). {summary.UnsellableItemCount} unsellable gift(s) will be skipped."
            : $"按当前正常市场价出售 {summary.SellableItemCount} 件可售赠礼并领取 {summary.StoneGiftCount} 份灵石赠礼（共约 {totalStones:N0} 灵石，不占行囊）。{summary.UnsellableItemCount} 件不可售赠礼将自动跳过并保留。";

        if (!string.IsNullOrEmpty(widgets.BannerText))
        {
            widgets.BannerLabel.Text = widgets.BannerText;
            widgets.BannerLabel.AddThemeColorOverride("font_color", widgets.BannerIsWarning ? InkSkin.Rooms.Warning : InkSkin.Rooms.Gold);
            widgets.Banner.AddThemeStyleboxOverride("panel", MakeBannerStyle(widgets.BannerIsWarning));
            widgets.Banner.Visible = true;
        }
        else
        {
            widgets.Banner.Visible = false;
        }
    }

    internal static StyleBoxFlat MakeBannerStyle(bool warning)
    {
        var box = new StyleBoxFlat
        {
            BgColor = warning ? new Color(0.22f, 0.08f, 0.06f, 0.94f) : new Color(0.09f, 0.17f, 0.14f, 0.94f),
            BorderColor = warning ? new Color("ef7d5c") : new Color("86b9a6"),
            AntiAliasing = true,
            ContentMarginLeft = 14f,
            ContentMarginRight = 14f,
            ContentMarginTop = 10f,
            ContentMarginBottom = 10f
        };
        box.SetCornerRadiusAll(10);
        box.SetBorderWidthAll(2);
        return box;
    }

    private static GameBootstrap? ResolveBootstrap(Node node)
    {
        if (SmarterAutoMod.Host != null && GodotObject.IsInstanceValid(SmarterAutoMod.Host))
        {
            return SmarterAutoMod.Host;
        }
        Node? cur = node;
        while (cur != null)
        {
            if (cur is GameBootstrap boot)
            {
                return boot;
            }
            cur = cur.GetParent();
        }
        return node.GetTree()?.Root.FindChild("GameBootstrap", recursive: true, owned: false) as GameBootstrap;
    }

    private static WorldSnapshot SwapPlayer(WorldSnapshot world, WorldCharacter player) =>
        world with
        {
            Characters = world.Characters
                .Select(c => c.PersonId == player.PersonId ? player : c)
                .ToList()
        };

    private static string ItemDisplayName(IContentCatalog content, ItemStack stack)
    {
        string raw = content.Items.Find(stack.ItemId)?.DisplayName ?? stack.ItemId;
        string name = SafeUiText(raw);
        return stack.Quantity > 1 ? $"{name} ×{stack.Quantity}" : name;
    }

    private static bool IsEnglish => _applied && UiText.English;

    private static string SafeUiText(string source) => _applied ? UiText.T(source) : source;

    private static string FormatNamePreview(IReadOnlyList<string> names)
    {
        const int maxShown = 3;
        bool en = IsEnglish;
        string sep = en ? ", " : "、";
        string shown = string.Join(sep, names.Take(maxShown));
        if (names.Count > maxShown)
        {
            shown += en ? ", ..." : "等";
        }
        return shown;
    }
}
