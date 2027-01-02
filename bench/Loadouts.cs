using System;
using System.Collections.Generic;
using System.Linq;
using Xgame.Application.Combat;
using Xgame.Application.Contracts;
using Xgame.Domain.Content;
using Xgame.Domain.World;

namespace SmarterAutoBench;

// Since 2.3.0 a book teaches one move and any learned moves can be combined, so one fixed kit per school is no longer
// representative. Moves are still chosen from real books and stay within the game's five art slots.
internal static partial class Program
{
    private static readonly string[] Loadouts = { "book", "early", "late", "mixed" };

    private static List<BattleBenchKit> BuildKits(IContentCatalog catalog, string loadout)
    {
        var bySchool = BattleBench.Kits(catalog)
            .GroupBy(k => k.Book.Class, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.OrderBy(k => k.Book.Volume).ToArray())
            .ToArray();
        var grade = catalog.CombatMethods.ToDictionary(m => m.Id, m => m.BookGrade, StringComparer.Ordinal);
        string FollowUp(string school) => catalog.CombatMethods.Single(m => m.Id == "method.spell.cross_" + school).Id;
        BattleBenchKit Starter(BattleBenchKit[] books)
        {
            var book = books.First(k => k.Moves.Take(2).All(m => grade[m] == RecipeBookGrade.Yellow));
            return book with { Moves = book.Moves.Take(2).ToArray(), Movement = "", Guard = "", Trait = "" };
        }
        var result = new List<BattleBenchKit>();
        for (int i = 0; i < bySchool.Length; i++)
        {
            var first = bySchool[i][0];
            var last = bySchool[i][^1];
            string school = last.Book.Class;
            string partner = school == "metal" ? "water" : bySchool[(i + 1) % bySchool.Length][0].Book.Class;
            result.Add(loadout switch
            {
                "book" => last,
                // The lowest-grade pair a school teaches, without movement, guard or trait.
                // The lowest-grade pair a school teaches, without movement, guard or trait.
                "early" => Starter(bySchool[i]),
                "late" => last with { Moves = last.Moves.Append(first.Moves[1]).Append(FollowUp(school)).Distinct().ToArray() },
                "mixed" => last with { Moves = last.Moves.Append(bySchool.Single(s => s[0].Book.Class == partner)[0].Moves[1]).Append(FollowUp(partner)).ToArray() },
                _ => throw new ArgumentException($"Unknown loadout: '{loadout}'.")
            });
        }
        CheckCoverage(catalog, result);
        return result;
    }

    // An unknown or unequippable move must fail the run, not quietly become a weaker or repeated scenario.
    private static void CheckCoverage(IContentCatalog catalog, List<BattleBenchKit> kits)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var kit in kits)
        {
            string key = string.Join("+", kit.Moves.OrderBy(m => m, StringComparer.Ordinal));
            if (kit.Moves.Length < 2 || kit.Moves.Length > CombatLoadoutRules.SlotCount || kit.Moves.Distinct().Count() != kit.Moves.Length || !seen.Add(key))
            {
                throw new InvalidOperationException($"Bad loadout for {kit.Book.Class}: {key}");
            }
            var slots = MakeMatchup("coverage", Human(kit, GoldenCore), Human(kit, GoldenCore)).Slots;
            var skills = BattleBench.Begin(slots, BattleBenchMode.Spar, catalog, 1).Session.Setup.Units.Single(u => u.IsPlayer).Spec.Skills
                .Select(id => id.Split('@')[0]).ToArray();
            var missing = kit.Moves.Where(m => !skills.Contains(m)).ToArray();
            if (missing.Length > 0)
            {
                throw new InvalidOperationException($"{kit.Book.Class} enters the fight without {string.Join(", ", missing)}; it has {string.Join(", ", skills)}");
            }
        }
        if (kits.Count != 14)
        {
            throw new InvalidOperationException($"Expected 14 schools, found {kits.Count}.");
        }
    }

    // The early loadout belongs to Qi Refining characters.
    private static Suite ForLoadout(Suite suite, string loadout) => loadout != "early" ? suite : suite with
    {
        Player = new("炼气", 6),
        HumanFoe = suite.Name switch { "mirror" or "cross" => new("炼气", 6), "underdog" => new("炼气", 7), _ => new("炼气", 2) }
    };
}
