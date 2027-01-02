using System;
using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using Guixu.Stage.Combat;
using HarmonyLib;

namespace SmarterAutoCombat;

// Opt-in auto-taming. The engine refuses seals from an AI-driven player, so while a tameable beast is in reach the
// player is handed back to "manual" for that tick with a capture command and no other input, exactly as if the
// player had pressed the 收服 button and stood still.
internal static class SmartTaming
{
    internal static double SafeSeconds = 1.0;

    private static FieldInfo _setupField = null!;
    private static FieldInfo _unitsField = null!;
    private static Func<object, object, int> _markOf = null!;
    private static Func<CaptureRule, object, object, bool> _inReach = null!;
    private static Func<object, bool> _driven = null!;
    private static Action<object, bool> _setDriven = null!;
    private static Action<object, CombatCommand> _setCommand = null!;
    private static Func<object, object?> _sealTarget = null!;
    private static Func<object, double> _holdLeft = null!;
    private static Func<object, bool> _held = null!;

    public static void Apply(Harmony harmony)
    {
        var world = typeof(CombatWorld);
        var unit = StageAccess.UnitStateType!;
        _setupField = AccessTools.Field(world, "_setup") ?? throw new MissingFieldException(world.FullName, "_setup");
        _unitsField = AccessTools.Field(world, "_units") ?? throw new MissingFieldException(world.FullName, "_units");
        var markOf = AccessTools.Method(world, "MarkOf", new[] { unit }) ?? throw new MissingMethodException(world.FullName, "MarkOf");
        var inReach = AccessTools.Method(world, "InSealReach", new[] { typeof(CaptureRule), unit, unit }) ?? throw new MissingMethodException(world.FullName, "InSealReach");
        var sealInput = AccessTools.Method(world, "SealInput", new[] { unit }) ?? throw new MissingMethodException(world.FullName, "SealInput");

        var w = Expression.Parameter(typeof(object), "w");
        var u = Expression.Parameter(typeof(object), "u");
        var v = Expression.Parameter(typeof(object), "v");
        var r = Expression.Parameter(typeof(CaptureRule), "r");
        _markOf = Expression.Lambda<Func<object, object, int>>(
            Expression.Convert(Expression.Call(Expression.Convert(w, world), markOf, Expression.Convert(u, unit)), typeof(int)), w, u).Compile();
        _inReach = Expression.Lambda<Func<CaptureRule, object, object, bool>>(
            Expression.Call(inReach, r, Expression.Convert(u, unit), Expression.Convert(v, unit)), r, u, v).Compile();
        _driven = Getter<bool>(unit, "Driven");
        _setDriven = Setter<bool>(unit, "Driven");
        _setCommand = Setter<CombatCommand>(unit, "Command");
        _sealTarget = Getter<object?>(unit, "SealTarget");
        _holdLeft = Getter<double>(unit, "CaptureHoldLeft");
        _held = Getter<bool>(unit, "CaptureHeld");

        harmony.Patch(sealInput, prefix: new HarmonyMethod(typeof(SmartTaming), nameof(SealInputPrefix)),
            finalizer: new HarmonyMethod(typeof(SmartTaming), nameof(SealInputFinalizer)));
    }

    // __state holds the AI command this tick when the prefix took over, so the finalizer can hand control back.
    private static void SealInputPrefix(CombatWorld __instance, object unit, out CombatCommand? __state)
    {
        __state = null;
        var cfg = ModConfig.Current;
        if (!cfg.Enabled || !cfg.AutoTame || !StageAccess.IsPlayer(unit) || !_driven(unit))
        {
            return;
        }
        var setup = (CombatSetup)_setupField.GetValue(__instance)!;
        var rule = setup.Capture;
        if (rule == null)
        {
            return;
        }
        if (StageAccess.Phase(unit) == (int)CastPhase.Seal)
        {
            if (_sealTarget(unit) != null)
            {
                __state = StageAccess.Command(unit);
                _setDriven(unit, false);
                _setCommand(unit, CombatCommand.None);
            }
            return;
        }
        int phase = StageAccess.Phase(unit);
        if ((phase != (int)CastPhase.None && phase != (int)CastPhase.Recover) || StageAccess.Charging(unit) != null
            || !StageAccess.InPlay(unit) || StageAccess.IsStunned(unit) || StageAccess.DashLeft(unit) > 0.0 || StageAccess.ShoveLeft(unit) > 0.0)
        {
            return;
        }
        // Any hit breaks the seal. Starting one under pressure just freezes the player in a retry loop.
        if (StageAccess.SinceStruck(unit) < SafeSeconds || StageAccess.Dodging(unit) != null)
        {
            return;
        }
        foreach (var other in (IEnumerable)_unitsField.GetValue(__instance)!)
        {
            if (other == null || _markOf(__instance, other) != (int)CaptureMark.Open || !_inReach(rule, unit, other))
            {
                continue;
            }
            // Wait for the engine's capture hold (the beast is kept at 1 HP, which gives the best odds) unless it was
            // already spent or the rule has none.
            if (rule.HoldSeconds > 0.0 && _holdLeft(other) <= 0.0 && !_held(other))
            {
                continue;
            }
            __state = StageAccess.Command(unit);
            _setDriven(unit, false);
            _setCommand(unit, CombatCommand.None with { Capture = StageAccess.UnitId(other) });
            return;
        }
    }

    // A finalizer, so control comes back even if the engine throws. Driven must not stay off past SealInput: later steps treat an undriven player as manual (e.g. holding an exit
    // withdraws). While sealing the command stays empty; if the engine refused the seal, the AI command is restored.
    private static void SealInputFinalizer(object unit, CombatCommand? __state)
    {
        if (__state == null)
        {
            return;
        }
        _setDriven(unit, true);
        if (StageAccess.Phase(unit) != (int)CastPhase.Seal)
        {
            _setCommand(unit, __state.Value);
        }
    }

    private static Func<object, T> Getter<T>(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var access = Expression.Property(Expression.Convert(p, type), prop);
        return Expression.Lambda<Func<object, T>>(Expression.Convert(access, typeof(T)), p).Compile();
    }

    private static Action<object, T> Setter<T>(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var val = Expression.Parameter(typeof(T), "v");
        var assign = Expression.Assign(Expression.Property(Expression.Convert(p, type), prop), val);
        return Expression.Lambda<Action<object, T>>(assign, p, val).Compile();
    }
}
