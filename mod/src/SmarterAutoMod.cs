using System;
using Godot;
using HarmonyLib;
using Xgame.GodotPresentation.Bootstrap;
using Xgame.Infrastructure.Modding;

namespace SmarterAutoCombat;

public static class SmarterAutoMod
{
    [ModInitializer]
    public static void Initialize(ModCodeContext context)
    {
        ModConfig.Load(context.Folder);
        var harmony = new Harmony(context.ModId);
        SmartCombatPatches.Apply(harmony);

        try
        {
            var processMethod = AccessTools.Method(typeof(GameBootstrap), nameof(GameBootstrap._Process));
            if (processMethod != null)
            {
                harmony.Patch(processMethod, postfix: new HarmonyMethod(typeof(SmarterAutoMod), nameof(OnProcess)));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_UI_PATCH_SKIPPED: " + ex.Message);
        }

        Console.WriteLine("GUIXU_SMARTER_AUTO_READY: " + context.ModId);
    }

    private static bool _hotkeyHeld;

    private static void OnProcess(GameBootstrap __instance)
    {
        try
        {
            bool pressed = Input.IsKeyPressed(Key.F8)
                && (Input.IsKeyPressed(Key.Ctrl) || Input.IsKeyPressed(Key.Meta));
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
}
