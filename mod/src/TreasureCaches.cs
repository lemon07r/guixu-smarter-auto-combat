using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Xgame.Application.Contracts;
using Xgame.Application.World;
using Xgame.Domain.World;

namespace SmarterAutoCombat;

// Opt-in "Reveal Treasure Caches": lists this year's sealed field caches as if their maps had been bought, and records
// the location only when the player commits to a valid on-site open/unseal/fight. The game's own Act still validates,
// charges the normal cost, starts the guardian fight and unseals — nothing about the cache itself is changed here.
internal static class TreasureCaches
{
    private static bool _applied;

    // True only when every hook is in place; prefixes stay inert otherwise.
    internal static bool Active => _applied;

    private static bool Revealing => _applied && ModConfig.Current.RevealTreasureCaches;

    public static void Apply(Harmony harmony)
    {
        if (_applied)
        {
            return;
        }

        var act = AccessTools.Method(typeof(TreasureCacheService), nameof(TreasureCacheService.Act),
            new[] { typeof(WorldSnapshot), typeof(IContentCatalog), typeof(string), typeof(string) })
            ?? throw new MissingMethodException(nameof(TreasureCacheService), nameof(TreasureCacheService.Act));
        var known = AccessTools.Method(typeof(TreasureCacheService), nameof(TreasureCacheService.KnownCaches),
            new[] { typeof(WorldSnapshot) })
            ?? throw new MissingMethodException(nameof(TreasureCacheService), nameof(TreasureCacheService.KnownCaches));
        MethodInfo actPrefix = AccessTools.Method(typeof(TreasureCaches), nameof(BeforeAct));
        MethodInfo knownPrefix = AccessTools.Method(typeof(TreasureCaches), nameof(BeforeKnownCaches));

        // Act first: a revealed cache must never be offered while opening it would charge without unsealing.
        harmony.Patch(act, prefix: new HarmonyMethod(actPrefix));
        try
        {
            harmony.Patch(known, prefix: new HarmonyMethod(knownPrefix));
        }
        catch
        {
            try { harmony.Unpatch(act, actPrefix); } catch { }
            throw;
        }
        _applied = true;
    }

    // Current-year, non-empty treasure lots, without consulting or recording knowledge.
    internal static IReadOnlyList<LootContainerState> CurrentCaches(WorldSnapshot world)
    {
        int year = world.CurrentDate.Year;
        return world.LootContainerList
            .Where(c => !c.Empty && TreasureCacheLot.Of(c) is { } lot && lot.Year == year)
            .ToArray();
    }

    private static bool BeforeKnownCaches(WorldSnapshot __0, ref IReadOnlyList<LootContainerState> __result)
    {
        if (!Revealing || __0 == null)
        {
            return true;
        }
        try
        {
            __result = CurrentCaches(__0);
            return false;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_TREASURE_ERROR: " + ex.Message);
            return true;
        }
    }

    private static bool BeforeAct(ref WorldSnapshot __0, IContentCatalog __1, string __2, string __3,
        ref TreasureCacheOutcome __result)
    {
        if (!Revealing || __3 is not ("open" or "unseal" or "fight"))
        {
            return true;
        }
        try
        {
            var brief = TreasureCacheService.At(__0, __1, __2);
            if (brief == null || !brief.Actions.Any(a => a.Id == __3 && a.Refusal == null)
                || TreasureCacheService.Known(__0, brief.Cache))
            {
                return true;
            }
            var discovered = TreasureCacheService.Discover(__0, __2);
            if (TreasureCacheService.Known(discovered, brief.Cache))
            {
                __0 = discovered;
                return true;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_TREASURE_ERROR: " + ex.Message);
        }
        // Act charges before Unseal checks discovery. Never let a failed discovery spend resources.
        __result = new TreasureCacheOutcome(__0, false, 0, false,
            "Could not record this cache. No action taken. / 未能记录宝箱位置，未执行操作。");
        return false;
    }
}
