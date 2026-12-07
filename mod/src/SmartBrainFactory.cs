using Guixu.Stage.Combat;

namespace SmarterAutoCombat;

internal static class SmartBrainFactory
{
    // beastsOnly: every foe has a non-human body. Frequent repositioning against beasts walks into
    // their melee lunges, so keep vanilla goal repick timing there and only quicken it against humans.
    public static BrainSpec TuneForPlayer(BrainSpec baseBrain, bool beastsOnly = false)
    {
        if (baseBrain.Style == BrainStyle.Script)
        {
            return baseBrain;
        }

        return baseBrain with
        {
            OpenMin = 0.0,
            OpenMax = 0.0,
            RepickMin = beastsOnly ? baseBrain.RepickMin : 0.35,
            RepickMax = beastsOnly ? baseBrain.RepickMax : 0.5,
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
            }
        };
    }
}
