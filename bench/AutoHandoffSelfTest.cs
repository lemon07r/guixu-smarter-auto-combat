using System;
using System.Collections.Generic;
using System.Linq;
using Guixu.Stage.Combat;
using HarmonyLib;
using SmarterAutoCombat;

namespace SmarterAutoBench;

internal static partial class Program
{
    private const double Frame = 1.0 / 144.0;

    private sealed class ScreenDouble
    {
        public readonly CombatWorld World;
        public readonly AutoHandoff.State State = new();
        public readonly List<CombatEvent> Events = new();
        public bool Auto;
        public bool AutoStart;

        public ScreenDouble(CombatSetup setup) => World = new CombatWorld(setup);

        // What the engine is really doing, whatever the screen shows.
        public bool EngineAuto => (bool)AccessTools.Field(typeof(CombatWorld), "_auto").GetValue(World)!;
        public object Unit => AccessTools.Field(typeof(CombatWorld), "_player").GetValue(World)!;
        public double Get(string name) => (double)AccessTools.Property(Unit.GetType(), name).GetValue(Unit)!;
        public void Set(string name, double value) => AccessTools.Property(Unit.GetType(), name).SetValue(Unit, value);

        public void Send(CombatCommand command)
        {
            if (command.Auto is { } on)
            {
                Auto = on;
            }
            World.Advance(Frame, AutoHandoff.Step(State, World, command, ref Auto, AutoStart));
            Events.AddRange(World.DrainEvents());
        }

        public void Idle(double seconds, Func<bool>? until = null)
        {
            for (double t = 0; t < seconds && World.Status == CombatStatus.Running && until?.Invoke() != true; t += Frame)
            {
                Send(CombatCommand.None);
            }
        }
    }

    private static void RunAutoHandoffSelfTests(Func<CombatSetup> begin, Action<string, Func<(bool Passed, string Reason)>> check)
    {
        AutoHandoff.BindEngine();
        string player = begin().Units.Single(u => u.IsPlayer).Id;
        UnitView Me(ScreenDouble s) => s.World.Snapshot.Units.Single(u => u.Id == player);
        List<string> Casts(ScreenDouble s) => s.Events.Where(e => e.Kind == CombatEventKind.Cast && e.Source == player).Select(e => e.Skill!).ToList();
        string Hits(ScreenDouble s) => string.Join("|", s.Events.Where(e => e.Source == player && e.Kind is CombatEventKind.Cast or CombatEventKind.Damaged).Take(2).Select(e => $"{e.Kind} {e.Skill} {e.Target} {e.Amount}"));
        var skills = begin().Units.Single(u => u.IsPlayer);
        string foe = begin().Units.First(u => u.Team != skills.Team).Id;

        // A ready skill the player can order without waiting, with the aim the engine asks for.
        (int Slot, TacticalOrder Order)? Ready(CombatWorld world, Func<int, bool> want)
        {
            for (int i = 0; world.PreviewTacticalSkill(i) is { } look; i++)
            {
                if (!want(i) || look.Refusal.HasValue || look.Aim == TacticalAim.Manual)
                {
                    continue;
                }
                var at = world.Snapshot.Units.Single(u => u.Id == foe).Position;
                TacticalPoint? point = look.Aim switch
                {
                    TacticalAim.Enemy => new TacticalPoint(at, foe),
                    TacticalAim.Ground => new TacticalPoint(at),
                    TacticalAim.Direction => new TacticalPoint(new Spot(1, 0), Direction: true),
                    _ => null
                };
                return (i, new TacticalOrder(Slot: i, Point: point));
            }
            return null;
        }
        CombatCommand Order(TacticalOrder order) => CombatCommand.None with { Tactic = order };

        check("auto-start starts auto once and respects turning it off", () =>
        {
            var s = new ScreenDouble(begin()) { AutoStart = true };
            s.Idle(0.5);
            bool started = s.Auto;
            s.Send(CombatCommand.None with { Auto = false });
            s.Idle(1.0);
            return (started && !s.Auto, $"started {started}, still on after turning off {s.Auto}");
        });
        check("pausing before the first tick keeps the planned move, then auto starts", () =>
        {
            var s = new ScreenDouble(begin()) { AutoStart = true };
            var plan = Ready(s.World, _ => true)!.Value;
            s.Send(Order(plan.Order));
            s.Idle(5.0, () => s.Auto);
            int first = Casts(s).Count;
            return (first == 1 && Casts(s)[0] == skills.Spec.Skills[plan.Slot] && s.Auto, $"{first} planned cast(s) of {Casts(s).FirstOrDefault()}, auto {s.Auto}");
        });
        check("resuming without an order just starts auto", () =>
        {
            var s = new ScreenDouble(begin()) { AutoStart = true };
            s.Send(Order(new TacticalOrder()));
            s.Idle(0.5);
            return (s.Auto && s.EngineAuto && !s.State.Resume, $"auto {s.Auto}, engine {s.EngineAuto}");
        });
        check("a pause before the engine has read auto doesn't lose it", () =>
        {
            var s = new ScreenDouble(begin()) { AutoStart = true };
            s.Send(CombatCommand.None);
            bool unread = s.Auto && !s.EngineAuto;
            s.Send(Order(new TacticalOrder()));
            s.Idle(0.5);
            return (unread && s.EngineAuto, $"unread first {unread}, engine {s.EngineAuto}");
        });
        check("auto-start reaches the engine when the screen already shows auto (beast arena)", () =>
        {
            var s = new ScreenDouble(begin()) { AutoStart = true, Auto = true };
            s.Idle(0.5);
            return (s.EngineAuto, $"engine {s.EngineAuto}");
        });
        check("an order never counts as standing in an exit, and a buffered dash still happens", () =>
        {
            var s = new ScreenDouble(begin()) { Auto = true };
            s.World.Advance(Frame, CombatCommand.None with { Auto = true });
            s.Send(Order(Ready(s.World, _ => true)!.Value.Order));
            s.Set("ExitHeld", 0.9);
            s.Send(CombatCommand.None);
            double held = s.Get("ExitHeld");
            bool waited = true;
            s.Idle(4.0, () =>
            {
                s.Set("DashQueued", 0.3);
                waited &= !s.Auto;
                return false;
            });
            s.Set("DashQueued", 0.0);
            s.Idle(2.0, () => s.Auto);
            return (held < 0.1 && waited && s.Auto, $"held {held}, waited {waited}, auto back {s.Auto}");
        });
        check("each order during auto is carried out once, at the manual price, then auto resumes", () =>
        {
            var notes = new List<string>();
            bool ok = true;
            int tried = 0;
            for (int slot = 0; slot < 12; slot++)
            {
                (int Casts, double Focus, bool Back, string Did)? Run(bool vanilla)
                {
                    var s = new ScreenDouble(begin()) { Auto = true };
                    s.World.Advance(Frame, CombatCommand.None with { Auto = true });
                    (int Slot, TacticalOrder Order)? plan = null;
                    s.Idle(20.0, () => (plan = Ready(s.World, i => i == slot)) != null && Me(s).Casting == null);
                    if (plan == null || s.World.Status != CombatStatus.Running)
                    {
                        return null;
                    }
                    s.Events.Clear();
                    if (vanilla)
                    {
                        s.Auto = false;
                        s.World.Advance(Frame, Order(plan.Value.Order) with { Auto = false });
                        s.Events.AddRange(s.World.DrainEvents());
                    }
                    else
                    {
                        s.Send(Order(plan.Value.Order));
                    }
                    double focus = double.NaN;
                    s.Idle(4.0, () =>
                    {
                        if (double.IsNaN(focus) && Casts(s).Count > 0)
                        {
                            focus = Me(s).Focus;
                        }
                        return s.Auto;
                    });
                    return (Casts(s).Count, focus, s.Auto, $"{Casts(s).FirstOrDefault() == skills.Spec.Skills[slot]} {Hits(s)}");
                }
                if (Run(false) is not { } mod || Run(true) is not { } manual)
                {
                    continue;
                }
                tried++;
                bool good = mod.Casts == manual.Casts && mod.Casts == 1 && mod.Focus.Equals(manual.Focus) && mod.Back && mod.Did == manual.Did && mod.Did.StartsWith("True");
                ok &= good;
                notes.Add($"#{slot} {mod.Casts}/{manual.Casts} focus {mod.Focus}/{manual.Focus} {mod.Did}{(good ? "" : " BAD")}");
            }
            return (ok && tried >= 4, $"{tried} slots: {string.Join("; ", notes)}");
        });
        check("an ordered pill is taken once, even with pills turned off for auto", () =>
        {
            var s = new ScreenDouble(begin()) { Auto = true };
            s.World.Advance(Frame, CombatCommand.None with { Auto = true });
            bool saved = ModConfig.Current.UsePills;
            try
            {
                ModConfig.Current.UsePills = false;
                s.Idle(6.0);
                int before = Me(s).PillsTaken;
                s.Send(Order(new TacticalOrder(Pill: 0)));
                s.Idle(4.0, () => s.Auto);
                int after = Me(s).PillsTaken;
                s.Idle(2.0);
                return (after == before + 1 && Me(s).PillsTaken == after && s.Auto, $"{before} -> {after}, auto {s.Auto}");
            }
            finally
            {
                ModConfig.Current.UsePills = saved;
            }
        });
        check("an order the engine refuses gives control back to auto", () =>
        {
            var s = new ScreenDouble(begin()) { Auto = true };
            s.World.Advance(Frame, CombatCommand.None with { Auto = true });
            int slot = Enumerable.Range(0, 12).First(i => s.World.PreviewTacticalSkill(i)?.Aim == TacticalAim.Enemy
                || s.World.PreviewTacticalSkill(i)?.Aim == TacticalAim.Ground);
            s.Send(Order(new TacticalOrder(Slot: slot, Point: new TacticalPoint(new Spot(0, 0), "nobody", Direction: true))));
            bool manual = !s.Auto;
            s.Idle(2.0, () => s.Auto);
            return (manual && s.Auto, $"slot {slot}, manual meanwhile {manual}, auto back {s.Auto}");
        });
        check("turning auto on by hand cancels the handoff", () =>
        {
            var s = new ScreenDouble(begin()) { Auto = true };
            s.World.Advance(Frame, CombatCommand.None with { Auto = true });
            s.Send(Order(Ready(s.World, _ => true)!.Value.Order));
            s.Send(CombatCommand.None with { Auto = true });
            s.Send(CombatCommand.None with { Auto = false });
            s.Idle(3.0);
            return (!s.Auto, $"auto {s.Auto}");
        });
    }
}
