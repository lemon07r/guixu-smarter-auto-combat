using System;
using Godot;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Ui;

namespace SmarterAutoCombat;

internal static class SmarterAutoPanel
{
    private static CanvasLayer? _layer;
    private static ColorRect? _backdrop;
    private static PanelContainer? _panel;
    private static VBoxContainer? _body;
    private static GameBootstrap? _host;
    private static AutoGifts.GiftBatchResult? _lastGiftResult;
    private static bool _sellArmed;

    public static bool IsOpen => _layer != null && GodotObject.IsInstanceValid(_layer) && _layer.Visible;

    public static void Hide()
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            _layer.Visible = false;
        }
        if (_panel != null && GodotObject.IsInstanceValid(_panel))
        {
            _panel.Visible = false;
        }
        _sellArmed = false;
        _lastGiftResult = null;
    }

    public static void Toggle(GameBootstrap host)
    {
        _host = host;
        EnsureBuilt(host);
        if (_layer == null || _panel == null)
        {
            return;
        }
        if (IsOpen)
        {
            Hide();
            return;
        }
        _sellArmed = false;
        _lastGiftResult = null;
        Rebuild();
        _layer.Visible = true;
        _panel.Visible = true;
    }

    private static void EnsureBuilt(GameBootstrap host)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            return;
        }

        var layer = new CanvasLayer { Name = "SmarterAutoLayer", Layer = 141, Visible = false };
        host.AddChild(layer);

        var backdrop = new ColorRect
        {
            Color = new Color(0f, 0f, 0f, 0.55f),
            MouseFilter = Control.MouseFilterEnum.Stop
        };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        backdrop.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton mb && mb.Pressed
                && (mb.ButtonIndex == MouseButton.Left || mb.ButtonIndex == MouseButton.Right))
            {
                Hide();
                backdrop.GetViewport()?.SetInputAsHandled();
            }
        };
        layer.AddChild(backdrop);

        var theme = new Theme { DefaultFontSize = UiType.Size(UiType.Tier.Body) };
        if (UiFonts.Body != null)
        {
            theme.DefaultFont = UiFonts.Body;
        }

        var panel = new PanelContainer
        {
            Visible = true,
            Theme = theme,
            MouseFilter = Control.MouseFilterEnum.Stop,
            ClipContents = true,
            AnchorLeft = 0.18f,
            AnchorRight = 0.82f,
            AnchorTop = 0.07f,
            AnchorBottom = 0.93f,
            OffsetLeft = 0f,
            OffsetRight = 0f,
            OffsetTop = 0f,
            OffsetBottom = 0f
        };
        panel.AddThemeStyleboxOverride("panel", InkSkin.SharedPanel());
        backdrop.AddChild(panel);

        var padding = new MarginContainer();
        padding.AddThemeConstantOverride("margin_left", 36);
        padding.AddThemeConstantOverride("margin_top", 24);
        padding.AddThemeConstantOverride("margin_right", 36);
        padding.AddThemeConstantOverride("margin_bottom", 24);
        panel.AddChild(padding);

        var outer = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        outer.AddThemeConstantOverride("separation", 12);
        padding.AddChild(outer);

        var header = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 12);
        outer.AddChild(header);

        var title = MakeLabel(UiText.English
            ? "Smarter Combat AI & QoL + Treasure Cache Fix"
            : "自动战斗AI、隐藏宝箱常显（修复版）、自动收服与闲谈", UiType.Tier.Title, InkSkin.Rooms.Gold);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.ClipText = true;
        title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        title.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(title);

        var close = new Button
        {
            Text = "×",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(64f, 64f),
            TooltipText = UiText.English ? "Close (Esc / Click outside)" : "关闭 (Esc / 点击空白处)"
        };
        UiType.Apply(close, UiType.Tier.Title);
        InkSkin.VenueButton(close);
        close.Pressed += Hide;
        header.AddChild(close);

        outer.AddChild(new HSeparator());

        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Auto,
            VerticalScrollMode = ScrollContainer.ScrollMode.Auto
        };
        outer.AddChild(scroll);

        var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 14);
        scroll.AddChild(body);

        _layer = layer;
        _backdrop = backdrop;
        _panel = panel;
        _body = body;
    }

    private static void Rebuild()
    {
        if (_body == null || !GodotObject.IsInstanceValid(_body))
        {
            return;
        }
        foreach (Node child in _body.GetChildren())
        {
            _body.RemoveChild(child);
            child.QueueFree();
        }

        var cfg = ModConfig.Current;
        AddToggle("Smart Auto AI / 智能自动战斗 AI", cfg.Enabled, v => cfg.Enabled = v);
        AddToggle("Smart Spirit Beast AI / 灵兽智能战斗 AI", cfg.SmartPetAi, v => cfg.SmartPetAi = v);
        AddToggle("Smart Companion & Puppet AI / 同伴与傀儡智能 AI", cfg.SmartAllyAi, v => cfg.SmartAllyAi = v);
        AddToggle("Auto-Start in Battle / 进战自动开启", cfg.AutoStartInBattle, v => cfg.AutoStartInBattle = v);
        if (AutoHandoff.PauseActive)
        {
            AddToggle("Tactical Pause During Auto / 自动战斗中可战术暂停", cfg.TacticalPauseInAuto, v => cfg.TacticalPauseInAuto = v);
        }
        AddToggle("Use Healing & Mana Pills / 自动服丹", cfg.UsePills, v => cfg.UsePills = v);
        AddToggle("Use Talismans / 自动用符", cfg.UseTalismans, v => cfg.UseTalismans = v);
        AddToggle("Allow Auto-Flee / 允许自动撤离", cfg.AllowAutoFlee, v => cfg.AllowAutoFlee = v);
        AddToggle("Auto-Tame Beasts / 自动收服妖兽", cfg.AutoTame, v => cfg.AutoTame = v);

        _body.AddChild(new HSeparator());
        string consumableMode = Economy.Normalize(cfg.EconomyMode);
        string manaMode = Economy.Normalize(cfg.ManaEconomyMode);
        AddButton($"Consumable Economy / 耗材节约: {EconomyLabel(consumableMode)}", consumableMode != Economy.Off, () => cfg.EconomyMode = consumableMode switch
        {
            Economy.Off => Economy.Trash,
            Economy.Trash => Economy.Always,
            _ => Economy.Off
        });
        AddButton($"Mana Economy / 灵力节约: {EconomyLabel(manaMode)}", manaMode != Economy.Off, () => cfg.ManaEconomyMode = manaMode switch
        {
            Economy.Off => Economy.Trash,
            Economy.Trash => Economy.Always,
            _ => Economy.Off
        });
        if (consumableMode != Economy.Off || manaMode != Economy.Off)
        {
            AddButton($"Economy: Lift at HP / 解除血线: {cfg.EconomyLiftHpPct}%", false,
                () => cfg.EconomyLiftHpPct = cfg.EconomyLiftHpPct switch { >= 75 => 55, >= 55 => 40, >= 40 => 25, _ => 75 });
        }
        _body.AddChild(MakeLabel(
            UiText.English
                ? "Consumable Economy skips talismans, pills, and arts with lasting costs (lifespan/blood/soul/cultivation). Mana Economy skips Mana-costing skills (0-Mana skills only; auto-ignored if you have no 0-Mana attack) and Mana pills. Either lifts for the rest of the fight once HP drops to the lift line (default 75%, the light-wound line)."
                : "耗材节约：在弱敌或所有战斗中跳过符箓、丹药及消耗寿元/精血/神魂/修为的招式。灵力节约：跳过耗灵力的招式（仅用无灵力消耗的招式，若无此类攻击招则自动放行）与回灵丹。两项均在气血降至解除血线（默认 75% 轻伤线）后本场解除。",
            UiType.Tier.Caption, InkSkin.Rooms.Muted));

        _body.AddChild(new HSeparator());
        AddToggle("Auto-Chat on Location Entry / 进地点自动闲谈", cfg.AutoChat, v => cfg.AutoChat = v);
        if (AutoChat.CanRunNow(_host))
        {
            var chatNow = new Button
            {
                Text = "Chat All Here Now / 立即与在场人物闲谈",
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0f, 58f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            UiType.Apply(chatNow, UiType.Tier.Action);
            InkSkin.VenueButton(chatNow);
            chatNow.Pressed += () =>
            {
                Hide();
                if (_host != null)
                {
                    AutoChat.RunNow(_host);
                }
            };
            _body.AddChild(chatNow);
        }
        _body.AddChild(MakeLabel(
            UiText.English
                ? "Auto-Chat: on entering a location, automatically chats once per month with all visible non-hostile NPCs (0 days, skips secluded/laid-up NPCs, independent of combat AI)."
                : "进地点自动闲谈：进入地点时，每月自动与在场的非敌对人物各闲谈一次（不耗天数，跳过闭关与养伤者，不依赖战斗 AI）。",
            UiType.Tier.Caption, InkSkin.Rooms.Muted));

        _body.AddChild(new HSeparator());
        AddToggle("Reveal Treasure Caches / 隐藏宝箱常显", cfg.RevealTreasureCaches, v => cfg.RevealTreasureCaches = v);
        _body.AddChild(MakeLabel(
            UiText.English
                ? "Reveal Treasure Caches: shows this year's sealed field caches on the map and at their sites without buying maps (reopen the map to refresh). Opening keeps the normal days, Vitality/Mana and craft costs; guardian beasts must still be beaten."
                  + (TreasureCaches.Active ? "" : " (Unavailable: game hooks failed to load.)")
                : "隐藏宝箱常显：无需购买藏宝图，重新打开郡图即可查看当年未取空的宝箱。开启时照常消耗时间、气血或灵力，仍需满足造诣要求或击败守兽。"
                  + (TreasureCaches.Active ? "" : "（不可用：游戏挂钩加载失败。）"),
            UiType.Tier.Caption, InkSkin.Rooms.Muted));

        _body.AddChild(new HSeparator());
        AddToggle("Auto-Pet Beasts in Cave / 回洞府自动抚摸灵兽", cfg.AutoPet, v => cfg.AutoPet = v);
        AddToggle("Auto-Collect Garden Basket / 自动收取灵兽园储物篮", cfg.AutoCollectBeastBasket, v => cfg.AutoCollectBeastBasket = v);
        AddToggle("Pet Care Reminders / 灵兽照料提醒", cfg.PetCareReminders, v => cfg.PetCareReminders = v);
        if (AutoPet.TrySummarize(_host) is { } petSummary)
        {
            string petLine = UiText.English
                ? $"Beast Garden: {(petSummary.AtHome ? "At Cave" : "Away")} · Pettable: {petSummary.PettableCount} · Basket: {petSummary.BasketCount}/{petSummary.BasketCap}"
                : $"灵兽园：{(petSummary.AtHome ? "洞府中" : "外出中")} · 可抚摸 {petSummary.PettableCount} 只 · 储物篮 {petSummary.BasketCount}/{petSummary.BasketCap}";
            _body.AddChild(MakeLabel(petLine, UiType.Tier.Body, InkSkin.Rooms.Gold));

            if (cfg.PetCareReminders && petSummary.Alerts.Count > 0)
            {
                _body.AddChild(MakeLabel(string.Join(" · ", petSummary.Alerts), UiType.Tier.Caption, InkSkin.Rooms.Gold));
            }

            if (petSummary.AtHome)
            {
                var petRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                petRow.AddThemeConstantOverride("separation", 10);
                _body.AddChild(petRow);

                var petNowBtn = new Button
                {
                    Text = UiText.English ? $"Pet All Now ({petSummary.PettableCount})" : $"立即抚摸全部 ({petSummary.PettableCount})",
                    Disabled = petSummary.PettableCount == 0,
                    FocusMode = Control.FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(0f, 54f),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                };
                UiType.Apply(petNowBtn, UiType.Tier.Action);
                InkSkin.VenueButton(petNowBtn);
                petNowBtn.Pressed += () =>
                {
                    if (_host != null) AutoPet.RunPetAllNow(_host);
                    Rebuild();
                };
                petRow.AddChild(petNowBtn);

                var basketBtn = new Button
                {
                    Text = UiText.English ? $"Collect Basket ({petSummary.BasketCount})" : $"收取储物篮 ({petSummary.BasketCount})",
                    Disabled = petSummary.BasketCount == 0,
                    FocusMode = Control.FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(0f, 54f),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                };
                UiType.Apply(basketBtn, UiType.Tier.Action);
                InkSkin.VenueButton(basketBtn);
                basketBtn.Pressed += () =>
                {
                    if (_host != null) AutoPet.RunCollectBasketNow(_host);
                    Rebuild();
                };
                petRow.AddChild(basketBtn);
            }
        }
        _body.AddChild(MakeLabel(
            UiText.English
                ? "Auto-Pet: on arriving at your cave or completing time-advancing activities in cave (crafting, seclusion, study, rest), pets all eligible garden beasts (0 days, 0 cost)."
                : "自动抚摸：回到洞府或在洞府内完成耗时活动（炼制、闭关、研习、休养等）后，自动抚摸所有可互动的园中灵兽（不耗时、零消耗）。",
            UiType.Tier.Caption, InkSkin.Rooms.Muted));

        if (AutoGifts.CanRunNow(_host) && AutoGifts.TrySummarize(_host) is { } giftSummary)
        {
            _body.AddChild(new HSeparator());
            long totalSellStones = giftSummary.TotalCollectibleStonesOnSell;
            string summaryLine = UiText.English
                ? $"Comms Gifts: {giftSummary.TotalCount} pending ({giftSummary.ItemGiftCount} item, {giftSummary.StoneGiftCount} stone) · Bag: {giftSummary.BagUsed}/{giftSummary.BagCapacity}"
                : $"传音赠礼：待收 {giftSummary.TotalCount} 份（物品 {giftSummary.ItemGiftCount}、灵石 {giftSummary.StoneGiftCount}）· 行囊：{giftSummary.BagUsed}/{giftSummary.BagCapacity}";
            if (totalSellStones > 0)
            {
                summaryLine += UiText.English
                    ? $" · Est. Sell: ~{totalSellStones:N0}"
                    : $" · 折现约 {totalSellStones:N0} 灵石";
            }
            _body.AddChild(MakeLabel(summaryLine, UiType.Tier.Body, InkSkin.Rooms.Gold));

            var giftRow = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            giftRow.AddThemeConstantOverride("separation", 10);
            _body.AddChild(giftRow);

            bool hasPending = giftSummary.TotalCount > 0;
            var acceptAllBtn = new Button
            {
                Text = UiText.English
                    ? $"Accept All Gifts ({giftSummary.TotalCount})"
                    : $"一键收礼 ({giftSummary.TotalCount})",
                Disabled = !hasPending,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0f, 58f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                ClipText = true
            };
            UiType.Apply(acceptAllBtn, UiType.Tier.Action);
            if (hasPending)
            {
                GameCompat.Golden(acceptAllBtn);
            }
            else
            {
                InkSkin.VenueButton(acceptAllBtn);
            }
            acceptAllBtn.Pressed += () =>
            {
                _sellArmed = false;
                if (_host != null)
                {
                    _lastGiftResult = AutoGifts.RunAcceptAll(_host);
                }
                Callable.From(Rebuild).CallDeferred();
            };
            giftRow.AddChild(acceptAllBtn);

            bool hasSellable = giftSummary.SellableItemCount > 0 || giftSummary.StoneGiftCount > 0;
            if (!hasSellable)
            {
                _sellArmed = false;
            }
            string sellText;
            if (_sellArmed)
            {
                sellText = UiText.English
                    ? $"Confirm Sell ({giftSummary.SellableItemCount}) ~{totalSellStones:N0}?"
                    : $"确认出售 ({giftSummary.SellableItemCount}) ~{totalSellStones:N0} 灵石？";
            }
            else
            {
                sellText = UiText.English
                    ? (hasSellable ? $"Sell All Gifts (~{totalSellStones:N0})" : "Sell All Gifts (0)")
                    : (hasSellable ? $"一键出售 (~{totalSellStones:N0} 灵石)" : "一键出售 (0)");
            }
            var sellAllBtn = new Button
            {
                Text = sellText,
                Disabled = !hasSellable,
                FocusMode = Control.FocusModeEnum.None,
                CustomMinimumSize = new Vector2(0f, 58f),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                ClipText = true
            };
            UiType.Apply(sellAllBtn, UiType.Tier.Action);
            InkSkin.VenueButton(sellAllBtn);
            if (_sellArmed)
            {
                sellAllBtn.AddThemeColorOverride("font_color", InkSkin.Rooms.Warning);
            }
            sellAllBtn.Pressed += () =>
            {
                if (!_sellArmed)
                {
                    _sellArmed = true;
                    Callable.From(Rebuild).CallDeferred();
                    return;
                }
                _sellArmed = false;
                if (_host != null)
                {
                    _lastGiftResult = AutoGifts.RunSellAll(_host);
                }
                Callable.From(Rebuild).CallDeferred();
            };
            giftRow.AddChild(sellAllBtn);

            if (_lastGiftResult is { } giftResult)
            {
                bool isWarning = giftResult.HasOverflow || giftResult.SkippedUnsellableCount > 0;
                var banner = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                banner.AddThemeStyleboxOverride("panel", AutoGifts.MakeBannerStyle(isWarning));
                var bannerLabel = MakeLabel(
                    AutoGifts.FormatResultSummary(giftResult),
                    UiType.Tier.Caption,
                    isWarning ? InkSkin.Rooms.Warning : InkSkin.Rooms.Gold);
                banner.AddChild(bannerLabel);
                _body.AddChild(banner);
            }

            _body.AddChild(MakeLabel(
                "Comms Gifts: Accept All takes gifts until your bag is full and leaves overflow pending; Sell All sells sellable gifts directly at your normal market sell rate (requires 2 clicks) and skips unsellable items.",
                UiType.Tier.Caption,
                InkSkin.Rooms.Muted));
        }

        _body.AddChild(new HSeparator());
        _body.AddChild(MakeLabel($"{SmarterAutoMod.HotkeyDisplay}: Toggle panel (edit hotkey in config.json). Manual combat & HUD Auto work as vanilla.",
            UiType.Tier.Caption, InkSkin.Rooms.Muted));
    }

    private static string EconomyLabel(string mode) => mode switch
    {
        Economy.Trash => "Easy Fights / 弱敌",
        Economy.Always => "Always / 始终",
        _ => "OFF"
    };

    private static void AddToggle(string label, bool value, Action<bool> setter) =>
        AddButton($"{label}: {(value ? "ON" : "OFF")}", value, () => setter(!value));

    private static void AddButton(string text, bool highlighted, Action onPress)
    {
        var btn = new Button
        {
            Text = text,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0f, 58f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        UiType.Apply(btn, UiType.Tier.Action);
        if (highlighted)
        {
            GameCompat.Golden(btn);
        }
        else
        {
            InkSkin.VenueButton(btn);
        }
        btn.Pressed += () =>
        {
            _sellArmed = false;
            onPress();
            ModConfig.Save();
            Callable.From(Rebuild).CallDeferred();
        };
        _body?.AddChild(btn);
    }

    private static Label MakeLabel(string text, UiType.Tier tier, Color color)
    {
        var label = new Label { Text = text };
        UiType.Apply(label, tier);
        if (tier == UiType.Tier.Caption)
        {
            UiType.Wrap(label);
        }
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
