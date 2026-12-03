using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GuixuWorkshopUploader;

internal sealed record ModDependency(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("workshopId")] string? WorkshopId = null);

internal sealed record ModManifest
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("nameEn")] public string? NameEn { get; init; }
    [JsonPropertyName("author")] public string? Author { get; init; }
    [JsonPropertyName("version")] public string? Version { get; init; }
    [JsonPropertyName("description")] public string? Description { get; init; }
    [JsonPropertyName("gameVersion")] public string? GameVersion { get; init; }
    [JsonPropertyName("dependencies")] public IReadOnlyList<ModDependency>? Dependencies { get; init; }
    [JsonPropertyName("workshopId")] public string? WorkshopId { get; init; }
}

internal sealed record PreflightReport(
    bool Ok,
    bool HasCode,
    string? PreviewPath,
    IReadOnlyList<string> Errors,
    IReadOnlyList<string> Warnings);

internal static class ModStager
{
    private static readonly Regex IdPattern = new("^[a-z0-9_]+(\\.[a-z0-9_]+)+$", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
        { ".vscode", "obj", "bin", ".git" };
    private static readonly HashSet<string> SkippedFiles = new(StringComparer.OrdinalIgnoreCase)
        { ".DS_Store", "Thumbs.db" };

    public static readonly IReadOnlySet<string> ValidTags = new HashSet<string>(StringComparer.Ordinal)
    {
        "Items", "Methods", "Arts", "Events", "Places", "People",
        "Assets", "Interface", "Translation", "Balance", "Overhaul", "Code"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public static ModManifest LoadManifest(string modDir)
    {
        string path = Path.Combine(modDir, "mod.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("mod.json not found in " + modDir);
        }
        return JsonSerializer.Deserialize<ModManifest>(File.ReadAllText(path, Encoding.UTF8), JsonOptions)
            ?? throw new InvalidDataException("mod.json is empty or invalid.");
    }

    public static PreflightReport Validate(string modDir, ModManifest manifest, string? previewOverride = null)
    {
        var errors = new List<string>();
        var warnings = new List<string>();

        if (!IdPattern.IsMatch(manifest.Id) || manifest.Id.Length > 64)
        {
            errors.Add($"Invalid mod.json id '{manifest.Id}'. Must match ^[a-z0-9_]+(\\.[a-z0-9_]+)+$ (<= 64 chars).");
        }
        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            errors.Add("mod.json 'name' must not be empty.");
        }
        if (string.IsNullOrWhiteSpace(manifest.Description))
        {
            errors.Add("mod.json 'description' must not be empty.");
        }
        if (string.IsNullOrWhiteSpace(manifest.NameEn))
        {
            warnings.Add("mod.json 'nameEn' is empty (recommended for English Workshop display).");
        }

        string previewPath = previewOverride != null
            ? Path.GetFullPath(previewOverride)
            : Path.Combine(modDir, "preview.png");
        if (!File.Exists(previewPath))
        {
            errors.Add("Preview image not found: " + previewPath);
            previewPath = "";
        }
        else
        {
            long len = new FileInfo(previewPath).Length;
            if (len > 1024 * 1024)
            {
                errors.Add($"Preview image exceeds Steam's 1 MB limit ({len} bytes): {previewPath}");
            }
        }

        string codeDir = Path.Combine(modDir, "code");
        bool hasCode = Directory.Exists(codeDir) && Directory.EnumerateFiles(codeDir, "*.dll").Any();
        if (hasCode)
        {
            warnings.Add("Mod contains code/*.dll; 'Code' tag will be added automatically.");
        }

        return new PreflightReport(errors.Count == 0, hasCode, previewPath.Length > 0 ? previewPath : null, errors, warnings);
    }

    public static bool IsSkipped(string relativePath)
    {
        string[] parts = relativePath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }
        if (SkippedFiles.Contains(parts[^1]))
        {
            return true;
        }
        for (int i = 0; i < parts.Length - 1; i++)
        {
            if (SkippedFolders.Contains(parts[i]))
            {
                return true;
            }
        }
        return false;
    }

    public static string Stage(string modDir, string modId, string? stagingBase = null)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string root = stagingBase ?? Path.Combine(home, ".local", "tmp", "guixu-workshop-stage");
        string dest = Path.Combine(root, modId);
        if (Directory.Exists(dest))
        {
            Directory.Delete(dest, recursive: true);
        }
        Directory.CreateDirectory(dest);

        foreach (string file in Directory.EnumerateFiles(modDir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(modDir, file);
            if (IsSkipped(rel))
            {
                continue;
            }
            string target = Path.Combine(dest, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: true);
        }
        return dest;
    }

    public static string Pack(string modDir, ModManifest manifest, string outDir)
    {
        Directory.CreateDirectory(outDir);
        string ver = string.IsNullOrWhiteSpace(manifest.Version) ? "" : "-" + manifest.Version.Trim();
        string zipPath = Path.GetFullPath(Path.Combine(outDir, $"{manifest.Id}{ver}.zip"));
        if (File.Exists(zipPath))
        {
            File.Delete(zipPath);
        }

        using ZipArchive zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (string file in Directory.EnumerateFiles(modDir, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.Ordinal))
        {
            string rel = Path.GetRelativePath(modDir, file).Replace('\\', '/');
            if (!IsSkipped(rel))
            {
                zip.CreateEntryFromFile(file, manifest.Id + "/" + rel, CompressionLevel.Optimal);
            }
        }
        return zipPath;
    }

    public static void WriteWorkshopId(string modDir, ulong workshopId)
    {
        string path = Path.Combine(modDir, "mod.json");
        JsonObject obj = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8))!.AsObject();
        obj["workshopId"] = workshopId.ToString();
        string formatted = obj.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        File.WriteAllText(path, formatted, new UTF8Encoding(false));
    }
}
