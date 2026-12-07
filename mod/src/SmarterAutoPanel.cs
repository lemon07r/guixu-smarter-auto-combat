using System;
using Godot;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Ui;

namespace SmarterAutoCombat;

internal static class SmarterAutoPanel
{
    private static CanvasLayer? _layer;
    private static PanelContainer? _panel;
    private static VBoxContainer? _body;

    public static void Toggle(GameBootstrap host)
    {
        EnsureBuilt(host);
        if (_panel == null)
        {
            return;
        }
        if (_panel.Visible)
        {
            _panel.Visible = false;
            return;
        }
        Rebuild();
        _panel.Visible = true;
    }

    private static void EnsureBuilt(GameBootstrap host)
    {
        if (_layer != null && GodotObject.IsInstanceValid(_layer))
        {
            return;
        }

        var layer = new CanvasLayer { Name = "SmarterAutoLayer", Layer = 141 };
        host.AddChild(layer);

        var theme = new Theme { DefaultFontSize = UiType.Size(UiType.Tier.Body) };
        if (UiFonts.Body != null)
        {
            theme.DefaultFont = UiFonts.Body;
        }

        var panel = new PanelContainer
        {
            Visible = false,
            Theme = theme,
            MouseFilter = Control.MouseFilterEnum.Stop,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0.5f,
            AnchorBottom = 0.5f,
            OffsetLeft = -440f,
            OffsetRight = 440f,
            OffsetTop = -360f,
            OffsetBottom = 360f
        };
        panel.AddThemeStyleboxOverride("panel", InkSkin.SharedPanel());
        layer.AddChild(panel);

        var padding = new MarginContainer();
        padding.AddThemeConstantOverride("margin_left", 36);
        padding.AddThemeConstantOverride("margin_top", 28);
        padding.AddThemeConstantOverride("margin_right", 36);
        padding.AddThemeConstantOverride("margin_bottom", 28);
        panel.AddChild(padding);

        var body = new VBoxContainer();
        body.AddThemeConstantOverride("separation", 14);
        padding.AddChild(body);

        _layer = layer;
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

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 12);
        _body.AddChild(header);

        var title = MakeLabel("Smarter Auto Combat / 智能自动战斗", UiType.Tier.Title, InkSkin.Rooms.Gold);
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        title.VerticalAlignment = VerticalAlignment.Center;
        header.AddChild(title);

        var close = new Button
        {
            Text = "×",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(48f, 48f)
        };
        UiType.Apply(close, UiType.Tier.Title);
        InkSkin.VenueButton(close);
        close.Pressed += () =>
        {
            if (_panel != null && GodotObject.IsInstanceValid(_panel))
            {
                _panel.Visible = false;
            }
        };
        header.AddChild(close);

        _body.AddChild(new HSeparator());

        var cfg = ModConfig.Current;
        AddToggle("Smart Auto AI / 智能自动战斗 AI", cfg.Enabled, v => cfg.Enabled = v);
        AddToggle("Auto-Start in Battle / 进战自动开启", cfg.AutoStartInBattle, v => cfg.AutoStartInBattle = v);
        AddToggle("Use Healing & Focus Pills / 自动服丹", cfg.UsePills, v => cfg.UsePills = v);
        AddToggle("Use Talismans / 自动用符", cfg.UseTalismans, v => cfg.UseTalismans = v);
        AddToggle("Allow Auto-Flee / 允许自动撤离", cfg.AllowAutoFlee, v => cfg.AllowAutoFlee = v);
        AddToggle("Auto-Tame Beasts / 自动收服妖兽", cfg.AutoTame, v => cfg.AutoTame = v);

        _body.AddChild(new HSeparator());
        _body.AddChild(MakeLabel($"{SmarterAutoMod.HotkeyDisplay}: Toggle panel (edit hotkey in config.json). Manual combat & HUD Auto work as vanilla.",
            UiType.Tier.Caption, InkSkin.Rooms.Muted));
    }

    private static void AddToggle(string label, bool value, Action<bool> setter)
    {
        var btn = new Button
        {
            Text = $"{label}: {(value ? "ON" : "OFF")}",
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(0f, 58f),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        UiType.Apply(btn, UiType.Tier.Action);
        if (value)
        {
            InkSkin.Golden(btn);
        }
        else
        {
            InkSkin.VenueButton(btn);
        }
        btn.Pressed += () =>
        {
            setter(!value);
            ModConfig.Save();
            Callable.From(Rebuild).CallDeferred();
        };
        _body?.AddChild(btn);
    }

    private static Label MakeLabel(string text, UiType.Tier tier, Color color)
    {
        var label = new Label { Text = text };
        UiType.Apply(label, tier);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
