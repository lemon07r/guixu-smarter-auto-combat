using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace GuixuWorkshopUploader;

internal static class Program
{
    private static int Main(string[] args)
    {
        bool json = args.Contains("--json", StringComparer.Ordinal);
        try
        {
            return Run(args, json);
        }
        catch (Exception ex)
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { ok = false, error = ex.Message }));
            }
            else
            {
                Console.Error.WriteLine("Error: " + ex.Message);
            }
            return 1;
        }
    }

    private static int Run(string[] args, bool json)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help")
        {
            PrintUsage();
            return 0;
        }

        string cmd = args[0].StartsWith("--", StringComparison.Ordinal) ? "upload" : args[0].ToLowerInvariant();
        int startIdx = args[0].StartsWith("--", StringComparison.Ordinal) ? 0 : 1;

        var opts = ParseOptions(args, startIdx);
        SteamUgcClient.ConfigureLibraryResolver(opts.GetValueOrDefault("steam-lib"));

        return cmd switch
        {
            "validate" => RunValidate(opts, json),
            "pack" => RunPack(opts, json),
            "status" => RunStatus(opts, json),
            "upload" => RunUpload(opts, json),
            "describe" => RunDescribe(opts, json),
            _ => throw new ArgumentException($"Unknown subcommand '{cmd}'. Use validate, pack, status, upload, or describe.")
        };
    }

    private static int RunValidate(Dictionary<string, string?> opts, bool json)
    {
        string modDir = Path.GetFullPath(opts.GetValueOrDefault("mod-dir") ?? ".");
        var manifest = ModStager.LoadManifest(modDir);
        var report = ModStager.Validate(modDir, manifest, opts.GetValueOrDefault("preview"));

        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                ok = report.Ok,
                modId = manifest.Id,
                version = manifest.Version,
                workshopId = manifest.WorkshopId,
                hasCode = report.HasCode,
                preview = report.PreviewPath,
                errors = report.Errors,
                warnings = report.Warnings
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        else
        {
            Console.WriteLine($"Mod: {manifest.Id} v{manifest.Version} ({manifest.NameEn ?? manifest.Name})");
            foreach (string w in report.Warnings) Console.WriteLine("  WARN: " + w);
            foreach (string e in report.Errors) Console.Error.WriteLine("  ERR : " + e);
            Console.WriteLine(report.Ok ? "Preflight PASSED." : "Preflight FAILED.");
        }
        return report.Ok ? 0 : 2;
    }

    private static int RunPack(Dictionary<string, string?> opts, bool json)
    {
        string modDir = Path.GetFullPath(opts.GetValueOrDefault("mod-dir") ?? ".");
        string outDir = Path.GetFullPath(opts.GetValueOrDefault("out") ?? "./dist");
        var manifest = ModStager.LoadManifest(modDir);
        var report = ModStager.Validate(modDir, manifest, opts.GetValueOrDefault("preview"));
        if (!report.Ok)
        {
            throw new InvalidOperationException(string.Join(" | ", report.Errors));
        }

        string zipPath = ModStager.Pack(modDir, manifest, outDir);
        long bytes = new FileInfo(zipPath).Length;
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(new { ok = true, zipPath, bytes, modId = manifest.Id, version = manifest.Version }));
        }
        else
        {
            Console.WriteLine($"Packed: {zipPath} ({bytes} bytes)");
        }
        return 0;
    }

    private static int RunStatus(Dictionary<string, string?> opts, bool json)
    {
        string? lib = SteamUgcClient.FindLibraryPath();
        var conn = SteamUgcClient.Connect();
        if (!conn.Ok)
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { ok = false, steamLib = lib, error = conn.Error }));
            }
            else
            {
                Console.Error.WriteLine($"Steam disconnected (lib={lib ?? "not found"}): {conn.Error}");
            }
            return 3;
        }

        try
        {
            object? itemInfo = null;
            if (opts.TryGetValue("workshop-id", out string? widStr) && ulong.TryParse(widStr, out ulong wid) && wid > 0)
            {
                var q = SteamUgcClient.QueryItem(wid);
                itemInfo = new { workshopId = wid.ToString(), ok = q.Ok, title = q.Title, subscriptions = q.Subscriptions, visibility = q.Visibility, error = q.Error };
            }

            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { ok = true, appId = SteamUgcClient.AppId, steamLib = lib, steamId = conn.SteamId.ToString(), persona = conn.PersonaName, item = itemInfo }, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                Console.WriteLine($"Steam Connected: {conn.PersonaName} ({conn.SteamId}) | AppID {SteamUgcClient.AppId} | lib={lib}");
                if (itemInfo != null) Console.WriteLine("Item: " + JsonSerializer.Serialize(itemInfo));
            }
            return 0;
        }
        finally
        {
            SteamUgcClient.Disconnect();
        }
    }

    private static int RunUpload(Dictionary<string, string?> opts, bool json)
    {
        string modDir = Path.GetFullPath(opts.GetValueOrDefault("mod-dir") ?? ".");
        var manifest = ModStager.LoadManifest(modDir);
        var report = ModStager.Validate(modDir, manifest, opts.GetValueOrDefault("preview"));
        if (!report.Ok)
        {
            throw new InvalidOperationException(string.Join(" | ", report.Errors));
        }

        bool create = opts.ContainsKey("create");
        string? widRaw = opts.GetValueOrDefault("workshop-id") ?? manifest.WorkshopId;
        ulong? existingId = null;
        if (!string.IsNullOrWhiteSpace(widRaw))
        {
            if (!ulong.TryParse(widRaw.Trim(), out ulong parsed) || parsed == 0)
            {
                throw new ArgumentException($"Invalid workshopId '{widRaw}'.");
            }
            existingId = parsed;
        }
        if (!existingId.HasValue && !create)
        {
            throw new InvalidOperationException("No workshopId in mod.json or --workshop-id. Pass --create to publish a new Workshop item.");
        }

        string title = opts.GetValueOrDefault("title")
            ?? ResolveDefaultTitle(manifest);
        string description = ReadTextOrOption(opts, "description", "description-file") ?? manifest.Description ?? "";
        string changeNote = ReadTextOrOption(opts, "change-note", "change-note-file") ?? $"Release {manifest.Version}".Trim();
        string language = opts.GetValueOrDefault("language") ?? "english";

        int visibility = existingId.HasValue ? -1 : 0; // preserve on update, public on create
        if (opts.TryGetValue("visibility", out string? vis) && vis != null)
        {
            visibility = vis.ToLowerInvariant() switch
            {
                "public" => 0,
                "friends" => 1,
                "private" => 2,
                "unlisted" => 3,
                _ => throw new ArgumentException($"Invalid --visibility '{vis}'. Use public|friends|private|unlisted.")
            };
        }

        var tags = new List<string>();
        if (opts.TryGetValue("tags", out string? rawTags) && !string.IsNullOrWhiteSpace(rawTags))
        {
            foreach (string t in rawTags.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!ModStager.ValidTags.Contains(t))
                {
                    throw new ArgumentException($"Unknown tag '{t}'. Valid tags: {string.Join(", ", ModStager.ValidTags)}");
                }
                if (!tags.Contains(t, StringComparer.Ordinal)) tags.Add(t);
            }
        }
        if (report.HasCode && !tags.Contains("Code", StringComparer.Ordinal))
        {
            tags.Add("Code");
        }

        var kv = new List<(string, string)>
        {
            ("modId", manifest.Id),
            ("author", manifest.Author ?? ""),
            ("gameVersion", manifest.GameVersion ?? "")
        };
        var deps = (manifest.Dependencies ?? Array.Empty<ModDependency>())
            .Select(d => ulong.TryParse(d.WorkshopId, out ulong did) ? did : 0)
            .Where(did => did > 0)
            .ToArray();

        string stagedDir = ModStager.Stage(modDir, manifest.Id);
        bool dryRun = opts.ContainsKey("dry-run");
        if (dryRun)
        {
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    ok = true,
                    dryRun = true,
                    mode = existingId.HasValue ? "update" : "create",
                    workshopId = existingId?.ToString() ?? "",
                    modId = manifest.Id,
                    title,
                    language,
                    visibility,
                    tags,
                    stagedDir,
                    preview = report.PreviewPath,
                    keyValues = kv.ToDictionary(x => x.Item1, x => x.Item2)
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                Console.WriteLine($"[DRY-RUN] {(existingId.HasValue ? "Update " + existingId : "Create new")} | title='{title}' | tags=[{string.Join(",", tags)}] | staged={stagedDir}");
            }
            return 0;
        }

        var conn = SteamUgcClient.Connect();
        if (!conn.Ok)
        {
            throw new InvalidOperationException(conn.Error);
        }
        try
        {
            var res = SteamUgcClient.Publish(
                existingId, title, description, language, visibility,
                tags, stagedDir, report.PreviewPath!, kv, changeNote, deps);

            if (!res.Ok)
            {
                string idNote = res.PublishedFileId != 0 ? $" [publishedFileId={res.PublishedFileId}]" : "";
                string extra = res.NeedsLegalAgreement ? " (User must accept Steam Workshop Legal Agreement)" : "";
                throw new InvalidOperationException(res.Error + idNote + extra);
            }

            if (!opts.ContainsKey("no-write-manifest") &&
                !string.Equals(manifest.WorkshopId?.Trim(), res.PublishedFileId.ToString(), StringComparison.Ordinal))
            {
                ModStager.WriteWorkshopId(modDir, res.PublishedFileId);
            }

            string url = $"https://steamcommunity.com/sharedfiles/filedetails/?id={res.PublishedFileId}";
            if (json)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    ok = true,
                    publishedFileId = res.PublishedFileId.ToString(),
                    url,
                    needsLegalAgreement = res.NeedsLegalAgreement
                }, new JsonSerializerOptions { WriteIndented = true }));
            }
            else
            {
                Console.WriteLine($"Published successfully: {url}");
            }
            return 0;
        }
        finally
        {
            SteamUgcClient.Disconnect();
        }
    }

    private static int RunDescribe(Dictionary<string, string?> opts, bool json)
    {
        var manifest = ModStager.LoadManifest(Path.GetFullPath(opts.GetValueOrDefault("mod-dir") ?? "."));
        if (!ulong.TryParse(opts.GetValueOrDefault("workshop-id") ?? manifest.WorkshopId, out ulong id) || id == 0)
        {
            throw new InvalidOperationException("No valid workshopId in mod.json or --workshop-id.");
        }
        string? description = ReadTextOrOption(opts, "description", "description-file");
        if (string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException("Pass --description or --description-file.");
        }
        int bytes = Encoding.UTF8.GetByteCount(description);
        if (bytes >= 8000)
        {
            throw new InvalidOperationException($"Description is {bytes} bytes; Steam allows fewer than 8000.");
        }

        bool dryRun = opts.ContainsKey("dry-run");
        if (!dryRun)
        {
            var conn = SteamUgcClient.Connect();
            if (!conn.Ok)
            {
                throw new InvalidOperationException(conn.Error);
            }
            try
            {
                var res = SteamUgcClient.UpdateDescription(id, description, opts.GetValueOrDefault("language") ?? "english");
                if (!res.Ok)
                {
                    throw new InvalidOperationException(res.Error);
                }
            }
            finally
            {
                SteamUgcClient.Disconnect();
            }
        }
        Console.WriteLine(json
            ? JsonSerializer.Serialize(new { ok = true, dryRun, workshopId = id.ToString(), bytes })
            : $"{(dryRun ? "[DRY-RUN] Would update" : "Updated")} description of {id} ({bytes} bytes)");
        return 0;
    }

    private static string ResolveDefaultTitle(ModManifest manifest)
    {
        bool hasEn = !string.IsNullOrWhiteSpace(manifest.NameEn);
        bool hasName = !string.IsNullOrWhiteSpace(manifest.Name);
        if (hasEn && hasName && !string.Equals(manifest.NameEn, manifest.Name, StringComparison.Ordinal))
        {
            return $"{manifest.Name} / {manifest.NameEn}";
        }
        return hasEn ? manifest.NameEn! : manifest.Name;
    }

    private static string? ReadTextOrOption(Dictionary<string, string?> opts, string key, string fileKey)
    {
        if (opts.TryGetValue(fileKey, out string? file) && !string.IsNullOrWhiteSpace(file))
        {
            return File.ReadAllText(Path.GetFullPath(file), Encoding.UTF8);
        }
        return opts.GetValueOrDefault(key);
    }

    private static Dictionary<string, string?> ParseOptions(string[] args, int start)
    {
        var dict = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (int i = start; i < args.Length; i++)
        {
            string a = args[i];
            if (!a.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }
            string key = a.Substring(2);
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
            {
                dict[key] = args[++i];
            }
            else
            {
                dict[key] = null;
            }
        }
        return dict;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
Guixu Workshop Uploader CLI (AppID 5264930)
Usage:
  guixu-workshop validate --mod-dir <dir> [--json]
  guixu-workshop pack     --mod-dir <dir> [--out <dir>] [--json]
  guixu-workshop status   [--workshop-id <id>] [--steam-lib <path>] [--json]
  guixu-workshop upload   --mod-dir <dir> [--workshop-id <id> | --create]
                          [--title <t>] [--description <d> | --description-file <f>]
                          [--change-note <n> | --change-note-file <f>]
                          [--tags <t1,t2>] [--visibility public|friends|private|unlisted]
                          [--language english|schinese] [--preview <png>]
                          [--no-write-manifest] [--dry-run] [--json]
  guixu-workshop describe --mod-dir <dir> --description-file <f> [--language <l>] [--dry-run] [--json]
""");
    }
}
