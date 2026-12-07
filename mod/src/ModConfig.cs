using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmarterAutoCombat;

public sealed class ModConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static ModConfig Current { get; private set; } = new();
    public static string? ConfigPath { get; private set; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; } = true;

    [JsonPropertyName("autoStartInBattle")]
    public bool AutoStartInBattle { get; set; } = false;

    [JsonPropertyName("usePills")]
    public bool UsePills { get; set; } = true;

    [JsonPropertyName("useTalismans")]
    public bool UseTalismans { get; set; } = true;

    [JsonPropertyName("allowAutoFlee")]
    public bool AllowAutoFlee { get; set; } = false;

    [JsonPropertyName("autoTame")]
    public bool AutoTame { get; set; } = false;

    [JsonPropertyName("hotkey")]
    public string Hotkey { get; set; } = "F8";

    public static void Load(string modRoot)
    {
        ConfigPath = Path.Combine(modRoot, "config.json");
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<ModConfig>(json, JsonOptions);
                if (parsed != null)
                {
                    if (string.IsNullOrWhiteSpace(parsed.Hotkey))
                    {
                        parsed.Hotkey = "F8";
                    }
                    Current = parsed;
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CONFIG_LOAD_ERROR: " + ex.Message);
        }

        Current = new ModConfig();
        Save();
    }

    public static void Save()
    {
        if (string.IsNullOrEmpty(ConfigPath))
        {
            return;
        }
        try
        {
            var json = JsonSerializer.Serialize(Current, JsonOptions) + "\n";
            File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CONFIG_SAVE_ERROR: " + ex.Message);
        }
    }
}
