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

namespace SmarterAutoCombat;

public static class SmartCombatPatches
{
    private static readonly ConditionalWeakTable<CombatWorld, object> AutoStartedWorlds = new();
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

        PatchMethod(harmony, AccessTools.Method(brains, "Decide"),
            prefix: nameof(DecidePrefix), postfix: nameof(DecidePostfix), finalizer: nameof(DecideFinalizer));
        PatchMethod(harmony, AccessTools.Method(brains, "Weighted"),
            prefix: nameof(WeightedPrefix));
        PatchMethod(harmony, AccessTools.Method(brains, "Timed"),
            postfix: nameof(TimedPostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "Evade"),
            postfix: nameof(EvadePostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "WantsPill"),
            prefix: nameof(WantsPillPrefix));
        PatchMethod(harmony, AccessTools.Method(brains, "WantsOut"),
            prefix: nameof(WantsOutPrefix));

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

            var tunedUnits = new UnitStart[setup.Units.Count];
            for (int i = 0; i < setup.Units.Count; i++)
            {
                var u = setup.Units[i];
                if (u.IsPlayer)
                {
                    var baseBrain = u.Brain ?? setup.Brain;
                    tunedUnits[i] = u with { Brain = SmartBrainFactory.TuneForPlayer(baseBrain) };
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

    private static void CombatWorldAdvancePrefix(CombatWorld __instance, ref CombatCommand playerCommand)
    {
        if (!ModConfig.Current.Enabled || !ModConfig.Current.AutoStartInBattle)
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

    private static void DecidePrefix(object self, IEnumerable units, CombatSetup setup)
    {
        if (ModConfig.Current.Enabled && StageAccess.IsPlayer(self))
        {
            SmartScoring.BeginDecision(self, units, setup);
        }
    }

    private static void DecidePostfix(object self, CombatSetup setup, ref CombatCommand __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }

        var ctx = SmartScoring.CurrentContext;
        if (ctx == null || !ReferenceEquals(ctx.Self, self) || ctx.Enemies.Count < 2)
        {
            return;
        }

        SkillSpec? activeSpec = null;
        if (__result.HeldSlots != 0 && __result.PressedSlots != 0)
        {
            int idx = BitOperations.TrailingZeroCount((uint)__result.PressedSlots);
            var skills = StageAccess.SkillsArray(self);
            if (idx >= 0 && idx < skills.Length)
            {
                activeSpec = StageAccess.SlotSpec(skills.GetValue(idx)!);
            }
        }
        else if (StageAccess.Charging(self) is { } chargingSlot)
        {
            activeSpec = StageAccess.SlotSpec(chargingSlot);
        }
        else
        {
            int shine = StageAccess.ShineSlot(self);
            var skills = StageAccess.SkillsArray(self);
            if (shine >= 0 && shine < skills.Length)
            {
                activeSpec = StageAccess.SlotSpec(skills.GetValue(shine)!);
            }
        }

        if (activeSpec == null)
        {
            return;
        }

        object? target = null;
        string? targetId = StageAccess.TargetId(self);
        if (targetId != null)
        {
            for (int i = 0; i < ctx.Enemies.Count; i++)
            {
                if (StageAccess.UnitId(ctx.Enemies[i]) == targetId)
                {
                    target = ctx.Enemies[i];
                    break;
                }
            }
        }
        target ??= ctx.Enemies[0];

        Spot smartAim = SmartScoring.ComputeSmartAim(self, activeSpec, target, setup);
        __result = __result with { Aim = smartAim };
    }

    private static void DecideFinalizer()
    {
        SmartScoring.EndDecision();
    }

    private static bool WeightedPrefix(object self, List<int> candidates, object target, CombatSetup setup, ref int __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        __result = SmartScoring.PickBestSkill(self, candidates, target, setup);
        return false;
    }

    private static bool StandSlotPrefix(object self, CombatSetup setup, ref object? __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        var picked = SmartScoring.PickBestStandSlot(self, setup);
        if (picked != null)
        {
            __result = picked;
            return false;
        }
        return true;
    }

    private static void TimedPostfix(object self, SkillSpec spec, object target, CombatSetup setup, ref bool __result)
    {
        if (!__result || !ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }

        if (!ModConfig.Current.UseTalismans && StageAccess.Start(self).Talismans.ContainsKey(spec.Id))
        {
            __result = false;
            return;
        }

        if (spec.Form is SkillForm.Avatar or SkillForm.Domain)
        {
            var ctx = SmartScoring.CurrentContext;
            if (ctx != null && ctx.Enemies.Count == 1)
            {
                int enemyCap = StageAccess.Cap(target);
                double enemyHpPct = enemyCap > 0 ? 100.0 * StageAccess.Vitality(target) / enemyCap : 100.0;
                int selfCap = StageAccess.Cap(self);
                double selfHpPct = selfCap > 0 ? 100.0 * StageAccess.Vitality(self) / selfCap : 100.0;
                if (enemyHpPct < 15.0 && selfHpPct > 55.0)
                {
                    __result = false;
                    return;
                }
            }
        }

        if (spec.Damage <= 0.0 && spec.Shape == SkillShape.Self &&
            !StageAccess.Carries(spec, setup, StageAccess.Healing) &&
            !StageAccess.Carries(spec, setup, StageAccess.Guarding))
        {
            var effects = StageAccess.EffectsList(self);
            foreach (string id in spec.Effects)
            {
                if (!setup.Effects.TryGetValue(id, out var effSpec) || effSpec.GoesToEnemy || effSpec.MaxLayers > 1)
                {
                    continue;
                }
                for (int i = 0; i < effects.Count; i++)
                {
                    var st = effects[i]!;
                    if (StageAccess.EffectSpecOf(st).Id == id && StageAccess.EffectRemaining(st) > 2.5)
                    {
                        __result = false;
                        return;
                    }
                }
            }
        }
    }

    private static bool SavingForPrefix(object self, object slot, object target, CombatSetup setup, bool hurry, ref bool __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }

        var spec = StageAccess.SlotSpec(slot);
        int cost = StageAccess.FocusCost(self, spec);
        int focus = StageAccess.Focus(self);
        var skills = StageAccess.SkillsArray(self);

        for (int i = 0; i < skills.Length; i++)
        {
            var other = skills.GetValue(i)!;
            var otherSpec = StageAccess.SlotSpec(other);
            int otherCost = StageAccess.FocusCost(self, otherSpec);
            if (otherCost <= cost || focus < otherCost || focus - cost >= otherCost)
            {
                continue;
            }
            if (otherSpec.Focus is { Use: FocusUse.Beam }) continue;
            if (StageAccess.SlotExhausted(other)) continue;
            if (StageAccess.SlotCharges(other) <= 0 && StageAccess.SlotCooldown(other) > StageAccess.SlotRecharge(slot) + 1e-9) continue;
            if (!StageAccess.AllowsTargetRealm(otherSpec, target)) continue;

            bool valuable = otherSpec.Damage >= spec.Damage || otherSpec.Form is SkillForm.Domain or SkillForm.Avatar;
            if (!valuable) continue;

            bool reachable = otherSpec.Shape is SkillShape.Field or SkillShape.Self || StageAccess.Reaches(self, target, otherSpec, setup);
            if (reachable)
            {
                __result = true;
                return false;
            }
        }

        __result = false;
        return false;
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
        double impactIn = StageAccess.ThreatImpactIn(dodging);
        var threatSkill = StageAccess.ThreatSkill(dodging);
        if (impactIn < 0.35 || StageAccess.Carries(threatSkill, setup, StageAccess.Controlling))
        {
            dash = true;
        }
    }

    private static bool WantsPillPrefix(object self, CombatSetup setup, ref int? __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        __result = SmartScoring.PickBestPill(self, setup);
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
