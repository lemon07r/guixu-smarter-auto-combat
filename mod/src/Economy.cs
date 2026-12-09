using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;

namespace SmarterAutoCombat;

// Opt-in resource saving for easy fights. Pills and talismans leave the bag, HP/Focus carry over after real fights,
// and some arts cost lifespan/blood/soul/cultivation. While active the player's AI skips those; once HP falls to the
// lift line it is lifted for the rest of the fight and the normal AI (pills included) takes over.
internal static class Economy
{
    public const string Off = "off";
    public const string Trash = "trash";
    public const string Always = "always";

    // Strength ratio (see StrengthRatio) at or below this counts as easy. Calibrated so weak builds keep their talismans
    // in fights that would otherwise cost them a wound; never easy with a higher-realm foe.
    private const double TrashStrengthRatio = 0.3;

    // The easy-fight verdict is cached per fight; the mode is read on every call so panel changes apply mid-fight.
    private sealed class FightState
    {
        public bool? Trash;
        public bool Lifted;
    }

    private static readonly ConditionalWeakTable<CombatSetup, FightState> States = new();

    public static string Normalize(string? mode) => mode?.Trim().ToLowerInvariant() switch
    {
        Trash => Trash,
        Always => Always,
        _ => Off
    };

    // self must be the player's UnitState.
    public static bool Active(object self, CombatSetup setup)
    {
        var cfg = ModConfig.Current;
        string mode = Normalize(cfg.EconomyMode);
        if (mode == Off)
        {
            return false;
        }
        var state = States.GetOrCreateValue(setup);
        if (state.Lifted)
        {
            return false;
        }
        if (mode == Trash && !(state.Trash ??= IsTrash(setup)))
        {
            return false;
        }
        int cap = StageAccess.Cap(self);
        if (cap > 0 && 100.0 * StageAccess.Vitality(self) / cap <= cfg.EconomyLiftHpPct)
        {
            state.Lifted = true;
            return false;
        }
        return true;
    }

    public static bool IsTrash(CombatSetup setup) => StrengthRatio(setup) <= TrashStrengthRatio;

    // Lanchester-style strength: (sum of foe HP) x (sum of foe power) over the player's HP x power, so a group counts
    // for far more than its members one by one. +inf if any foe is from a higher major realm or there is no player.
    public static double StrengthRatio(CombatSetup setup)
    {
        UnitStart? player = null;
        foreach (var u in setup.Units)
        {
            if (u.IsPlayer)
            {
                player = u;
                break;
            }
        }
        if (player == null)
        {
            return double.PositiveInfinity;
        }
        double foeHp = 0.0, foePower = 0.0;
        foreach (var u in setup.Units)
        {
            if (u.Team == player.Team)
            {
                continue;
            }
            if (u.RealmRank > player.RealmRank)
            {
                return double.PositiveInfinity;
            }
            foeHp += Hp(u);
            foePower += Power(u);
        }
        // Foe puppets join mid-fight from setup.Summons, at most SummonCapPerTeam alive per team. Which ones show up
        // depends on the fight, so take the strongest possible lineup: the top `cap` HP and power per foe team.
        var summonHp = new Dictionary<int, List<double>>();
        var summonPower = new Dictionary<int, List<double>>();
        foreach (var kit in setup.Summons.Values)
        {
            foreach (var u in kit)
            {
                if (u.Team == player.Team)
                {
                    continue;
                }
                if (u.RealmRank > player.RealmRank)
                {
                    return double.PositiveInfinity;
                }
                (summonHp.TryGetValue(u.Team, out var hp) ? hp : summonHp[u.Team] = new List<double>()).Add(Hp(u));
                (summonPower.TryGetValue(u.Team, out var pw) ? pw : summonPower[u.Team] = new List<double>()).Add(Power(u));
            }
        }
        int cap = Math.Max(0, setup.SummonCapPerTeam);
        foreach (var hp in summonHp.Values)
        {
            foeHp += hp.OrderByDescending(v => v).Take(cap).Sum();
        }
        foreach (var pw in summonPower.Values)
        {
            foePower += pw.OrderByDescending(v => v).Take(cap).Sum();
        }
        double mine = Hp(player) * Power(player);
        return foeHp > 0.0 && mine > 0.0 ? foeHp * foePower / mine : double.PositiveInfinity;
    }

    private static double Hp(UnitStart u) => Math.Max(0, u.StartingVitality > 0 ? Math.Min(u.StartingVitality, u.VitalityCap) : u.VitalityCap);

    private static double Power(UnitStart u) => Math.Max(u.Attack, u.SpellPower) * Math.Max(0.0, u.DamageScale);

    // Skills the economy keeps the player from choosing while active.
    public static bool Blocks(object self, SkillSpec spec) =>
        StageAccess.Start(self).Talismans.ContainsKey(spec.Id) || spec.ExtraCost is { Source: CostSource.Self };
}
