using System;
using System.Collections.Generic;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;

namespace SmarterAutoCombat;

internal static class SmartPetAi
{
    // Empirical tuning parameters (swept & validated in PetBench).
    public static bool EnableDodge { get; set; } = true;
    public static double DodgePct { get; set; } = 80.0;
    public static double ReactMin { get; set; } = 0.12;
    public static double ReactMax { get; set; } = 0.22;
    public static double DashAtPct { get; set; } = 15.0;
    public static double BigShotPct { get; set; } = 10.0;

    public static bool EnableEscape { get; set; } = false;
    public static double SlipPct { get; set; } = 60.0;

    public static bool EnableLeadAndOpen { get; set; } = true;
    public static bool DisablePlantToCast { get; set; } = true;
    public static bool EnableTargeting { get; set; } = true;

    // Empirically tested & disabled by default: BackPost kiting & WantsOut suppression caused foes to focus-fire the player.
    public static double LowHpKitePct { get; set; } = 0.0;
    public static bool SuppressWantsOutWhenPlayerAlive { get; set; } = false;
    public static bool UnderleveledRangedDiscipline { get; set; } = false;

    public static bool IsPlayerBeast(UnitStart u, int playerTeam, string playerId) =>
        !u.IsPlayer
        && u.Team == playerTeam
        && u.Spec.Actor == UnitActor.Static
        && !string.IsNullOrEmpty(u.OwnerId)
        && string.Equals(u.OwnerId, playerId, StringComparison.Ordinal);

    public static bool IsAlliedCompanion(UnitStart u, int playerTeam) =>
        !u.IsPlayer
        && u.Team == playerTeam
        && u.Spec.Actor == UnitActor.Sprite
        && u.Principal
        && string.IsNullOrEmpty(u.OwnerId);

    public static bool IsRuntimePlayerBeast(object unit, CombatSetup setup)
    {
        if (!ModConfig.Current.SmartPetAi) return false;
        if (StageAccess.IsPlayer(unit)) return false;
        UnitStart start = StageAccess.Start(unit);
        if (start.Spec.Actor != UnitActor.Static || string.IsNullOrEmpty(start.OwnerId)) return false;
        var (playerTeam, playerId) = FindPlayerIdentity(setup);
        return !string.IsNullOrEmpty(playerId)
            && start.Team == playerTeam
            && string.Equals(start.OwnerId, playerId, StringComparison.Ordinal);
    }

    public static bool IsRuntimeAlliedCompanion(object unit, CombatSetup setup)
    {
        if (!ModConfig.Current.SmartAllyAi) return false;
        if (StageAccess.IsPlayer(unit)) return false;
        UnitStart start = StageAccess.Start(unit);
        if (start.Spec.Actor != UnitActor.Sprite || !start.Principal) return false;
        if (StageAccess.Master(unit) != null) return false;
        var (playerTeam, playerId) = FindPlayerIdentity(setup);
        return !string.IsNullOrEmpty(playerId) && start.Team == playerTeam;
    }

    public static bool IsRuntimeAlliedPuppet(object unit, CombatSetup setup)
    {
        if (!ModConfig.Current.SmartAllyAi) return false;
        if (StageAccess.IsPlayer(unit)) return false;
        object? master = StageAccess.Master(unit);
        return master != null && StageAccess.IsPlayer(master);
    }

    private static (int Team, string PlayerId) FindPlayerIdentity(CombatSetup setup)
    {
        for (int i = 0; i < setup.Units.Count; i++)
        {
            if (setup.Units[i].IsPlayer)
            {
                return (setup.Units[i].Team, setup.Units[i].Id);
            }
        }
        return (0, string.Empty);
    }

    public static BrainSpec TuneForBeast(BrainSpec baseBrain)
    {
        if (baseBrain.Style == BrainStyle.Script) return baseBrain;

        BrainSpec tuned = baseBrain;

        if (EnableLeadAndOpen)
        {
            tuned = tuned with
            {
                OpenMin = 0.0,
                OpenMax = 0.0,
                LeadMin = 0.2,
                LeadMax = 0.3
            };
        }

        if (DisablePlantToCast)
        {
            tuned = tuned with { PlantToCast = false };
        }

        if (EnableDodge)
        {
            DodgePlay baseDodge = tuned.Dodge ?? new DodgePlay();
            tuned = tuned with
            {
                Dodge = baseDodge with
                {
                    DodgePct = Math.Max(baseDodge.DodgePct, DodgePct),
                    ReactMin = Math.Min(baseDodge.ReactMin > 0 ? baseDodge.ReactMin : ReactMin, ReactMin),
                    ReactMax = Math.Min(baseDodge.ReactMax > 0 ? baseDodge.ReactMax : ReactMax, ReactMax),
                    DashAtPct = Math.Min(baseDodge.DashAtPct > 0 ? baseDodge.DashAtPct : DashAtPct, DashAtPct),
                    BigShotPct = Math.Max(baseDodge.BigShotPct, (int)BigShotPct)
                }
            };
        }

        if (EnableEscape)
        {
            EscapePlay baseEsc = tuned.Escape ?? new EscapePlay();
            tuned = tuned with
            {
                Escape = baseEsc with
                {
                    SlipPct = Math.Max(baseEsc.SlipPct, (int)SlipPct)
                }
            };
        }

        if (EnableTargeting && tuned.Targeting == null)
        {
            tuned = tuned with
            {
                Targeting = new TargetingPlay
                {
                    FinishAtPct = 25.0,
                    GrudgeSeconds = 3.0,
                    SpreadAt = 0
                }
            };
        }

        return tuned;
    }

    public static BrainSpec TuneForPuppet(BrainSpec baseBrain)
    {
        if (baseBrain.Style == BrainStyle.Script) return baseBrain;
        return baseBrain with
        {
            OpenMin = 0.0,
            OpenMax = 0.0,
            LeadMin = 0.2,
            LeadMax = 0.3
        };
    }

    public static bool ShouldKiteDefensively(object self, IReadOnlyList<object> units, CombatSetup setup, out bool playerAlive)
    {
        playerAlive = false;
        for (int i = 0; i < units.Count; i++)
        {
            object u = units[i];
            if (StageAccess.IsPlayer(u) && StageAccess.InPlay(u) && StageAccess.Vitality(u) > 0)
            {
                playerAlive = true;
                break;
            }
        }

        int cap = Math.Max(1, StageAccess.Cap(self));
        double hpPct = StageAccess.Vitality(self) * 100.0 / cap;
        if (LowHpKitePct > 0.0 && playerAlive && hpPct <= LowHpKitePct)
        {
            return true;
        }

        if (UnderleveledRangedDiscipline)
        {
            UnitStart selfStart = StageAccess.Start(self);
            int maxEnemyRank = 0;
            for (int i = 0; i < setup.Units.Count; i++)
            {
                if (setup.Units[i].Team != selfStart.Team)
                {
                    maxEnemyRank = Math.Max(maxEnemyRank, setup.Units[i].RealmRank);
                }
            }
            if (selfStart.RealmRank < maxEnemyRank)
            {
                return true;
            }
        }

        return false;
    }
}
