using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Godot;
using Guixu.Stage.Combat;
using Xgame.Application.Society;
using Xgame.Domain.World;
using Xgame.GodotPresentation.Ui;
using Expression = System.Linq.Expressions.Expression;

namespace SmarterAutoCombat;

// The Workshop ships one DLL to both the default branch and bugbeta. Game members whose signature differs between them
// are looked up at runtime here; a direct call throws MissingMethodException on the other branch.
internal static class GameCompat
{
    private static readonly MethodInfo? GoldenMethod = Find(typeof(InkSkin), "Golden", typeof(Button));

    private static readonly MethodInfo? RecordGiftMethod = Find(typeof(InteractionOutcomeService), "RecordGift",
        typeof(RelationLedger), typeof(MessageLedger), typeof(WorldDate), typeof(string), typeof(WorldCharacter),
        typeof(string), typeof(int), typeof(string), typeof(WorldCharacter));

    public static bool CanRecordGift => RecordGiftMethod != null;

    public static void Golden(Button button)
    {
        if (GoldenMethod == null)
        {
            InkSkin.VenueButton(button);
            return;
        }
        Call(GoldenMethod, null, button);
    }

    public static void RecordGift(
        InteractionOutcomeService outcomes,
        RelationLedger relations,
        MessageLedger messages,
        WorldDate at,
        string actorId,
        WorldCharacter target,
        string itemId,
        int worldSeed,
        string playerId,
        WorldCharacter actor) =>
        Call(RecordGiftMethod ?? throw new MissingMethodException(nameof(InteractionOutcomeService), "RecordGift"),
            outcomes, relations, messages, at, actorId, target, itemId, worldSeed, playerId, actor);

    // Brains.Shining returns an int bit mask on older builds and a SlotMask struct on 2.2.x. -1 means no slot.
    public static int FirstSlot<T>(T mask) where T : struct => SlotReader<T>.First(mask);

    public static readonly Func<CombatCommand, int> HeldSlot = BuildHeldSlot();

    private static Func<CombatCommand, int> BuildHeldSlot()
    {
        var command = Expression.Parameter(typeof(CombatCommand));
        var mask = Expression.Property(command, "HeldSlots");
        return Expression.Lambda<Func<CombatCommand, int>>(Expression.Call(typeof(GameCompat), nameof(FirstSlot), new[] { mask.Type }, mask), command).Compile();
    }

    private static class SlotReader<T> where T : struct
    {
        public static readonly Func<T, int> First = Build();

        private static Func<T, int> Build()
        {
            if (typeof(T) == typeof(int))
            {
                Func<int, int> first = bits => bits == 0 ? -1 : BitOperations.TrailingZeroCount((uint)bits);
                return (Func<T, int>)(object)first;
            }
            var mask = Expression.Parameter(typeof(T));
            return Expression.Lambda<Func<T, int>>(Expression.Property(mask, "FirstSlot"), mask).Compile();
        }
    }

    // Matches the leading parameters; anything a build adds after them must be optional.
    private static MethodInfo? Find(Type type, string name, params Type[] leading) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance).FirstOrDefault(method =>
        {
            var parameters = method.GetParameters();
            return method.Name == name
                && parameters.Length >= leading.Length
                && parameters.Take(leading.Length).Select(p => p.ParameterType).SequenceEqual(leading)
                && parameters.Skip(leading.Length).All(p => p.HasDefaultValue);
        });

    private static void Call(MethodInfo method, object? target, params object?[] args) =>
        method.Invoke(target, BindingFlags.DoNotWrapExceptions, null,
            args.Concat(method.GetParameters().Skip(args.Length).Select(p => p.DefaultValue)).ToArray(), null);
}
