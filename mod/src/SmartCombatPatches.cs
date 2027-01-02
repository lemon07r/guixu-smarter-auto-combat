using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
        var shining = AccessTools.Method(brains, "Shining")
            ?? throw new MissingMethodException("Brains.Shining not found");
        harmony.Patch(shining,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(SmartCombatPatches), nameof(ShiningPrefix), generics: new[] { shining.ReturnType })),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(SmartCombatPatches), nameof(ShiningPostfix), generics: new[] { shining.ReturnType })));
        PatchMethod(harmony, AccessTools.Method(brains, "StandSlot"),
            postfix: nameof(StandSlotPostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "Evade"),
            postfix: nameof(EvadePostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "WantsPill"),
            prefix: nameof(WantsPillPrefix),
            postfix: nameof(WantsPillPostfix));
        PatchMethod(harmony, AccessTools.Method(brains, "WantsOut"),
            prefix: nameof(WantsOutPrefix));
        PatchMethod(harmony, AccessTools.Method(brains, "TryPursue"),
            prefix: nameof(TryPursuePrefix));
        PatchMethod(harmony, AccessTools.Method(brains, "RunDown"),
            prefix: nameof(RunDownPrefix));
        PatchMethod(harmony, AccessTools.Method(brains, "MoveIntent"),
            prefix: nameof(MoveIntentPrefix));

        _applied = true;
    }

    public static void ApplyAutoStart(Harmony harmony)
    {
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

            var playerUnit = setup.Units.First(u => u.IsPlayer);
            int playerTeam = playerUnit.Team;
            string playerId = playerUnit.Id;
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
                else if (ModConfig.Current.SmartPetAi && SmartPetAi.IsPlayerBeast(u, playerTeam, playerId))
                {
                    var baseBrain = u.Brain ?? setup.Brain;
                    tunedUnits[i] = u with { Brain = SmartPetAi.TuneForBeast(baseBrain) };
                }
                else if (ModConfig.Current.SmartAllyAi && SmartPetAi.IsAlliedCompanion(u, playerTeam))
                {
                    var baseBrain = u.Brain ?? setup.Brain;
                    tunedUnits[i] = u with { Brain = SmartBrainFactory.TuneForPlayer(baseBrain, beastsOnly) };
                }
                else
                {
                    tunedUnits[i] = u;
                }
            }

            var tunedSummons = setup.Summons;
            if (ModConfig.Current.SmartAllyAi && setup.Summons != null && setup.Summons.TryGetValue(playerId, out var playerSummons) && playerSummons.Count > 0)
            {
                BrainSpec defaultBrain = setup.Brain;
                var nextSummons = new Dictionary<string, IReadOnlyList<UnitStart>>(setup.Summons, StringComparer.Ordinal);
                nextSummons[playerId] = playerSummons
                    .Select(s => s with { Brain = SmartPetAi.TuneForPuppet(s.Brain ?? defaultBrain) })
                    .ToList();
                tunedSummons = nextSummons;
            }
            setup = setup with { Units = tunedUnits, Summons = tunedSummons };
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

    private static bool IsSkillBlocked(object self, SkillSpec spec, CombatSetup setup) =>
        (!ModConfig.Current.UseTalismans && StageAccess.Start(self).Talismans.ContainsKey(spec.Id)) ||
        Economy.Blocks(self, spec, setup);

    // Tiered ("beat") skills: while the tier gate waits for the tier skill, vanilla blocks every other skill even when
    // the tier skill is still cooling down. Let short casts fill that dead time if they finish before it is ready.
    // Also enforces the "use talismans" toggle and economy modes, since every skill candidate passes through Fits.
    private static void FitsPostfix(object self, int index, object target, CombatSetup setup, bool hurry, ref bool __result)
    {
        if (!ModConfig.Current.Enabled)
        {
            return;
        }
        bool isPlayer = StageAccess.IsPlayer(self);
        bool isCompanion = !isPlayer && SmartPetAi.IsRuntimeAlliedCompanion(self, setup);
        if (!isPlayer && !isCompanion)
        {
            return;
        }
        var skills = StageAccess.SkillsArray(self);
        var mine = StageAccess.SlotSpec(skills.GetValue(index)!);
        // Before beat fill, which can turn a vanilla "no" into "yes".
        if (isPlayer && IsSkillBlocked(self, mine, setup))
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
            if (isPlayer && IsSkillBlocked(self, spec, setup))
            {
                gated = true;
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

    // Light-school beams bypass Fits; suppress them cleanly when blocked and clear ShineSlot so HoldsStill doesn't root.
    private static bool ShiningPrefix<T>(object self, CombatSetup setup, ref T __result) where T : struct
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        bool hasBeam = false;
        foreach (var slot in StageAccess.SkillsArray(self))
        {
            if (slot == null)
            {
                continue;
            }
            var spec = StageAccess.SlotSpec(slot);
            if (spec.Focus is not { Use: FocusUse.Beam })
            {
                continue;
            }
            hasBeam = true;
            if (!IsSkillBlocked(self, spec, setup))
            {
                return true;
            }
        }
        if (!hasBeam)
        {
            return true;
        }
        StageAccess.SetShineSlot(self, -1);
        __result = default;
        return false;
    }

    private static void ShiningPostfix<T>(object self, CombatSetup setup, ref T __result) where T : struct
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }
        int idx = GameCompat.FirstSlot(__result);
        var skills = StageAccess.SkillsArray(self);
        if (idx >= 0 && idx < skills.Length && skills.GetValue(idx) is { } slot && IsSkillBlocked(self, StageAccess.SlotSpec(slot), setup))
        {
            StageAccess.SetShineSlot(self, -1);
            __result = default;
        }
    }

    // If vanilla StandSlot picked a blocked skill (e.g. a Mana-costing skill while Mana Economy is active),
    // re-pick the closest positional unblocked skill so movement matches the skills actually available.
    private static void StandSlotPostfix(object self, CombatSetup setup, ref object? __result)
    {
        if (__result == null || !ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }
        if (!IsSkillBlocked(self, StageAccess.SlotSpec(__result), setup))
        {
            return;
        }
        object? best = null;
        bool bestCastable = false;
        double bestDist = double.PositiveInfinity;
        foreach (var slot in StageAccess.SkillsArray(self))
        {
            if (slot == null || StageAccess.IsSpent(self, slot))
            {
                continue;
            }
            var spec = StageAccess.SlotSpec(slot);
            if (IsSkillBlocked(self, spec, setup))
            {
                continue;
            }
            if (StageAccess.StandingDistance(self, spec, setup) is not double dist)
            {
                continue;
            }
            bool castable = StageAccess.Castable(self, slot);
            if (best == null || (castable && !bestCastable) || (castable == bestCastable && dist < bestDist))
            {
                best = slot;
                bestCastable = castable;
                bestDist = dist;
            }
        }
        if (best != null)
        {
            __result = best;
        }
    }

    private static void EvadePostfix(object self, CombatSetup setup, ref Spot? __result, ref bool dash)
    {
        if (!__result.HasValue || dash || !ModConfig.Current.Enabled)
        {
            return;
        }
        bool eligible = StageAccess.IsPlayer(self)
            || (SmartPetAi.EnableDodge && SmartPetAi.IsRuntimePlayerBeast(self, setup))
            || SmartPetAi.IsRuntimeAlliedCompanion(self, setup)
            || SmartPetAi.IsRuntimeAlliedPuppet(self, setup);
        if (!eligible)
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

    // Vanilla pill timing is kept; this only honours the "use pills" toggle and economy modes.
    private static bool WantsPillPrefix(object self, CombatSetup setup, ref int? __result)
    {
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return true;
        }
        if (ModConfig.Current.UsePills && !Economy.ConsumablesActive(self, setup))
        {
            return true;
        }
        __result = null;
        return false;
    }

    private static void WantsPillPostfix(object self, CombatSetup setup, ref int? __result)
    {
        if (!__result.HasValue || !ModConfig.Current.Enabled || !StageAccess.IsPlayer(self) || !Economy.ManaActive(self, setup))
        {
            return;
        }
        var pills = StageAccess.Start(self).Pills;
        int idx = __result.Value;
        if (idx >= 0 && idx < pills.Count && pills[idx].Restore <= 0 && pills[idx].FocusRestore > 0)
        {
            __result = null;
        }
    }

    private static bool WantsOutPrefix(object self, IEnumerable units, CombatSetup setup, ref bool __result)
    {
        if (!ModConfig.Current.Enabled)
        {
            return true;
        }
        if (StageAccess.IsPlayer(self))
        {
            if (!ModConfig.Current.AllowAutoFlee)
            {
                __result = false;
                return false;
            }
            return true;
        }
        if (SmartPetAi.SuppressWantsOutWhenPlayerAlive && SmartPetAi.LowHpKitePct > 0.0 && SmartPetAi.IsRuntimePlayerBeast(self, setup))
        {
            var list = units as IReadOnlyList<object> ?? units.Cast<object>().ToList();
            if (SmartPetAi.ShouldKiteDefensively(self, list, setup, out bool playerAlive) && playerAlive)
            {
                __result = false;
                return false;
            }
        }
        return true;
    }

    private static bool TryPursuePrefix(object self, object target, IEnumerable units, CombatSetup setup, ref CombatCommand? __result)
    {
        if (!ModConfig.Current.Enabled || !SmartPetAi.IsRuntimePlayerBeast(self, setup)) return true;
        var list = units as IReadOnlyList<object> ?? units.Cast<object>().ToList();
        if (SmartPetAi.ShouldKiteDefensively(self, list, setup, out _))
        {
            __result = null;
            return false;
        }
        return true;
    }

    private static bool RunDownPrefix(object self, object target, IEnumerable units, CombatSetup setup, ref Spot? __result)
    {
        if (!ModConfig.Current.Enabled || !SmartPetAi.IsRuntimePlayerBeast(self, setup)) return true;
        var list = units as IReadOnlyList<object> ?? units.Cast<object>().ToList();
        if (SmartPetAi.ShouldKiteDefensively(self, list, setup, out _))
        {
            __result = null;
            return false;
        }
        return true;
    }

    private static void MoveIntentPrefix(object self, IEnumerable units, CombatSetup setup, ref CompanionOrder? order)
    {
        if (!ModConfig.Current.Enabled || order != null || !SmartPetAi.IsRuntimePlayerBeast(self, setup)) return;
        var list = units as IReadOnlyList<object> ?? units.Cast<object>().ToList();
        if (SmartPetAi.ShouldKiteDefensively(self, list, setup, out bool playerAlive) && playerAlive)
        {
            order = CompanionOrder.Back;
        }
    }
}
