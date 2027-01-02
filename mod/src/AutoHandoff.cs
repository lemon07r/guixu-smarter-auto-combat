using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Guixu.Stage.Combat;
using HarmonyLib;
using Xgame.Application.Combat;
using Xgame.GodotPresentation.Screens;

namespace SmarterAutoCombat;

// Auto-start, and the game's Tactical Pause while auto-battle is on. Everything goes through the command the battle
// screen is about to send, so the screen's auto state and the engine's never disagree.
// The engine drops a tactical order while auto is on. So an order is sent as a manual command and auto comes back
// once the engine has carried it out or refused it.
internal static class AutoHandoff
{
    internal sealed class State
    {
        public bool Started;
        public bool Resume;
        public int OrderStep;
    }

    private static readonly ConditionalWeakTable<CombatWorld, State> States = new();

    private static AccessTools.FieldRef<BattleScreen, bool> _screenAuto = null!;
    private static Func<BattleScreen, object?> _script = null!;
    private static Func<BattleScreen, CombatSession?> _session = null!;
    private static Func<BattleScreen, bool>? _tacticalEnabled;

    // Null on game versions without Tactical Pause.
    private static Func<CombatCommand, object?>? _tactic;
    private static Func<object, bool> _hasOrder = _ => false;
    private static Func<CombatWorld, object?> _pendingTactic = null!;
    private static Func<CombatWorld, int> _step = null!;
    private static Func<CombatWorld, object?> _player = null!;
    private static Func<object, double[]> _queued = null!;
    private static Func<object, double> _pillQueued = null!;
    private static Func<object, double> _dashQueued = null!;
    private static Action<object, double> _setExitHeld = null!;
    // False when an order can't be followed to its end. Auto then never takes over from one.
    private static bool _tracking;

    // False when the game has no Tactical Pause or the hook failed, so the panel can say so.
    public static bool PauseActive { get; private set; }

    public static void Apply(Harmony harmony)
    {
        var screen = typeof(BattleScreen);
        _screenAuto = AccessTools.FieldRefAccess<BattleScreen, bool>("_auto");
        _script = FieldGetter<BattleScreen, object?>(screen, "_script");
        _session = FieldGetter<BattleScreen, CombatSession?>(screen, "_session");
        BindEngine();
        var build = AccessTools.Method(screen, "BuildCommand", new[] { typeof(CombatSession) })
            ?? throw new MissingMethodException(screen.FullName, "BuildCommand");
        harmony.Patch(build, postfix: new HarmonyMethod(typeof(AutoHandoff), nameof(BuildCommandPostfix)));

        var canPlan = AccessTools.PropertyGetter(screen, "CanPlan");
        var enabled = AccessTools.PropertyGetter(screen, "TacticalEnabled");
        if (!_tracking || canPlan == null || enabled == null)
        {
            return;
        }
        _tacticalEnabled = AccessTools.MethodDelegate<Func<BattleScreen, bool>>(enabled);
        harmony.Patch(canPlan, postfix: new HarmonyMethod(typeof(AutoHandoff), nameof(CanPlanPostfix)));
        PauseActive = true;
    }

    internal static void BindEngine()
    {
        _tracking = false;
        var tactic = AccessTools.Property(typeof(CombatCommand), "Tactic");
        if (tactic == null)
        {
            return;
        }
        _tactic = PropertyGetter<CombatCommand, object?>(typeof(CombatCommand), "Tactic");
        try
        {
            BindTracking(tactic.PropertyType);
            _tracking = true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_TACTICAL_BIND_ERR: " + ex.Message);
        }
    }

    private static void BindTracking(Type order)
    {
        if (!StageAccess.EnsureBound())
        {
            throw new InvalidOperationException(StageAccess.BindError);
        }
        var unit = StageAccess.UnitStateType!;
        _pendingTactic = FieldGetter<CombatWorld, object?>(typeof(CombatWorld), "_pendingTactic");
        _step = FieldGetter<CombatWorld, int>(typeof(CombatWorld), "_step");
        _player = FieldGetter<CombatWorld, object?>(typeof(CombatWorld), "_player");
        _queued = PropertyGetter<object, double[]>(unit, "Queued");
        _pillQueued = PropertyGetter<object, double>(unit, "PillQueued");
        _dashQueued = PropertyGetter<object, double>(unit, "DashQueued");
        _setExitHeld = StageAccess.PropSetter<double>(unit, "ExitHeld");
        var slot = PropertyGetter<object, int?>(order, "Slot");
        var pill = PropertyGetter<object, int?>(order, "Pill");
        _hasOrder = o => slot(o).HasValue || pill(o).HasValue;
    }

    private static void CanPlanPostfix(BattleScreen __instance, ref bool __result)
    {
        if (!__result && ModConfig.Current.TacticalPauseInAuto && _screenAuto(__instance)
            && _session(__instance)?.PlayerId != null && _script(__instance) == null)
        {
            __result = _tacticalEnabled!(__instance);
        }
    }

    private static void BuildCommandPostfix(BattleScreen __instance, CombatSession session, ref CombatCommand __result)
    {
        if (session.PlayerId == null || _script(__instance) != null)
        {
            return;
        }
        var cfg = ModConfig.Current;
        __result = Step(States.GetOrCreateValue(session.World), session.World, __result,
            ref _screenAuto(__instance), cfg.Enabled && cfg.AutoStartInBattle);
    }

    internal static CombatCommand Step(State state, CombatWorld world, CombatCommand command, ref bool auto, bool autoStart)
    {
        if (_tactic?.Invoke(command) is { } order)
        {
            bool start = autoStart && !state.Started;
            state.Started |= start;
            if (!_tracking)
            {
                return command;
            }
            if (!_hasOrder(order))
            {
                // The engine drops switches it hasn't read yet when a pause ends, so send auto again.
                auto |= start;
                return auto ? command with { Auto = true } : command;
            }
            if (auto || start)
            {
                state.Resume = true;
            }
            state.OrderStep = _step(world);
            auto = false;
            return command with { Auto = false };
        }
        if (command.Auto.HasValue)
        {
            state.Started = true;
            state.Resume = false;
            return command;
        }
        if (auto)
        {
            // The beast arena shows auto as on from the start, but the engine still has to be told.
            bool tell = autoStart && !state.Started;
            state.Started = true;
            return tell ? command with { Auto = true } : command;
        }
        if (state.Resume && _player(world) is { } me)
        {
            // Under manual control, standing in an exit means leaving. The player only ordered a move.
            _setExitHeld(me, 0.0);
        }
        if ((autoStart && !state.Started) || (state.Resume && Carried(state, world)))
        {
            state.Started = true;
            state.Resume = false;
            auto = true;
            return command with { Auto = true };
        }
        return command;
    }

    // Frames are shorter than engine steps, so an order can still be unread a few frames after it was sent.
    private static bool Carried(State state, CombatWorld world)
    {
        if (_step(world) <= state.OrderStep || _pendingTactic(world) != null)
        {
            return false;
        }
        return _player(world) is not { } me || !StageAccess.InPlay(me)
            || (StageAccess.Phase(me) == (int)CastPhase.None && StageAccess.Charging(me) == null
                && _pillQueued(me) <= 0.0 && _dashQueued(me) <= 0.0 && _queued(me).All(left => left <= 0.0));
    }

    private static Func<TOwner, T> FieldGetter<TOwner, T>(Type type, string name) =>
        Getter<TOwner, T>(type, owner => Expression.Field(owner,
            AccessTools.Field(type, name) ?? throw new MissingFieldException(type.FullName, name)));

    private static Func<TOwner, T> PropertyGetter<TOwner, T>(Type type, string name) =>
        Getter<TOwner, T>(type, owner => Expression.Property(owner,
            AccessTools.Property(type, name) ?? throw new MissingMemberException(type.FullName, name)));

    private static Func<TOwner, T> Getter<TOwner, T>(Type type, Func<Expression, Expression> member)
    {
        var p = Expression.Parameter(typeof(TOwner), "o");
        Expression owner = typeof(TOwner) == type ? p : Expression.Convert(p, type);
        return Expression.Lambda<Func<TOwner, T>>(Expression.Convert(member(owner), typeof(T)), p).Compile();
    }
}
