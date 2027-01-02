using System;
using System.Collections;
using System.Linq;
using System.Linq.Expressions;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using HarmonyLib;

namespace SmarterAutoCombat;

/// Lets the player's auto AI dodge during casts that allow walking, and attack while it dodges or backs away.
/// Bound and installed on its own, so a game update that breaks it leaves the other combat hooks working.
internal static class DodgeCasting
{
    private const int Windup = 1, Recover = 2;

    private static Func<object, bool> _canMove = null!;
    private static Action<object, int> _setPhase = null!;
    private static Func<object, object, CombatSetup, Spot> _aimAt = null!;
    private static Func<object, SkillSpec, CombatSetup, bool> _rootsBody = null!;
    private static Func<object, object, object, CombatSetup, object, object, object, CombatCommand, CombatCommand> _skillIntent = null!;
    private static Func<object, object, object> _acting = null!;
    private static Func<object, int?> _intent = null!;
    private static Func<object, Spot> _position = null!;

    // What vanilla did during the current Decide call.
    [ThreadStatic] private static object? _target;
    [ThreadStatic] private static bool _evading;
    [ThreadStatic] private static bool _choseSkill;

    public static void Apply(Harmony harmony)
    {
        var own = new Harmony(harmony.Id + ".dodge_casting");
        try
        {
            var brains = StageAccess.BrainsType!;
            var unit = StageAccess.UnitStateType!;
            _canMove = StageAccess.PropGetter<bool>(unit, "CanMove");
            _setPhase = PhaseSetter(unit);
            _aimAt = Call<Func<object, object, CombatSetup, Spot>>(brains, "AimAt");
            _rootsBody = Call<Func<object, SkillSpec, CombatSetup, bool>>(brains, "RootsBody");
            _skillIntent = Call<Func<object, object, object, CombatSetup, object, object, object, CombatCommand, CombatCommand>>(brains, "SkillIntent");
            _acting = Call<Func<object, object, object>>(brains.Assembly.GetType("Guixu.Stage.Combat.SkillSlot", true)!, "Acting");
            _intent = StageAccess.PropGetter<int?>(unit, "Intent");
            _position = StageAccess.PropGetter<Spot>(unit, "Position");
            Patch(own, brains, "Decide", nameof(DecidePrefix), nameof(DecidePostfix));
            Patch(own, brains, "PickTarget", null, nameof(PickTargetPostfix));
            Patch(own, brains, "SkillIntent", nameof(SkillIntentPrefix), null);
            Patch(own, brains, "Evade", nameof(EvadePrefix), nameof(EvadePostfix), nameof(EvadeFinalizer));
        }
        catch (Exception ex)
        {
            own.UnpatchAll(own.Id);
            Console.WriteLine("GUIXU_SMARTER_AUTO_DODGE_CASTING_DISABLED: " + ex.Message);
        }
    }

    private static void DecidePrefix() => (_target, _evading, _choseSkill) = (null, false, false);

    private static void PickTargetPostfix(object __result) => _target = __result;

    private static void SkillIntentPrefix() => _choseSkill = true;

    // Vanilla stops looking for hits to dodge while a move is being cast, although most moves let the caster walk.
    private static void EvadePrefix(object self, out int __state)
    {
        __state = 0;
        if (!ModConfig.Current.Enabled || !StageAccess.IsPlayer(self))
        {
            return;
        }
        int phase = StageAccess.Phase(self);
        if (phase is Recover or Windup && _canMove(self))
        {
            __state = phase;
            _setPhase(self, 0);
        }
    }

    // Runs before the dash postfix in SmartCombatPatches, which must see the real phase.
    [HarmonyPriority(Priority.First)]
    private static void EvadePostfix(object self, int __state, Spot? __result, ref bool dash)
    {
        if (__state != 0)
        {
            _setPhase(self, __state);
            if (__state == Windup)
            {
                dash = false;
            }
        }
        _evading = __result.HasValue;
    }

    private static void EvadeFinalizer(object self, int __state, Exception? __exception)
    {
        if (__exception != null && __state != 0)
        {
            _setPhase(self, __state);
        }
    }

    // Vanilla neither attacks nor leads its aim while dodging, and stops shooting while it backs away to its range.
    private static void DecidePostfix(object self, object units, CombatSetup setup, object threats, object rng, object pace, ref CombatCommand __result)
    {
        var target = _target;
        _target = null;
        if (target == null || !ModConfig.Current.Enabled || !StageAccess.IsPlayer(self) || __result.Dash || __result.Flee || __result.UseItem != null
            || StageAccess.Start(self).Brain is not { } brain || brain.Style == BrainStyle.Script)
        {
            return;
        }
        bool backing = !_choseSkill && brain.KeepRange && GameCompat.FirstSlot(__result.HeldSlots) < 0
            && Retreats(__result.Move, _position(self), _position(target));
        if (!_evading && !backing)
        {
            return;
        }
        if (StageAccess.Phase(self) != 0)
        {
            __result = __result with { Aim = _aimAt(self, target, setup) };
            return;
        }
        if (!StageAccess.CanAct(self) || StageAccess.Charging(self) != null)
        {
            return;
        }
        // A move planned before an economy or talisman setting changed would skip the usual check.
        var skills = StageAccess.SkillsArray(self);
        if (_intent(self) is { } planned && SmartCombatPatches.IsSkillBlocked(self, StageAccess.SlotSpec(skills.GetValue(planned)!), setup))
        {
            return;
        }
        var next = _skillIntent(self, target, units, setup, threats, rng, pace, __result);
        int index = GameCompat.FirstSlot(next.HeldSlots);
        if (index >= 0 && !_rootsBody(self, StageAccess.SlotSpec(_acting(skills.GetValue(index)!, self)), setup))
        {
            __result = next;
        }
    }

    private static bool Retreats(Spot move, Spot self, Spot target) =>
        move.X * (self.X - target.X) + move.Z * (self.Z - target.Z) > 0.0;

    private static void Patch(Harmony harmony, Type type, string name, string? prefix, string? postfix, string? finalizer = null)
    {
        HarmonyMethod? Own(string? method) => method == null ? null : new HarmonyMethod(AccessTools.Method(typeof(DodgeCasting), method));
        var target = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name);
        harmony.Patch(target, Own(prefix), Own(postfix), null, Own(finalizer));
    }

    private static Action<object, int> PhaseSetter(Type unit)
    {
        var prop = AccessTools.Property(unit, "Phase") ?? throw new MissingMemberException(unit.FullName, "Phase");
        var o = Expression.Parameter(typeof(object));
        var v = Expression.Parameter(typeof(int));
        var assign = Expression.Assign(Expression.Property(Expression.Convert(o, unit), prop), Expression.Convert(v, prop.PropertyType));
        return Expression.Lambda<Action<object, int>>(assign, o, v).Compile();
    }

    // A delegate for a method with internal parameter types, which it takes as object. An instance method takes its object first.
    private static T Call<T>(Type type, string name) where T : Delegate
    {
        var method = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name);
        var invoke = typeof(T).GetMethod("Invoke")!;
        var mine = invoke.GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
        var wanted = method.GetParameters().Select(p => p.ParameterType).ToList();
        if (!method.IsStatic)
        {
            wanted.Insert(0, type);
        }
        if (mine.Length != wanted.Count)
        {
            throw new MissingMethodException(type.FullName, name);
        }
        var args = mine.Select((p, i) => (Expression)Expression.Convert(p, wanted[i])).ToArray();
        var call = method.IsStatic ? Expression.Call(method, args) : Expression.Call(args[0], method, args.Skip(1));
        return Expression.Lambda<T>(Expression.Convert(call, invoke.ReturnType), mine).Compile();
    }
}
