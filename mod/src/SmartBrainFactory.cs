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
            NearMin = 0.55,
            NearMax = 0.78,
            CrossPct = 20.0,
            RingStep = 1.5,
            DashFirstMin = 3.0,
            DashFirstMax = 5.0,
            DashEveryMin = 4.0,
            DashEveryMax = 7.0,
            DashWithMin = 1.0,
            DashWithMax = 1.8,
            SpareCasts = 2,
            // Shorter target lead: vanilla's 0.3-0.6s over-leads strafing targets and misses more.
            LeadMin = 0.25,
            LeadMax = 0.4,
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
            },
            Avatar = (baseBrain.Avatar ?? new AvatarPlay()) with
            {
                AfterSeconds = 1.5,
                FoePct = 55.0,
                SelfPct = 50.0,
                Openings = true
            },
            Timing = (baseBrain.Timing ?? new TimingPlay()) with
            {
                HurtSeconds = 1.0,
                OnWindup = true,
                GuardAtPct = 65.0,
                HealAtPct = 60.0,
                InterruptBoost = 4.0
            },
            Combo = (baseBrain.Combo ?? new ComboPlay()) with
            {
                SetupBoost = 3.5,
                PayoffScale = 0.4,
                HoldSeconds = 0.0,
                PrimeLayers = 2,
                BorrowBoost = 3.5
            },
            Dodge = (baseBrain.Dodge ?? new DodgePlay()) with
            {
                DodgePct = 85.0,
                ReactMin = 0.05,
                ReactMax = 0.12,
                BigShotPct = 6.0,
                DashAtPct = 15.0,
                OnWindup = true,
                WindupDelay = 0.08
            },
            Targeting = (baseBrain.Targeting ?? new TargetingPlay()) with
            {
                FinishAtPct = 30.0,
                GrudgeSeconds = 2.0,
                SpreadAt = 0
            },
            Escape = (baseBrain.Escape ?? new EscapePlay()) with
            {
                SlipPct = 70.0,
                CloseGap = 65.0,
                PressSeconds = 0.35,
                ReactMin = 0.08,
                ReactMax = 0.16,
                RestMin = 5.0,
                RestMax = 7.5,
                MaxPerFight = 3
            }
        };
    }
}
