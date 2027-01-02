using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace GuixuBench;

// The loader only proves that hooks bind. A game member missing from another build throws later, when the method that
// uses it first runs, so this resolves every member the shipped DLL refers to against each given game build.
internal static class ReferenceCheck
{
    public static bool Run(string modDll, IReadOnlyList<string> gameBins)
    {
        bool ok = gameBins.Count > 0;
        foreach (string gameBin in gameBins)
        {
            using var resolver = new DefaultAssemblyResolver();
            resolver.AddSearchDirectory(gameBin);
            using var module = ModuleDefinition.ReadModule(modDll, new ReaderParameters { AssemblyResolver = resolver });
            var missing = module.GetMemberReferences().Where(m => !m.DeclaringType.IsArray && !Resolves(m)).Select(m => m.FullName)
                .Concat(module.GetTypeReferences().Where(t => !Resolves(t)).Select(t => t.FullName))
                .Distinct().ToList();
            foreach (string name in missing)
            {
                Console.Error.WriteLine("FAIL: missing " + name);
            }
            Console.WriteLine($"{(missing.Count == 0 ? "PASS" : "FAILED")}: game members in {Path.GetFileName(gameBin.TrimEnd('/'))}, missing={missing.Count}");
            ok &= missing.Count == 0;
        }
        return ok;
    }

    private static bool Resolves(MemberReference member)
    {
        try
        {
            return member.Resolve() != null;
        }
        catch (AssemblyResolutionException)
        {
            return false;
        }
    }
}
