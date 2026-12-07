using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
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
    public static Type? SkillSlotType { get; private set; }
    public static Type? EffectStateType { get; private set; }
    public static Type? ThreatType { get; private set; }
    public static Type? SkillsType { get; private set; }

    // UnitState getters
    public static Func<object, bool> IsPlayer { get; private set; } = _ => false;
    public static Func<object, string?> TargetId { get; private set; } = _ => null;
    public static Func<object, string> UnitId { get; private set; } = _ => "";
    public static Func<object, int> Team { get; private set; } = _ => 0;
    public static Func<object, bool> InPlay { get; private set; } = _ => false;
    public static Func<object, Spot> Position { get; private set; } = _ => default;
    public static Func<object, Spot> Velocity { get; private set; } = _ => default;
    public static Func<object, int> Facing { get; private set; } = _ => 1;
    public static Func<object, double> Radius { get; private set; } = _ => 0.0;
    public static Func<object, UnitStart> Start { get; private set; } = null!;
    public static Func<object, BrainSpec> Brain { get; private set; } = null!;
    public static Func<object, int> Cap { get; private set; } = _ => 0;
    public static Func<object, int> Vitality { get; private set; } = _ => 0;
    public static Func<object, int> ShieldTotal { get; private set; } = _ => 0;
    public static Func<object, int> FocusCap { get; private set; } = _ => 0;
    public static Func<object, int> Focus { get; private set; } = _ => 0;
    public static Func<object, int> MindLeft { get; private set; } = _ => 0;
    public static Func<object, bool> CanAct { get; private set; } = _ => false;
    public static Func<object, bool> IsStunned { get; private set; } = _ => false;
    public static Func<object, double> DashCooldown { get; private set; } = _ => 0.0;
    public static Func<object, double> DashLeft { get; private set; } = _ => 0.0;
    public static Func<object, double> ShoveLeft { get; private set; } = _ => 0.0;
    public static Func<object, double> PillCooldown { get; private set; } = _ => 0.0;
    public static Func<object, int> Phase { get; private set; } = _ => 0;
    public static Func<object, CombatCommand> Command { get; private set; } = _ => default;
    public static Func<object, object?> Charging { get; private set; } = _ => null;
    public static Func<object, int> ShineSlot { get; private set; } = _ => -1;
    public static Func<object, double> SinceStruck { get; private set; } = _ => double.PositiveInfinity;
    public static Func<object, Array> SkillsArray { get; private set; } = _ => Array.Empty<object>();
    public static Func<object, IList> EffectsList { get; private set; } = _ => Array.Empty<object>();
    public static Func<object, Spot?> LandsAt { get; private set; } = _ => null;
    public static Func<object, UnitSpec> SpecOfUnit { get; private set; } = null!;
    public static Func<object, object?> Dodging { get; private set; } = _ => null;
    public static Func<object, bool, double> PowerFor { get; private set; } = (_, _) => 1.0;
    public static Func<object, string, bool> HasStatus { get; private set; } = (_, _) => false;
    public static Func<object, string, int> StacksOf { get; private set; } = (_, _) => 0;
    public static Func<object, int, int> PillsLeft { get; private set; } = (_, _) => 0;

    // SkillSlot getters
    public static Func<object, SkillSpec> SlotSpec { get; private set; } = null!;
    public static Func<object, int> SlotCharges { get; private set; } = _ => 0;
    public static Func<object, double> SlotCooldown { get; private set; } = _ => 0.0;
    public static Func<object, double> SlotRecharge { get; private set; } = _ => 0.0;
    public static Func<object, bool> SlotExhausted { get; private set; } = _ => false;
    public static Func<object, Array?> SlotLayered { get; private set; } = _ => null;

    // EffectState getters
    public static Func<object, EffectSpec> EffectSpecOf { get; private set; } = null!;
    public static Func<object, double> EffectRemaining { get; private set; } = _ => 0.0;

    // Threat getters (Threat is a readonly record struct)
    public static Func<object, SkillSpec> ThreatSkill { get; private set; } = null!;
    public static Func<object, double> ThreatImpactIn { get; private set; } = _ => 1.0;
    // Seconds until the threat lands on the unit at its current position, or +inf if it won't hit there.
    public static Func<object, object, double> ThreatEta { get; private set; } = (_, _) => double.PositiveInfinity;

    // Static methods on Skills & Brains
    public static Func<object, SkillSpec, int> FocusCost { get; private set; } = (_, _) => 0;
    public static Func<object, object, bool> Castable { get; private set; } = (_, _) => false;
    public static Func<object, object, bool> Admits { get; private set; } = (_, _) => false;
    public static Func<object, SkillSpec, double, bool> Affords { get; private set; } = (_, _, _) => false;
    public static Func<SkillSpec, object, bool> AllowsTargetRealm { get; private set; } = (_, _) => true;
    public static Func<SkillSpec, object, bool> MayHit { get; private set; } = (_, _) => true;
    public static Func<object, double> NextDamagePct { get; private set; } = _ => 100.0;

    public static Func<object, object, bool> Targetable { get; private set; } = (_, _) => false;
    public static Func<object, SkillSpec, object, CombatSetup, double> ComboScale { get; private set; } = (_, _, _, _) => 1.0;
    public static Func<object, SkillSpec, object, CombatSetup, double> Boost { get; private set; } = (_, _, _, _) => 1.0;
    public static Func<SkillSpec, CombatSetup, Func<EffectSpec, bool>, bool> Carries { get; private set; } = (_, _, _) => false;
    public static Func<EffectSpec, bool> Guarding { get; private set; } = _ => false;
    public static Func<EffectSpec, bool> Healing { get; private set; } = _ => false;
    public static Func<EffectSpec, bool> Controlling { get; private set; } = _ => false;
    public static Func<object, bool> Opening { get; private set; } = _ => false;
    public static Func<object, SkillSpec, CombatSetup, double?> StandingDistance { get; private set; } = (_, _, _) => null;
    public static Func<object, Spot, object, SkillSpec, bool> ScreenedAt { get; private set; } = (_, _, _, _) => false;
    public static Func<object, object, SkillSpec, CombatSetup, bool> Reaches { get; private set; } = (_, _, _, _) => false;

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
            SkillSlotType = asm.GetType("Guixu.Stage.Combat.SkillSlot", throwOnError: true)!;
            EffectStateType = asm.GetType("Guixu.Stage.Combat.EffectState", throwOnError: true)!;
            ThreatType = asm.GetType("Guixu.Stage.Combat.Threat", throwOnError: true)!;
            SkillsType = asm.GetType("Guixu.Stage.Combat.Skills", throwOnError: true)!;

            // UnitState
            IsPlayer = PropGetter<bool>(UnitStateType, "IsPlayer");
            TargetId = PropGetter<string?>(UnitStateType, "TargetId");
            UnitId = PropGetter<string>(UnitStateType, "Id");
            Team = PropGetter<int>(UnitStateType, "Team");
            InPlay = PropGetter<bool>(UnitStateType, "InPlay");
            Position = PropGetter<Spot>(UnitStateType, "Position");
            Velocity = PropGetter<Spot>(UnitStateType, "Velocity");
            Facing = PropGetter<int>(UnitStateType, "Facing");
            Radius = PropGetter<double>(UnitStateType, "Radius");
            Start = PropGetter<UnitStart>(UnitStateType, "Start");
            Brain = PropGetter<BrainSpec>(UnitStateType, "Brain");
            Cap = PropGetter<int>(UnitStateType, "Cap");
            Vitality = PropGetter<int>(UnitStateType, "Vitality");
            ShieldTotal = PropGetter<int>(UnitStateType, "ShieldTotal");
            FocusCap = PropGetter<int>(UnitStateType, "FocusCap");
            Focus = PropGetter<int>(UnitStateType, "Focus");
            MindLeft = PropGetter<int>(UnitStateType, "MindLeft");
            CanAct = PropGetter<bool>(UnitStateType, "CanAct");
            IsStunned = PropGetter<bool>(UnitStateType, "IsStunned");
            DashCooldown = PropGetter<double>(UnitStateType, "DashCooldown");
            DashLeft = PropGetter<double>(UnitStateType, "DashLeft");
            ShoveLeft = PropGetter<double>(UnitStateType, "ShoveLeft");
            PillCooldown = PropGetter<double>(UnitStateType, "PillCooldown");
            Phase = EnumPropAsIntGetter(UnitStateType, "Phase");
            Command = PropGetter<CombatCommand>(UnitStateType, "Command");
            Charging = ObjPropGetter(UnitStateType, "Charging");
            ShineSlot = PropGetter<int>(UnitStateType, "ShineSlot");
            SinceStruck = PropGetter<double>(UnitStateType, "SinceStruck");
            SkillsArray = PropGetter<Array>(UnitStateType, "Skills");
            EffectsList = PropGetter<IList>(UnitStateType, "Effects");
            LandsAt = PropGetter<Spot?>(UnitStateType, "LandsAt");
            SpecOfUnit = PropGetter<UnitSpec>(UnitStateType, "Spec");
            Dodging = BoxedPropGetter(UnitStateType, "Dodging");

            PowerFor = InstanceFunc1<bool, double>(UnitStateType, "PowerFor");
            HasStatus = InstanceFunc1<string, bool>(UnitStateType, "HasStatus");
            StacksOf = InstanceFunc1<string, int>(UnitStateType, "StacksOf");
            PillsLeft = InstanceFunc1<int, int>(UnitStateType, "PillsLeft");

            // SkillSlot
            SlotSpec = PropGetter<SkillSpec>(SkillSlotType, "Spec");
            SlotCharges = PropGetter<int>(SkillSlotType, "Charges");
            SlotCooldown = PropGetter<double>(SkillSlotType, "Cooldown");
            SlotRecharge = PropGetter<double>(SkillSlotType, "Recharge");
            SlotExhausted = PropGetter<bool>(SkillSlotType, "Exhausted");
            SlotLayered = PropGetter<Array?>(SkillSlotType, "Layered");

            // EffectState
            EffectSpecOf = PropGetter<EffectSpec>(EffectStateType, "Spec");
            EffectRemaining = PropGetter<double>(EffectStateType, "Remaining");

            // Threat
            ThreatSkill = PropGetter<SkillSpec>(ThreatType, "Skill");
            ThreatImpactIn = PropGetter<double>(ThreatType, "ImpactIn");
            ThreatEta = BuildThreatEta(ThreatType, UnitStateType);

            // Skills
            FocusCost = StaticFunc2ObjArg<SkillSpec, int>(SkillsType, "FocusCost", UnitStateType, typeof(SkillSpec));
            Castable = StaticFunc2Obj(SkillsType, "Castable", UnitStateType, SkillSlotType);
            Admits = StaticFunc2Obj(SkillsType, "Admits", UnitStateType, SkillSlotType);
            Affords = StaticFuncObjSpecDouble(SkillsType, "Affords", UnitStateType);
            AllowsTargetRealm = StaticFuncSpecObj<bool>(SkillsType, "AllowsTargetRealm", UnitStateType);
            MayHit = StaticFuncSpecObj<bool>(SkillsType, "MayHit", UnitStateType);
            NextDamagePct = StaticFunc1Obj<double>(SkillsType, "NextDamagePct", SkillSlotType);

            // Brains
            Targetable = StaticFunc2Obj(BrainsType, "Targetable", UnitStateType, UnitStateType);
            ComboScale = StaticFunc4<double>(BrainsType, "ComboScale", UnitStateType, typeof(SkillSpec), UnitStateType, typeof(CombatSetup));
            Boost = StaticFunc4<double>(BrainsType, "Boost", UnitStateType, typeof(SkillSpec), UnitStateType, typeof(CombatSetup));
            Guarding = StaticFunc1<EffectSpec, bool>(BrainsType, "Guarding");
            Healing = StaticFunc1<EffectSpec, bool>(BrainsType, "Healing");
            Controlling = StaticFunc1<EffectSpec, bool>(BrainsType, "Controlling");
            Carries = AccessTools.MethodDelegate<Func<SkillSpec, CombatSetup, Func<EffectSpec, bool>, bool>>(
                AccessTools.Method(BrainsType, "Carries"));
            Opening = StaticFunc1Obj<bool>(BrainsType, "Opening", UnitStateType);
            StandingDistance = StaticFuncObjSpecSetup<double?>(BrainsType, "StandingDistance", UnitStateType);
            ScreenedAt = BuildScreenedAt(BrainsType, UnitStateType);
            Reaches = StaticFuncObjObjSpecSetup(BrainsType, "Reaches", UnitStateType);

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

    private static Func<object, TRes> StaticFunc1Obj<TRes>(Type type, string name, Type arg0)
    {
        var m = AccessTools.Method(type, name, new[] { arg0 }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var call = Expression.Call(m, Expression.Convert(p0, arg0));
        return Expression.Lambda<Func<object, TRes>>(call, p0).Compile();
    }

    private static Func<object, object, bool> StaticFunc2Obj(Type type, string name, Type arg0, Type arg1)
    {
        var m = AccessTools.Method(type, name, new[] { arg0, arg1 }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(object), "a1");
        var call = Expression.Call(m, Expression.Convert(p0, arg0), Expression.Convert(p1, arg1));
        return Expression.Lambda<Func<object, object, bool>>(call, p0, p1).Compile();
    }

    private static Func<object, TArg1, TRes> StaticFunc2ObjArg<TArg1, TRes>(Type type, string name, Type arg0, Type arg1)
    {
        var m = AccessTools.Method(type, name, new[] { arg0, arg1 }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(TArg1), "a1");
        var call = Expression.Call(m, Expression.Convert(p0, arg0), p1);
        return Expression.Lambda<Func<object, TArg1, TRes>>(call, p0, p1).Compile();
    }

    private static Func<SkillSpec, object, TRes> StaticFuncSpecObj<TRes>(Type type, string name, Type arg1)
    {
        var m = AccessTools.Method(type, name, new[] { typeof(SkillSpec), arg1 }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(SkillSpec), "s");
        var p1 = Expression.Parameter(typeof(object), "a1");
        var call = Expression.Call(m, p0, Expression.Convert(p1, arg1));
        return Expression.Lambda<Func<SkillSpec, object, TRes>>(call, p0, p1).Compile();
    }

    private static Func<object, SkillSpec, double, bool> StaticFuncObjSpecDouble(Type type, string name, Type arg0)
    {
        var m = AccessTools.Method(type, name, new[] { arg0, typeof(SkillSpec), typeof(double) }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(SkillSpec), "s");
        var p2 = Expression.Parameter(typeof(double), "d");
        var call = Expression.Call(m, Expression.Convert(p0, arg0), p1, p2);
        return Expression.Lambda<Func<object, SkillSpec, double, bool>>(call, p0, p1, p2).Compile();
    }

    private static Func<object, SkillSpec, CombatSetup, TRes> StaticFuncObjSpecSetup<TRes>(Type type, string name, Type arg0)
    {
        var m = AccessTools.Method(type, name, new[] { arg0, typeof(SkillSpec), typeof(CombatSetup) }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(SkillSpec), "s");
        var p2 = Expression.Parameter(typeof(CombatSetup), "setup");
        var call = Expression.Call(m, Expression.Convert(p0, arg0), p1, p2);
        return Expression.Lambda<Func<object, SkillSpec, CombatSetup, TRes>>(call, p0, p1, p2).Compile();
    }

    private static Func<object, SkillSpec, object, CombatSetup, TRes> StaticFunc4<TRes>(Type type, string name, Type t0, Type t1, Type t2, Type t3)
    {
        var m = AccessTools.Method(type, name, new[] { t0, t1, t2, t3 }) ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(SkillSpec), "a1");
        var p2 = Expression.Parameter(typeof(object), "a2");
        var p3 = Expression.Parameter(typeof(CombatSetup), "a3");
        var call = Expression.Call(m, Expression.Convert(p0, t0), p1, Expression.Convert(p2, t2), p3);
        return Expression.Lambda<Func<object, SkillSpec, object, CombatSetup, TRes>>(call, p0, p1, p2, p3).Compile();
    }

    private static Func<object, object, SkillSpec, CombatSetup, bool> StaticFuncObjObjSpecSetup(Type type, string name, Type unitType)
    {
        var m = AccessTools.Method(type, name, new[] { unitType, unitType, typeof(SkillSpec), typeof(CombatSetup) })
            ?? throw new MissingMethodException(type.FullName, name);
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(object), "a1");
        var p2 = Expression.Parameter(typeof(SkillSpec), "a2");
        var p3 = Expression.Parameter(typeof(CombatSetup), "a3");
        var call = Expression.Call(m, Expression.Convert(p0, unitType), Expression.Convert(p1, unitType), p2, p3);
        return Expression.Lambda<Func<object, object, SkillSpec, CombatSetup, bool>>(call, p0, p1, p2, p3).Compile();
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

    private static Func<object, Spot, object, SkillSpec, bool> BuildScreenedAt(Type brainsType, Type unitType)
    {
        var m = AccessTools.Method(brainsType, "Screened", new[] { unitType, typeof(Spot), unitType, typeof(SkillSpec) })
            ?? throw new MissingMethodException(brainsType.FullName, "Screened");
        var p0 = Expression.Parameter(typeof(object), "a0");
        var p1 = Expression.Parameter(typeof(Spot), "a1");
        var p2 = Expression.Parameter(typeof(object), "a2");
        var p3 = Expression.Parameter(typeof(SkillSpec), "a3");
        var call = Expression.Call(m, Expression.Convert(p0, unitType), p1, Expression.Convert(p2, unitType), p3);
        return Expression.Lambda<Func<object, Spot, object, SkillSpec, bool>>(call, p0, p1, p2, p3).Compile();
    }
}
