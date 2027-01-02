using System;
using System.Collections.Generic;
using Godot;
using HarmonyLib;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.GodotPresentation.Navigation;
using Xgame.GodotPresentation.Ui;
using Xgame.Infrastructure.Modding;

namespace SmarterAutoCombat;

public static class SmarterAutoMod
{
    public readonly record struct HotkeyBinding(Key Key, bool Ctrl, bool Shift, bool Alt, string Display);

    private static readonly HotkeyBinding DefaultHotkey = new(Key.F8, false, false, false, "F8");
    private static string? _cachedHotkeySpec;
    private static HotkeyBinding _cachedHotkey = DefaultHotkey;
    private static bool _swallowRightRelease;

    internal static GameBootstrap? Host { get; private set; }

    public static string HotkeyDisplay => GetActiveHotkey().Display;

    [ModInitializer]
    public static void Initialize(ModCodeContext context)
    {
        ModConfig.Load(context.Folder);
        var harmony = new Harmony(context.ModId);
        try
        {
            SmartCombatPatches.Apply(harmony);
        }
        catch (Exception ex)
        {
            // Applied first, so this removes only the half-bound combat hooks; the other features still load below.
            harmony.UnpatchAll(context.ModId);
            Console.WriteLine("GUIXU_SMARTER_AUTO_COMBAT_DISABLED: " + ex.Message);
        }
        try
        {
            AutoHandoff.Apply(harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_BATTLE_UI_SKIPPED: " + ex.Message);
        }
        GuixuModShared.OldGameNotice.Install(harmony, context.Folder);

        try
        {
            SmartTaming.Apply(harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_TAME_DISABLED: " + ex.Message);
        }

        try
        {
            var processMethod = AccessTools.Method(typeof(GameBootstrap), nameof(GameBootstrap._Process));
            if (processMethod != null)
            {
                harmony.Patch(processMethod, postfix: new HarmonyMethod(typeof(SmarterAutoMod), nameof(OnProcess)));
            }
            var rcbInput = AccessTools.Method(typeof(RightClickBack), nameof(RightClickBack._Input), new[] { typeof(InputEvent) });
            if (rcbInput != null)
            {
                harmony.Patch(rcbInput, prefix: new HarmonyMethod(typeof(SmarterAutoMod), nameof(BeforeRightClickBackInput)));
            }
            var navMethod = AccessTools.Method(typeof(ScreenRouter), nameof(ScreenRouter.Navigate), new[] { typeof(ScreenId) });
            if (navMethod != null)
            {
                harmony.Patch(navMethod, prefix: new HarmonyMethod(typeof(SmarterAutoMod), nameof(BeforeScreenNavigate)));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_UI_PATCH_SKIPPED: " + ex.Message);
        }

        try
        {
            AutoChat.Apply(harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CHAT_DISABLED: " + ex.Message);
        }

        try
        {
            TreasureCaches.Apply(harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_TREASURE_DISABLED: " + ex.Message);
        }

        try
        {
            AutoGifts.Apply(harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_GIFTS_DISABLED: " + ex.Message);
        }

        try
        {
            AutoPet.Apply(harmony);
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_PET_DISABLED: " + ex.Message);
        }

        Console.WriteLine("GUIXU_SMARTER_AUTO_READY: " + context.ModId);
    }

    public static HotkeyBinding ParseHotkey(string? spec)
    {
        if (string.IsNullOrWhiteSpace(spec))
        {
            return DefaultHotkey;
        }

        bool ctrl = false;
        bool shift = false;
        bool alt = false;
        Key key = Key.None;

        foreach (string raw in spec.Split('+'))
        {
            string token = raw.Trim();
            if (token.Length == 0)
            {
                continue;
            }

            if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
                || token.Equals("Control", StringComparison.OrdinalIgnoreCase)
                || token.Equals("Meta", StringComparison.OrdinalIgnoreCase)
                || token.Equals("Cmd", StringComparison.OrdinalIgnoreCase)
                || token.Equals("Super", StringComparison.OrdinalIgnoreCase))
            {
                ctrl = true;
                continue;
            }

            if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                shift = true;
                continue;
            }

            if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                alt = true;
                continue;
            }

            if (key != Key.None)
            {
                return DefaultHotkey;
            }

            if (int.TryParse(token, out _)
                || !Enum.TryParse<Key>(token, ignoreCase: true, out Key parsed)
                || parsed == Key.None
                || !Enum.IsDefined(parsed))
            {
                return DefaultHotkey;
            }

            key = parsed;
        }

        if (key == Key.None)
        {
            return DefaultHotkey;
        }

        var parts = new List<string>(4);
        if (ctrl) parts.Add("Ctrl");
        if (shift) parts.Add("Shift");
        if (alt) parts.Add("Alt");
        parts.Add(key.ToString());
        return new HotkeyBinding(key, ctrl, shift, alt, string.Join("+", parts));
    }

    private static HotkeyBinding GetActiveHotkey()
    {
        string spec = ModConfig.Current.Hotkey ?? "";
        if (!string.Equals(_cachedHotkeySpec, spec, StringComparison.Ordinal))
        {
            _cachedHotkey = ParseHotkey(spec);
            _cachedHotkeySpec = spec;
        }
        return _cachedHotkey;
    }

    private static bool _hotkeyHeld;

    private static void OnProcess(GameBootstrap __instance)
    {
        try
        {
            Host = __instance;
            var hk = GetActiveHotkey();
            if (!hk.Ctrl && !hk.Alt && __instance.GetViewport()?.GuiGetFocusOwner() is LineEdit or TextEdit)
            {
                _hotkeyHeld = false;
                return;
            }
            bool ctrlOrMeta = Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta);
            bool shift = Input.IsKeyPressed(Key.Shift);
            bool alt = Input.IsKeyPressed(Key.Alt);
            bool pressed = Input.IsKeyPressed(hk.Key)
                && ctrlOrMeta == hk.Ctrl
                && shift == hk.Shift
                && alt == hk.Alt;
            if (pressed && !_hotkeyHeld)
            {
                SmarterAutoPanel.Toggle(__instance);
            }
            _hotkeyHeld = pressed;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_TICK_ERROR: " + ex.Message);
        }
    }

    private static bool BeforeRightClickBackInput(RightClickBack __instance, InputEvent __0)
    {
        if (_swallowRightRelease && __0 is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: false })
        {
            _swallowRightRelease = false;
            __instance.GetViewport()?.SetInputAsHandled();
            return false;
        }
        if (!SmarterAutoPanel.IsOpen)
        {
            return true;
        }
        if (__0 is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            SmarterAutoPanel.Hide();
            __instance.GetViewport()?.SetInputAsHandled();
            return false;
        }
        if (__0 is InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }
            && UiPreferences.Current.RightClickBack)
        {
            SmarterAutoPanel.Hide();
            _swallowRightRelease = true;
            __instance.GetViewport()?.SetInputAsHandled();
            return false;
        }
        return true;
    }

    private static void BeforeScreenNavigate()
    {
        _swallowRightRelease = false;
        SmarterAutoPanel.Hide();
    }
}
