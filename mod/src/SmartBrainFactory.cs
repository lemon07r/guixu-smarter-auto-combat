using System.Linq;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;

namespace SmarterAutoCombat;

internal static class SmartBrainFactory
{
    public static BrainSpec TuneForPlayer(BrainSpec baseBrain, UnitStart unit, CombatSetup setup)
    {
        var tuned = TuneForPlayer(baseBrain);
        return FreeAttacksAreRanged(unit, setup) ? tuned with { KeepRange = true } : tuned;
    }

    // Kits whose free attacks are all ranged shoot from range: +7 to +35 margin for 20 of 26 school kits, and a loss for every melee kit.
    // Light orbs are the exception. They are slow, grow while held and turn onto the target, so they land better up close.
    private static bool FreeAttacksAreRanged(UnitStart unit, CombatSetup setup)
    {
        var free = unit.Spec.Skills
            .Select(id => setup.Skills.TryGetValue(id, out var skill) ? skill : null)
            .Where(skill => skill is { Travel: null } && skill.Cost.Values.Sum() <= 0.0 && skill.CooldownSeconds <= 2.0)
            .ToList();
        return free.Count > 0 && free.All(skill => skill!.Shape is SkillShape.Projectile or SkillShape.Line or SkillShape.Ground
            && !(skill.Focus != null && skill.Projectile is { Homing: > 0.0 }));
    }

    public static BrainSpec TuneForPlayer(BrainSpec baseBrain)
    {
        if (baseBrain.Style == BrainStyle.Script)
        {
            return baseBrain;
        }

        return baseBrain with
        {
            OpenMin = 0.0,
            OpenMax = 0.0,
            // 2.3.0: this, RunningBite, Dodge and GuardAtPct together measured +4.7 score on 4,480 holdout fights.
            // Quicker repositioning also helps against beasts now; 0.1-0.2 was no better once pets are counted.
            RepickMin = 0.2,
            RepickMax = 0.35,
            // Keep closing on a target that backs away.
            RunningBite = true,
            // Stand closer to full reach instead of stopping short of it.
            NearMax = 1.0,
            // Free attacks may compete with Mana skills instead of only filling in when none is affordable.
            KeepCasting = false,
            // Shorter target lead: vanilla's 0.3-0.6s over-leads strafing targets and misses more.
            // 0.20-0.30 measured +1.0 score over 0.25-0.40 (25k paired fights); keep > 0 so dash landing spots are still read.
            LeadMin = 0.2,
            LeadMax = 0.3,
            Charge = (baseBrain.Charge ?? new ChargePlay()) with
            {
                Calm = new TierOdds(0.0, 15.0, 85.0),
                Close = new TierOdds(0.0, 20.0, 80.0),
                Hurt = new TierOdds(0.0, 25.0, 75.0),
                LetGoWhenHurt = false
            },
            // Let a combo payoff wait a moment for its setup.
            Combo = baseBrain.Combo is not { } combo ? null : combo with { HoldSeconds = 1.0 },
            Beam = (baseBrain.Beam ?? new BeamPlay()) with
            {
                HoldMin = 3.0,
                HoldMax = 4.5,
                RestMin = 0.15,
                RestMax = 0.30,
                LitScale = 1.8,
                ReachSlack = 1.15,
                PayoffTier = 1
            },
            Beat = (baseBrain.Beat ?? new BeatPlay()) with
            {
                OnBeatPct = 100.0,
                HurrySeconds = 0.8
            },
            // Null means the game turned it off for this fighter.
            Dodge = baseBrain.Dodge is not { } dodge ? null : dodge with
            {
                DodgePct = 100.0,
                ReactMin = 0.05,
                ReactMax = 0.15,
                BigShotPct = 4.0,
                WindupDelay = 0.05
            },
            Timing = baseBrain.Timing is not { } timing ? null : timing with { GuardAtPct = 100.0 }
        };
    }
}
