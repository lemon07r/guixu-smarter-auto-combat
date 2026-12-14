using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using HarmonyLib;
using Xgame.GodotPresentation.Screens;

namespace SmarterAutoCombat;

public static class SmartCombatPatches
{
    private static readonly ConditionalWeakTable<CombatWorld, object> AutoStartedWorlds = new();
    private static AccessTools.FieldRef<BattleScreen, bool>? _battleAutoEdge;
    private static bool _applied;

    public static void Apply(Harmony harmony)
    {
        if (_applied)
        {
            return;
        }
        if (!StageAccess.EnsureBound())
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_DISABLED: StageAccess binding failed.");
            return;
        }

        var brains = StageAccess.BrainsType!;
        PatchMethod(harmony, AccessTools.Constructor(typeof(CombatWorld), new[] { typeof(CombatSetup) }),
            prefix: nameof(CombatWorldCtorPrefix));
        PatchMethod(harmony, AccessTools.Method(typeof(CombatWorld), nameof(CombatWorld.Advance), new[] { typeof(double), typeof(CombatCommand) }),
            prefix: nameof(CombatWorldAdvancePrefix));

        PatchMethod(harmony, AccessTools.Method(brains, "Fits"),
            postfix: nameof(FitsPostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "Evade"),
            postfix: nameof(EvadePostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "WantsPill"),
            prefix: nameof(WantsPillPrefix));
        PatchMethod(harmony, AccessTools.Method(brains, "WantsOut"),
            prefix: nameof(WantsOutPrefix));
        try
        {
            SmartTaming.Apply(harmony);
        }
        catch (Exception ex)
        {
            // Optional feature: a binding failure must not take down the rest of the mod.
            Console.WriteLine("GUIXU_SMARTER_AUTO_TAME_DISABLED: " + ex.Message);
        }

        try
        {
            var autoEdgeField = AccessTools.Field(typeof(BattleScreen), "_autoEdge");
            var readyMethod = AccessTools.Method(typeof(BattleScreen), nameof(BattleScreen._Ready));
            if (autoEdgeField != null && autoEdgeField.FieldType == typeof(bool) && readyMethod != null)
            {
                _battleAutoEdge = AccessTools.FieldRefAccess<BattleScreen, bool>("_autoEdge");
                harmony.Patch(readyMethod, postfix: new HarmonyMethod(typeof(SmartCombatPatches), nameof(BattleScreenReadyPostfix)));
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_BATTLE_UI_SKIPPED: " + ex.Message);
        }

        _applied = true;
    }

    private static void PatchMethod(Harmony harmony, MethodBase? target, string? prefix = null, string? postfix = null, string? finalizer = null)
    {
        if (target == null)
        {
            throw new MissingMethodException("Target method not found for Harmony patch: " + (prefix ?? postfix ?? finalizer));
        }
        harmony.Patch(
            target,
            prefix != null ? new HarmonyMethod(typeof(SmartCombatPatches), prefix) : null,
            postfix != null ? new HarmonyMethod(typeof(SmartCombatPatches), postfix) : null,
            null,
            finalizer != null ? new HarmonyMethod(typeof(SmartCombatPatches), finalizer) : null);
    }

    private static void CombatWorldCtorPrefix(ref CombatSetup setup)
    {
        try
        {
            if (!ModConfig.Current.Enabled || setup.Units.Count == 0)
            {
                return;
            }
            bool anyPlayer = false;
            for (int i = 0; i < setup.Units.Count; i++)
            {
                if (setup.Units[i].IsPlayer)
                {
                    anyPlayer = true;
                    break;
                }
            }
            if (!anyPlayer)
            {
                return;
            }

            bool beastsOnly = IsBeastsOnly(setup);

            var tunedUnits = new UnitStart[setup.Units.Count];
            for (int i = 0; i < setup.Units.Count; i++)
            {
                var u = setup.Units[i];
                if (u.IsPlayer)
                {
                    var baseBrain = u.Brain ?? setup.Brain;
                    tunedUnits[i] = u with { Brain = SmartBrainFactory.TuneForPlayer(baseBrain, beastsOnly) };
                }
                else
                {
                    tunedUnits[i] = u;
                }
            }
            setup = setup with { Units = tunedUnits };
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CTOR_ERR: " + ex.Message);
        }
    }

    internal static bool IsBeastsOnly(CombatSetup setup)
    {
        int playerTeam = 0;
        foreach (var u in setup.Units)
        {
            if (u.IsPlayer)
            {
                playerTeam = u.Team;
                break;
            }
        }
        foreach (var u in setup.Units)
        {
            if (u.Team != playerTeam && u.Spec.Actor != UnitActor.Static)
            {
                return false;
            }
        }
        return true;
    }

    private static void BattleScreenReadyPostfix(BattleScreen __instance)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.AutoStartInBattle || _battleAutoEdge == null)
        {
            return;
        }
        _battleAutoEdge(__instance) = true;
    }

    private static void CombatWorldAdvancePrefix(CombatWorld __instance, ref CombatCommand playerCommand)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.AutoStartInBattle)
        {
            return;
        }
        if (__instance.Paused || __instance.Waiting != null || __instance.Status != CombatStatus.Running)
        {
            return;
        }
        if (AutoStartedWorlds.TryGetValue(__instance, out _))
        {
            return;
        }
        AutoStartedWorlds.Add(__instance, new object());
        if (!playerCommand.Auto.HasValue)
        {
            playerCommand = playerCommand with { Auto = true };
        }
    }

    // Tiered ("beat") skills: while the tier gate waits for the tier skill, vanilla blocks every other skill even when
    // the tier skill is still cooling down. Let short casts fill that dead time if they finish before it is ready.
    // Also enforces the "use talismans" toggle, since every skill candidate passes through Fits.
    private static void FitsPostfix(object self, int index, object target, CombatSetup setup, bool hurry, ref bool __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }
        var skills = StageAccess.SkillsArray(self);
        var mine = StageAccess.SlotSpec(skills.GetValue(index)!);
        if (!ModConfig.Current.UseTalismans && StageAccess.Start(self).Talismans.ContainsKey(mine.Id))
        {
            __result = false;
            return;
        }
        // Before beat fill, which can turn a vanilla "no" into "yes".
        if (Economy.Blocks(self, mine) && Economy.Active(self, setup))
        {
            __result = false;
            return;
        }
        if (__result)
        {
            return;
        }
        if (mine.Focus != null || mine.Vent != null || mine.Tiers is { Keep: true, SpendAt: > 0 })
        {
            return;
        }
        double wait = double.PositiveInfinity;
        bool gated = false;
        foreach (var slot in skills)
        {
            var spec = StageAccess.SlotSpec(slot!);
            var layered = StageAccess.SlotLayered(slot!);
            if (spec.Tiers is not { Keep: true, SpendAt: > 0 } tiers || layered == null || layered.Length == 0)
            {
                continue;
            }
            int stacks = StageAccess.StacksOf(self, tiers.Status);
            if (stacks <= 0 || ReferenceEquals(StageAccess.SlotSpec(layered.GetValue(Math.Min(stacks, layered.Length) - 1)!), spec))
            {
                continue;
            }
            if (StageAccess.IsSpent(self, slot!) || StageAccess.Admits(self, slot!))
            {
                return;
            }
            gated = true;
            wait = Math.Min(wait, StageAccess.SlotCooldown(slot!));
        }
        if (!gated)
        {
            return;
        }
        double castT = (mine.Timing?.Windup ?? 0.0) + (mine.Timing?.Impact ?? 0.0) + (mine.Timing?.Recover ?? 0.0);
        if (castT <= wait + 0.05)
        {
            __result = true;
        }
    }

    private static void EvadePostfix(object self, CombatSetup setup, ref Spot? __result, ref bool dash)
    {
        if (!__result.HasValue || dash || !ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }
        if (StageAccess.DashCooldown(self) > 0.0 || StageAccess.DashLeft(self) > 0.0 || !StageAccess.CanAct(self))
        {
            return;
        }
        var dodging = StageAccess.Dodging(self);
        if (dodging == null)
        {
            return;
        }
        // ETA via Threat.Reaches: projectiles are built with ImpactIn = 0, which made every dodged shot look imminent.
        double eta = StageAccess.ThreatEta(dodging, self);
        var threatSkill = StageAccess.ThreatSkill(dodging);
        if (eta < 0.35 || StageAccess.Carries(threatSkill, setup, StageAccess.Controlling))
        {
            dash = true;
        }
    }

    // Vanilla pill timing is kept; this only honours the "use pills" toggle and economy mode.
    private static bool WantsPillPrefix(object self, CombatSetup setup, ref int? __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        if (ModConfig.Current.UsePills && !Economy.Active(self, setup))
        {
            return true;
        }
        __result = null;
        return false;
    }

    private static bool WantsOutPrefix(object self, ref bool __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        if (!ModConfig.Current.AllowAutoFlee)
        {
            __result = false;
            return false;
        }
        return true;
    }
}
