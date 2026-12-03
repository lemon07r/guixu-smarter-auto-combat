using System;
using System.Collections;
using System.Collections.Generic;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;

namespace SmarterAutoCombat;

internal static class SmartScoring
{
    internal sealed class DecisionContext
    {
        public object Self = null!;
        public List<object> Enemies = new();
        public CombatSetup Setup = null!;
    }

    [ThreadStatic]
    private static DecisionContext? _ctx;

    public static void BeginDecision(object self, IEnumerable units, CombatSetup setup)
    {
        var ctx = _ctx ??= new DecisionContext();
        ctx.Self = self;
        ctx.Setup = setup;
        ctx.Enemies.Clear();
        foreach (var u in units)
        {
            if (u != null && StageAccess.Targetable(self, u))
            {
                ctx.Enemies.Add(u);
            }
        }
    }

    public static void EndDecision()
    {
        if (_ctx != null)
        {
            _ctx.Enemies.Clear();
            _ctx.Self = null!;
            _ctx.Setup = null!;
        }
    }

    public static DecisionContext? CurrentContext => _ctx;

    public static int PickBestSkill(object self, List<int> candidates, object target, CombatSetup setup)
    {
        if (candidates.Count <= 1)
        {
            return candidates[0];
        }

        var skills = StageAccess.SkillsArray(self);
        var enemies = (_ctx != null && ReferenceEquals(_ctx.Self, self)) ? _ctx.Enemies : null;

        int cap = StageAccess.Cap(self);
        double hpPct = cap > 0 ? 100.0 * StageAccess.Vitality(self) / cap : 100.0;
        double sinceStruck = StageAccess.SinceStruck(self);
        int focus = StageAccess.Focus(self);
        int focusCap = StageAccess.FocusCap(self);
        double focusRatio = focusCap > 0 ? (double)focus / focusCap : 1.0;

        int targetCap = StageAccess.Cap(target);
        double targetHpPct = targetCap > 0 ? 100.0 * (StageAccess.Vitality(target) + StageAccess.ShieldTotal(target)) / targetCap : 100.0;
        int enemyCount = enemies?.Count ?? 1;
        bool seriousFight = enemyCount >= 2 || targetHpPct > 35.0 || hpPct < 75.0;
        bool lowOverkillSingle = enemyCount == 1 && targetHpPct < 18.0 && hpPct > 60.0;

        int bestSlot = candidates[0];
        double bestScore = double.NegativeInfinity;

        for (int i = 0; i < candidates.Count; i++)
        {
            int idx = candidates[i];
            var slot = skills.GetValue(idx)!;
            var spec = StageAccess.SlotSpec(slot);

            double score = ScoreCandidate(
                self, slot, spec, target, setup, enemies,
                hpPct, sinceStruck, focusRatio, seriousFight, lowOverkillSingle);

            if (score > bestScore)
            {
                bestScore = score;
                bestSlot = idx;
            }
        }

        return bestSlot;
    }

    private static double ScoreCandidate(
        object self,
        object slot,
        SkillSpec spec,
        object target,
        CombatSetup setup,
        List<object>? enemies,
        double hpPct,
        double sinceStruck,
        double focusRatio,
        bool seriousFight,
        bool lowOverkillSingle)
    {
        bool isHeal = StageAccess.Carries(spec, setup, StageAccess.Healing);
        bool isGuard = StageAccess.Carries(spec, setup, StageAccess.Guarding);
        bool isControl = StageAccess.Carries(spec, setup, StageAccess.Controlling);
        bool isDomain = spec.Form == SkillForm.Domain;
        bool isAvatar = spec.Form == SkillForm.Avatar;
        bool isTalisman = StageAccess.Start(self).Talismans.ContainsKey(spec.Id);
        bool isPureSelfBuff = spec.Damage <= 0.0 && spec.Shape == SkillShape.Self && !isHeal && !isGuard;

        if (isHeal && spec.Damage <= 0.0 && hpPct <= 60.0)
        {
            return 5000.0 + (65.0 - hpPct) * 120.0;
        }

        if (isGuard && spec.Damage <= 0.0 && (hpPct <= 55.0 || (hpPct <= 85.0 && sinceStruck <= 0.6)))
        {
            return 3500.0 + Math.Max(0.0, 70.0 - hpPct) * 60.0;
        }

        if (isControl && StageAccess.Opening(target))
        {
            return 4000.0 + Math.Max(0.0, spec.Damage) * 500.0;
        }

        if (isDomain)
        {
            bool multiOrBoss = (enemies?.Count ?? 1) >= 2 || StageAccess.Cap(target) > StageAccess.Cap(self) * 1.4;
            return multiOrBoss ? 4500.0 : (seriousFight ? 2200.0 : 10.0);
        }

        if (isPureSelfBuff)
        {
            return 1200.0;
        }

        double spellPower = StageAccess.PowerFor(self, true);
        double bodyPower = StageAccess.PowerFor(self, false);
        double power = spec.AttackStat.HasValue
            ? StageAccess.PowerFor(self, spec.AttackStat.Value == AttackStat.Spell)
            : Math.Max(spellPower, bodyPower);
        power = Math.Max(1.0, power);

        double dmgScale = StageAccess.NextDamagePct(slot) / 100.0;
        double multiHit = 1.0;
        if (spec.Projectile is { Count: > 1 } proj)
        {
            multiHit *= Math.Min(3.0, 1.0 + 0.55 * (proj.Count - 1));
        }
        if (spec.Flurry is { Count: > 1 } flurry)
        {
            multiHit *= Math.Min(2.5, 1.0 + 0.45 * (flurry.Count - 1));
        }
        if (spec.Salvo is { Beats.Count: > 1 } salvo)
        {
            multiHit *= Math.Min(2.5, 1.0 + 0.45 * (salvo.Beats.Count - 1));
        }
        if (spec.Charge is { } charge)
        {
            multiHit *= 1.0 + 0.45 * Math.Max(1, charge.Cap);
        }

        if (spec.Damage <= 0.0)
        {
            // Non-damaging utility/debuff skill: only cast when combo-boosted or as low-priority fallback
            double nonDmgCombo = StageAccess.ComboScale(self, spec, target, setup);
            return (nonDmgCombo > 1.0 ? 800.0 * nonDmgCombo : 50.0) * (isControl ? 1.5 : 1.0);
        }

        double baseDmg = spec.Damage;
        double expectedDmg = baseDmg * power * dmgScale * multiHit;

        int hitCount = EstimateHitCount(self, spec, target, enemies, setup);
        double aoeFactor = 1.0 + 0.85 * Math.Max(0, hitCount - 1);

        double comboScale = StageAccess.ComboScale(self, spec, target, setup);
        double payoffBonus = IsPrimedPayoff(spec, target, setup) ? 1.65 : 1.0;
        double freshDebuffBonus = HasFreshEnemyDebuff(spec, target, setup) ? 1.35 : 1.0;

        double cdSec = spec.CooldownIn(setup.TurnSeconds);
        double effCd = Math.Max(0.6, cdSec);
        double dps = expectedDmg / effCd;
        double burstAndDps = expectedDmg * 0.65 + dps * 1.25;

        double formFactor = 1.0;
        if (isAvatar)
        {
            formFactor = lowOverkillSingle ? 0.05 : (seriousFight ? 1.6 : 0.7);
        }
        else if (isTalisman && lowOverkillSingle)
        {
            formFactor = 0.1;
        }

        int focusCost = StageAccess.FocusCost(self, spec);
        double manaFactor = 1.0;
        if (focusRatio < 0.35 && focusCost > 0)
        {
            manaFactor = Math.Min(1.5, 25.0 / (focusCost + 10.0));
        }

        double offStat = StageAccess.Boost(self, spec, target, setup);
        if (spec.Damage > 0.0 && spec.AttackStat.HasValue)
        {
            double used = StageAccess.PowerFor(self, spec.AttackStat.Value == AttackStat.Spell);
            double other = StageAccess.PowerFor(self, spec.AttackStat.Value != AttackStat.Spell);
            if (other >= used * 2.0)
            {
                offStat *= 0.2;
            }
        }

        return burstAndDps * aoeFactor * comboScale * payoffBonus * freshDebuffBonus * formFactor * manaFactor * offStat;
    }

    private static bool HasFreshEnemyDebuff(SkillSpec spec, object target, CombatSetup setup)
    {
        foreach (string id in spec.Effects)
        {
            if (setup.Effects.TryGetValue(id, out var eff) && eff.GoesToEnemy && !eff.IsInstant && !StageAccess.HasStatus(target, id))
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsPrimedPayoff(SkillSpec spec, object target, CombatSetup setup)
    {
        foreach (string id in spec.Effects)
        {
            if (!setup.Effects.TryGetValue(id, out var eff) || eff.Consumes == null)
            {
                continue;
            }
            bool isPayoff = eff.Kind is EffectKind.Detonate or EffectKind.Reap or EffectKind.Conduct
                or EffectKind.Fuel or EffectKind.Purge or EffectKind.Melt or EffectKind.Quench or EffectKind.Encase;
            if (isPayoff && StageAccess.HasStatus(target, eff.Consumes))
            {
                int req = Math.Max(1, eff.Layers);
                if (StageAccess.StacksOf(target, eff.Consumes) >= req)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static int EstimateHitCount(object self, SkillSpec spec, object target, List<object>? enemies, CombatSetup setup)
    {
        if (enemies == null || enemies.Count <= 1)
        {
            return 1;
        }

        bool isAoe = spec.Shape is SkillShape.Ground or SkillShape.Field or SkillShape.Line
            || (spec.Shape == SkillShape.Self && spec.Damage > 0.0)
            || (spec.Shape == SkillShape.Projectile && (spec.Splash > 0.0 || spec.Projectile is { Pierce: > 0 }));
        if (!isAoe)
        {
            return 1;
        }

        Spot selfPos = StageAccess.Position(self);
        Spot targetPos = StageAccess.Position(target);
        int hits = 0;

        if (spec.Shape == SkillShape.Field)
        {
            double r = spec.Width > 0.0 ? spec.Width : spec.Range;
            foreach (var e in enemies)
            {
                if (StageAccess.MayHit(spec, e) && (r <= 0.0 || selfPos.DistanceTo(StageAccess.Position(e)) <= r + StageAccess.Radius(e)))
                {
                    hits++;
                }
            }
            return Math.Max(1, hits);
        }

        if (spec.Shape == SkillShape.Self)
        {
            double r = Math.Max(spec.Width, spec.Range);
            foreach (var e in enemies)
            {
                if (StageAccess.MayHit(spec, e) && selfPos.DistanceTo(StageAccess.Position(e)) <= r + StageAccess.Radius(e))
                {
                    hits++;
                }
            }
            return Math.Max(1, hits);
        }

        if (spec.Shape == SkillShape.Ground || (spec.Shape == SkillShape.Projectile && spec.Splash > 0.0))
        {
            double r = Math.Max(spec.Width, spec.Splash);
            foreach (var e in enemies)
            {
                if (StageAccess.MayHit(spec, e) && targetPos.DistanceTo(StageAccess.Position(e)) <= r + StageAccess.Radius(e))
                {
                    hits++;
                }
            }
            return Math.Max(1, hits);
        }

        // Line or piercing projectile along self->target
        Spot dir = Norm(targetPos - selfPos, new Spot(StageAccess.Facing(self), 0.0));
        double range = Math.Max(spec.Range, 100.0);
        double hw = Math.Max(24.0, spec.Width * 0.5);
        foreach (var e in enemies)
        {
            if (!StageAccess.MayHit(spec, e)) continue;
            Spot d = StageAccess.Position(e) - selfPos;
            double along = Dot(d, dir);
            if (along >= 0.0 && along <= range + StageAccess.Radius(e) && Math.Abs(Cross(dir, d)) <= hw + StageAccess.Radius(e))
            {
                hits++;
            }
        }
        return Math.Max(1, hits);
    }

    public static Spot ComputeSmartAim(object self, SkillSpec spec, object target, CombatSetup setup)
    {
        Spot selfPos = StageAccess.Position(self);
        var enemies = (_ctx != null && ReferenceEquals(_ctx.Self, self)) ? _ctx.Enemies : null;

        Spot primaryPred = StageAccess.Position(target);
        if (enemies == null || enemies.Count < 2 || spec.Aim != SkillAim.Cursor)
        {
            return primaryPred;
        }

        if (spec.Shape == SkillShape.Ground || (spec.Shape == SkillShape.Projectile && spec.Splash > 0.0))
        {
            double r = Math.Max(spec.Width, spec.Splash);
            if (r > 1.0)
            {
                var preds = new List<(object Enemy, Spot Pos, double Rad)>(enemies.Count);
                foreach (var e in enemies)
                {
                    if (StageAccess.MayHit(spec, e))
                    {
                        preds.Add((e, PredictSpot(selfPos, spec, e, setup), StageAccess.Radius(e)));
                    }
                }

                var candidates = new List<Spot>(preds.Count * 2);
                foreach (var p in preds)
                {
                    candidates.Add(p.Pos);
                }
                for (int i = 0; i < preds.Count; i++)
                {
                    for (int j = i + 1; j < preds.Count; j++)
                    {
                        if (preds[i].Pos.DistanceTo(preds[j].Pos) <= 2.0 * r + preds[i].Rad + preds[j].Rad)
                        {
                            candidates.Add((preds[i].Pos + preds[j].Pos) * 0.5);
                        }
                    }
                }

                Spot best = primaryPred;
                int bestCount = -1;
                bool bestHasPrimary = false;
                double bestDistSum = double.PositiveInfinity;

                foreach (var c in candidates)
                {
                    if (selfPos.DistanceTo(c) > spec.Range + 20.0) continue;
                    if (spec.Shape == SkillShape.Projectile && StageAccess.ScreenedAt(self, selfPos, target, spec)) continue;

                    int count = 0;
                    bool hasPrimary = false;
                    double distSum = 0.0;
                    foreach (var p in preds)
                    {
                        double d = c.DistanceTo(p.Pos);
                        if (d <= r + p.Rad)
                        {
                            count++;
                            distSum += d;
                            if (ReferenceEquals(p.Enemy, target)) hasPrimary = true;
                        }
                    }

                    if (count > bestCount ||
                        (count == bestCount && hasPrimary && !bestHasPrimary) ||
                        (count == bestCount && hasPrimary == bestHasPrimary && distSum < bestDistSum))
                    {
                        bestCount = count;
                        bestHasPrimary = hasPrimary;
                        bestDistSum = distSum;
                        best = c;
                    }
                }

                if (bestCount >= 2)
                {
                    return best;
                }
            }
        }
        else if (spec.Shape == SkillShape.Line || (spec.Shape == SkillShape.Projectile && spec.Projectile is { Pierce: > 0 }))
        {
            double hw = Math.Max(20.0, spec.Width * 0.5);
            double range = Math.Max(spec.Range, 100.0);
            var preds = new List<(object Enemy, Spot Pos, double Rad)>(enemies.Count);
            foreach (var e in enemies)
            {
                if (StageAccess.MayHit(spec, e))
                {
                    preds.Add((e, PredictSpot(selfPos, spec, e, setup), StageAccess.Radius(e)));
                }
            }

            Spot best = primaryPred;
            int bestCount = -1;
            bool bestHasPrimary = false;

            foreach (var cand in preds)
            {
                Spot diff = cand.Pos - selfPos;
                if (diff.Length < 1e-6 || diff.Length > range + cand.Rad) continue;
                if (spec.Shape == SkillShape.Projectile && StageAccess.ScreenedAt(self, selfPos, cand.Enemy, spec)) continue;

                Spot dir = Norm(diff, default);
                int count = 0;
                bool hasPrimary = false;
                foreach (var p in preds)
                {
                    Spot pd = p.Pos - selfPos;
                    double along = Dot(pd, dir);
                    if (along >= 0.0 && along <= range + p.Rad && Math.Abs(Cross(dir, pd)) <= hw + p.Rad)
                    {
                        count++;
                        if (ReferenceEquals(p.Enemy, target)) hasPrimary = true;
                    }
                }

                if (count > bestCount || (count == bestCount && hasPrimary && !bestHasPrimary))
                {
                    bestCount = count;
                    bestHasPrimary = hasPrimary;
                    best = cand.Pos;
                }
            }

            if (bestCount >= 2)
            {
                return best;
            }
        }

        return primaryPred;
    }

    private static Spot Norm(Spot v, Spot fallback)
    {
        double len = v.Length;
        return len > 1e-9 ? v * (1.0 / len) : fallback;
    }

    private static double Dot(Spot a, Spot b) => a.X * b.X + a.Z * b.Z;

    private static double Cross(Spot a, Spot b) => a.X * b.Z - a.Z * b.X;

    private static Spot PredictSpot(Spot selfPos, SkillSpec spec, object target, CombatSetup setup)
    {
        Spot? landsAt = StageAccess.LandsAt(target);
        if (landsAt.HasValue)
        {
            return landsAt.Value;
        }

        Spot targetPos = StageAccess.Position(target);
        if (StageAccess.DashLeft(target) > 0.0 || StageAccess.ShoveLeft(target) > 0.0)
        {
            return targetPos;
        }

        double windup = spec.Timing?.Windup ?? 0.0;
        double impact = spec.Timing?.Impact ?? 0.0;
        double dist = selfPos.DistanceTo(targetPos);

        double leadTime;
        if (spec.Shape == SkillShape.Projectile && spec.Projectile is { Speed: > 1.0 } proj)
        {
            leadTime = proj.Homing > 0.0
                ? Math.Clamp(windup * 0.4, 0.0, 0.20)
                : Math.Clamp(windup + impact + dist / proj.Speed, 0.0, 0.42);
        }
        else if (spec.Shape is SkillShape.Ground or SkillShape.Line)
        {
            leadTime = Math.Clamp(windup + impact, 0.0, 0.40);
        }
        else
        {
            leadTime = Math.Clamp(windup * 0.5, 0.0, 0.15);
        }

        if (leadTime <= 0.0)
        {
            return targetPos;
        }

        Spot vel = StageAccess.Velocity(target);
        double speed = StageAccess.SpecOfUnit(target).Speed;
        if (speed > 0.0 && vel.Length > speed)
        {
            vel *= speed / vel.Length;
        }

        Spot pred = targetPos + vel * leadTime;
        return new Spot(
            Math.Clamp(pred.X, 0.0, setup.Arena.Width),
            Math.Clamp(pred.Z, 0.0, setup.Arena.Depth));
    }

    public static object? PickBestStandSlot(object self, CombatSetup setup)
    {
        var skills = StageAccess.SkillsArray(self);
        object? bestSlot = null;
        int bestPriority = 0; // StandPriority: 0=Unavail, 1=Ready, 2=Free, 3=WithinReserve
        double bestRange = 0.0;

        for (int i = 0; i < skills.Length; i++)
        {
            var slot = skills.GetValue(i)!;
            var spec = StageAccess.SlotSpec(slot);
            if (spec.Damage <= 0.0) continue;
            if (spec.Shape is not (SkillShape.Projectile or SkillShape.Ground or SkillShape.Line)) continue;

            double? dist = StageAccess.StandingDistance(self, spec, setup);
            if (!dist.HasValue || dist.Value < 260.0) continue;

            if (!StageAccess.Castable(self, slot)) continue;

            int focusCost = StageAccess.FocusCost(self, spec);
            int priority = StageAccess.Affords(self, spec, 0.0) ? 3 : (focusCost == 0 ? 2 : 1);

            if (bestSlot == null || priority > bestPriority || (priority == bestPriority && dist.Value < bestRange))
            {
                bestSlot = slot;
                bestPriority = priority;
                bestRange = dist.Value;
            }
        }

        return bestSlot;
    }

    public static int? PickBestPill(object self, CombatSetup setup)
    {
        if (!ModConfig.Current.UsePills)
        {
            return null;
        }

        int cap = StageAccess.Cap(self);
        if (cap <= 0 || !StageAccess.CanAct(self) || StageAccess.PillCooldown(self) > 1e-9)
        {
            return null;
        }

        var start = StageAccess.Start(self);
        if (start.Pills.Count == 0)
        {
            return null;
        }

        int vit = StageAccess.Vitality(self);
        double hpPct = 100.0 * vit / cap;
        int enemyCount = (_ctx != null && ReferenceEquals(_ctx.Self, self)) ? _ctx.Enemies.Count : 1;
        double triggerPct = (StageAccess.SinceStruck(self) <= 1.5 || enemyCount >= 2) ? 50.0 : 45.0;

        if (hpPct <= triggerPct)
        {
            int missing = Math.Max(0, cap - vit);
            int? bestFit = null;
            int bestFitRestore = int.MaxValue;
            int? largest = null;
            int largestRestore = 0;

            for (int i = 0; i < start.Pills.Count; i++)
            {
                var pill = start.Pills[i];
                if (pill.Restore > 0 && StageAccess.PillsLeft(self, i) > 0)
                {
                    if (pill.Restore > largestRestore)
                    {
                        largestRestore = pill.Restore;
                        largest = i;
                    }
                    if (pill.Restore >= missing * 0.70 && pill.Restore < bestFitRestore)
                    {
                        bestFitRestore = pill.Restore;
                        bestFit = i;
                    }
                }
            }

            if (hpPct <= 35.0 && largest.HasValue)
            {
                return largest;
            }
            if (bestFit.HasValue)
            {
                return bestFit;
            }
            if (largest.HasValue)
            {
                return largest;
            }
        }

        int focusCap = StageAccess.FocusCap(self);
        if (focusCap > 0 && 100.0 * StageAccess.Focus(self) / focusCap <= 25.0)
        {
            var skills = StageAccess.SkillsArray(self);
            bool hasFocusSkill = false;
            for (int i = 0; i < skills.Length; i++)
            {
                var slot = skills.GetValue(i)!;
                if (!StageAccess.SlotExhausted(slot) && StageAccess.FocusCost(self, StageAccess.SlotSpec(slot)) > 0)
                {
                    hasFocusSkill = true;
                    break;
                }
            }
            if (hasFocusSkill)
            {
                for (int i = 0; i < start.Pills.Count; i++)
                {
                    var pill = start.Pills[i];
                    if (pill != null && pill.Restore <= 0 && pill.FocusRestore > 0 && StageAccess.PillsLeft(self, i) > 0)
                    {
                        return i;
                    }
                }
            }
        }

        return null;
    }
}
