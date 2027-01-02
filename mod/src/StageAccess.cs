using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using Guixu.Stage.Combat;
using Guixu.Stage.Contracts;
using HarmonyLib;

namespace SmarterAutoCombat;

internal static class StageAccess
{
    public static bool IsBound { get; private set; }
    public static string? BindError { get; private set; }

    public static Type? BrainsType { get; private set; }
    public static Type? UnitStateType { get; private set; }

    // UnitState getters
    public static Func<object, bool> IsPlayer { get; private set; } = _ => false;
    public static Func<object, string> UnitId { get; private set; } = _ => "";
    public static Func<object, bool> InPlay { get; private set; } = _ => false;
    public static Func<object, UnitStart> Start { get; private set; } = null!;
    public static Func<object, int> Cap { get; private set; } = _ => 0;
    public static Func<object, int> Vitality { get; private set; } = _ => 0;
    public static Func<object, bool> CanAct { get; private set; } = _ => false;
    public static Func<object, bool> IsStunned { get; private set; } = _ => false;
    public static Func<object, double> DashCooldown { get; private set; } = _ => 0.0;
    public static Func<object, double> DashLeft { get; private set; } = _ => 0.0;
    public static Func<object, double> ShoveLeft { get; private set; } = _ => 0.0;
    public static Func<object, int> Phase { get; private set; } = _ => 0;
    public static Func<object, CombatCommand> Command { get; private set; } = _ => default;
    public static Func<object, object?> Charging { get; private set; } = _ => null;
    public static Func<object, double> SinceStruck { get; private set; } = _ => double.PositiveInfinity;
    public static Func<object, Array> SkillsArray { get; private set; } = _ => Array.Empty<object>();
    public static Func<object, object?> Dodging { get; private set; } = _ => null;
    public static Func<object, object?> Master { get; private set; } = _ => null;
    public static Func<object, string, int> StacksOf { get; private set; } = (_, _) => 0;
    public static Func<object, List<string>> Consumed { get; private set; } = _ => new List<string>();
    // The pre-fight "auto uses no items" checkbox. Older game versions have none.
    public static Func<CombatSetup, bool> NoAutoConsumables { get; private set; } = _ => false;
    public static Action<object, int> SetShineSlot { get; private set; } = (_, _) => { };

    // SkillSlot getters
    public static Func<object, SkillSpec> SlotSpec { get; private set; } = null!;
    public static Func<object, double> SlotCooldown { get; private set; } = _ => 0.0;
    public static Func<object, Array?> SlotLayered { get; private set; } = _ => null;

    // Threat getters (Threat is a readonly record struct)
    public static Func<object, SkillSpec> ThreatSkill { get; private set; } = null!;
    // Seconds until the threat lands on the unit at its current position, or +inf if it won't hit there.
    public static Func<object, object, double> ThreatEta { get; private set; } = (_, _) => double.PositiveInfinity;

    // Static methods on Skills & Brains
    public static Func<object, object, bool> Admits { get; private set; } = (_, _) => false;
    public static Func<object, object, bool> Castable { get; private set; } = (_, _) => false;
    public static Func<object, object, bool> IsSpent { get; private set; } = (_, _) => false;
    public static Func<object, SkillSpec, CombatSetup, double?> StandingDistance { get; private set; } = (_, _, _) => null;
    public static Func<SkillSpec, CombatSetup, Func<EffectSpec, bool>, bool> Carries { get; private set; } = (_, _, _) => false;
    public static Func<EffectSpec, bool> Controlling { get; private set; } = _ => false;

    public static Func<object, bool> CanMove { get; private set; } = _ => false;
    public static Action<object, int> SetPhase { get; private set; } = (_, _) => { };
    public static Func<object, string?> TargetId { get; private set; } = _ => null;
    public static Func<object, object, CombatSetup, Spot> AimAt { get; private set; } = null!;
    public static Func<object, SkillSpec, CombatSetup, bool> RootsBody { get; private set; } = (_, _, _) => true;
    public static Func<object, object, object, CombatSetup, object, object, object, CombatCommand, CombatCommand> SkillIntent { get; private set; } = null!;

    public static bool EnsureBound()
    {
        if (IsBound)
        {
            return true;
        }
        try
        {
            var asm = typeof(CombatWorld).Assembly;
            BrainsType = asm.GetType("Guixu.Stage.Combat.Brains", throwOnError: true)!;
            UnitStateType = asm.GetType("Guixu.Stage.Combat.UnitState", throwOnError: true)!;
            var skillSlotType = asm.GetType("Guixu.Stage.Combat.SkillSlot", throwOnError: true)!;
            var threatType = asm.GetType("Guixu.Stage.Combat.Threat", throwOnError: true)!;
            var skillsType = asm.GetType("Guixu.Stage.Combat.Skills", throwOnError: true)!;

            // UnitState
            IsPlayer = PropGetter<bool>(UnitStateType, "IsPlayer");
            UnitId = PropGetter<string>(UnitStateType, "Id");
            InPlay = PropGetter<bool>(UnitStateType, "InPlay");
            Start = PropGetter<UnitStart>(UnitStateType, "Start");
            Cap = PropGetter<int>(UnitStateType, "Cap");
            Vitality = PropGetter<int>(UnitStateType, "Vitality");
            CanAct = PropGetter<bool>(UnitStateType, "CanAct");
            IsStunned = PropGetter<bool>(UnitStateType, "IsStunned");
            DashCooldown = PropGetter<double>(UnitStateType, "DashCooldown");
            DashLeft = PropGetter<double>(UnitStateType, "DashLeft");
            ShoveLeft = PropGetter<double>(UnitStateType, "ShoveLeft");
            Phase = EnumPropAsIntGetter(UnitStateType, "Phase");
            Command = PropGetter<CombatCommand>(UnitStateType, "Command");
            Charging = ObjPropGetter(UnitStateType, "Charging");
            SinceStruck = PropGetter<double>(UnitStateType, "SinceStruck");
            SkillsArray = PropGetter<Array>(UnitStateType, "Skills");
            Dodging = BoxedPropGetter(UnitStateType, "Dodging");
            Master = ObjPropGetter(UnitStateType, "Master");
            StacksOf = InstanceFunc1<string, int>(UnitStateType, "StacksOf");
            BindEconomyExtras();
            SetShineSlot = PropSetter<int>(UnitStateType, "ShineSlot");

            // SkillSlot
            SlotSpec = PropGetter<SkillSpec>(skillSlotType, "Spec");
            SlotCooldown = PropGetter<double>(skillSlotType, "Cooldown");
            SlotLayered = PropGetter<Array?>(skillSlotType, "Layered");

            // Threat
            ThreatSkill = PropGetter<SkillSpec>(threatType, "Skill");
            ThreatEta = BuildThreatEta(threatType, UnitStateType);

            // Skills
            Admits = StaticFunc2Obj(skillsType, "Admits", UnitStateType, skillSlotType);
            Castable = StaticFunc2Obj(skillsType, "Castable", UnitStateType, skillSlotType);
            IsSpent = StaticFunc2Obj(skillsType, "IsSpent", UnitStateType, skillSlotType);

            // Brains
            Controlling = StaticFunc1<EffectSpec, bool>(BrainsType, "Controlling");
            Carries = AccessTools.MethodDelegate<Func<SkillSpec, CombatSetup, Func<EffectSpec, bool>, bool>>(
                AccessTools.Method(BrainsType, "Carries"));
            StandingDistance = BuildStandingDistance(BrainsType, UnitStateType);

            CanMove = PropGetter<bool>(UnitStateType, "CanMove");
            SetPhase = EnumPropAsIntSetter(UnitStateType, "Phase");
            TargetId = PropGetter<string?>(UnitStateType, "TargetId");
            AimAt = StaticCall<Func<object, object, CombatSetup, Spot>>(BrainsType, "AimAt");
            RootsBody = StaticCall<Func<object, SkillSpec, CombatSetup, bool>>(BrainsType, "RootsBody");
            SkillIntent = StaticCall<Func<object, object, object, CombatSetup, object, object, object, CombatCommand, CombatCommand>>(BrainsType, "SkillIntent");

            IsBound = true;
            BindError = null;
            return true;
        }
        catch (Exception ex)
        {
            BindError = ex.ToString();
            Console.WriteLine("GUIXU_SMARTER_AUTO_BIND_ERROR: " + BindError);
            return false;
        }
    }

    private static Func<object, T> PropGetter<T>(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var cast = type.IsValueType ? Expression.Unbox(p, type) : Expression.Convert(p, type);
        var access = Expression.Property(cast, prop);
        var result = typeof(T) == prop.PropertyType ? (Expression)access : Expression.Convert(access, typeof(T));
        return Expression.Lambda<Func<object, T>>(result, p).Compile();
    }

    // Only Economy's free-attack check uses these, so a change here must not stop the combat AI.
    private static void BindEconomyExtras()
    {
        try
        {
            Consumed = PropGetter<List<string>>(UnitStateType!, "Consumed");
            if (AccessTools.PropertyGetter(typeof(CombatSetup), "PlayerNoAutoConsumables") is { } noAuto)
            {
                NoAutoConsumables = AccessTools.MethodDelegate<Func<CombatSetup, bool>>(noAuto);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_ECONOMY_BIND_ERR: " + ex.Message);
        }
    }

    internal static Action<object, T> PropSetter<T>(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var v = Expression.Parameter(typeof(T), "v");
        var cast = type.IsValueType ? Expression.Unbox(p, type) : Expression.Convert(p, type);
        var assign = Expression.Assign(Expression.Property(cast, prop), v);
        return Expression.Lambda<Action<object, T>>(assign, p, v).Compile();
    }

    private static Func<object, SkillSpec, CombatSetup, double?> BuildStandingDistance(Type brainsType, Type unitType)
    {
        var m = AccessTools.Method(brainsType, "StandingDistance", new[] { unitType, typeof(SkillSpec), typeof(CombatSetup) })
            ?? throw new MissingMethodException(brainsType.FullName, "StandingDistance");
        var u = Expression.Parameter(typeof(object), "u");
        var s = Expression.Parameter(typeof(SkillSpec), "s");
        var c = Expression.Parameter(typeof(CombatSetup), "c");
        var call = Expression.Call(m, Expression.Convert(u, unitType), s, c);
        return Expression.Lambda<Func<object, SkillSpec, CombatSetup, double?>>(call, u, s, c).Compile();
    }

    private static Func<object, object?> ObjPropGetter(Type type, string name) => PropGetter<object?>(type, name);

    private static Func<object, object?> BoxedPropGetter(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var cast = Expression.Convert(p, type);
        var access = Expression.Property(cast, prop);
        var box = Expression.Convert(access, typeof(object));
        return Expression.Lambda<Func<object, object?>>(box, p).Compile();
    }

    private static Func<object, int> EnumPropAsIntGetter(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var cast = Expression.Convert(p, type);
        var access = Expression.Convert(Expression.Property(cast, prop), typeof(int));
        return Expression.Lambda<Func<object, int>>(access, p).Compile();
    }

    private static Action<object, int> EnumPropAsIntSetter(Type type, string name)
    {
        var prop = AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name);
        var p = Expression.Parameter(typeof(object), "o");
        var v = Expression.Parameter(typeof(int), "v");
        var assign = Expression.Assign(Expression.Property(Expression.Convert(p, type), prop), Expression.Convert(v, prop.PropertyType));
        return Expression.Lambda<Action<object, int>>(assign, p, v).Compile();
    }

    // Calls a static method through a delegate whose internal-typed parameters are passed as object.
    private static TDelegate StaticCall<TDelegate>(Type type, string name) where TDelegate : Delegate
    {
        var m = AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name);
        var target = m.GetParameters();
        var mine = typeof(TDelegate).GetMethod("Invoke")!.GetParameters().Select(p => Expression.Parameter(p.ParameterType)).ToArray();
        if (mine.Length != target.Length)
        {
            throw new MissingMethodException(type.FullName, name);
        }
        var args = mine.Select((p, i) => p.Type == target[i].ParameterType ? (Expression)p : Expression.Convert(p, target[i].ParameterType));
        return Expression.Lambda<TDelegate>(Expression.Call(m, args), mine).Compile();
    }

    private static Func<object, TArg, TRes> InstanceFunc1<TArg, TRes>(Type type, string name)
    {
        var m = AccessTools.Method(type, name, new[] { typeof(TArg) }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "o");
        var p1 = Expression.Parameter(typeof(TArg), "a");
        var call = Expression.Call(Expression.Convert(p0, type), m, p1);
        return Expression.Lambda<Func<object, TArg, TRes>>(call, p0, p1).Compile();
    }

    private static Func<TArg, TRes> StaticFunc1<TArg, TRes>(Type type, string name)
    {
        var m = AccessTools.Method(type, name, new[] { typeof(TArg) }) ?? throw new MissingMethodException(type.FullName, name);
        return AccessTools.MethodDelegate<Func<TArg, TRes>>(m);
    }

    private static Func<object, object, bool> StaticFunc2Obj(Type type, string name, Type arg0, Type arg1)
    {
        var m = AccessTools.Method(type, name, new[] { arg0, arg1 }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(object), "a1");
        var call = Expression.Call(m, Expression.Convert(p0, arg0), Expression.Convert(p1, arg1));
        return Expression.Lambda<Func<object, object, bool>>(call, p0, p1).Compile();
    }

    // Threat.Reaches(Spot point, UnitState self, out double seconds); projectiles carry ImpactIn = 0, so their ETA only comes from here.
    private static Func<object, object, double> BuildThreatEta(Type threatType, Type unitType)
    {
        var m = AccessTools.Method(threatType, "Reaches", new[] { typeof(Spot), unitType, typeof(double).MakeByRefType() })
            ?? throw new MissingMethodException(threatType.FullName, "Reaches");
        var pos = AccessTools.Property(unitType, "Position") ?? throw new MissingMemberException(unitType.FullName, "Position");
        var t = Expression.Parameter(typeof(object), "threat");
        var u = Expression.Parameter(typeof(object), "unit");
        var unit = Expression.Variable(unitType, "self");
        var secs = Expression.Variable(typeof(double), "secs");
        var body = Expression.Block(new[] { unit, secs },
            Expression.Assign(unit, Expression.Convert(u, unitType)),
            Expression.Condition(
                Expression.Call(Expression.Unbox(t, threatType), m, Expression.Property(unit, pos), unit, secs),
                secs,
                Expression.Constant(double.PositiveInfinity)));
        return Expression.Lambda<Func<object, object, double>>(body, t, u).Compile();
    }
}
