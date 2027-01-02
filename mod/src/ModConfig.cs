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

    [JsonPropertyName("tacticalPauseInAuto")]
    public bool TacticalPauseInAuto { get; set; } = false;

    [JsonPropertyName("usePills")]
    public bool UsePills { get; set; } = true;

    [JsonPropertyName("useTalismans")]
    public bool UseTalismans { get; set; } = true;

    [JsonPropertyName("allowAutoFlee")]
    public bool AllowAutoFlee { get; set; } = false;

    [JsonPropertyName("autoTame")]
    public bool AutoTame { get; set; } = false;

    [JsonPropertyName("autoChat")]
    public bool AutoChat { get; set; } = false;

    [JsonPropertyName("revealTreasureCaches")]
    public bool RevealTreasureCaches { get; set; } = false;

    [JsonPropertyName("autoPet")]
    public bool AutoPet { get; set; } = false;

    [JsonPropertyName("autoCollectBeastBasket")]
    public bool AutoCollectBeastBasket { get; set; } = false;

    [JsonPropertyName("petCareReminders")]
    public bool PetCareReminders { get; set; } = true;

    [JsonPropertyName("smartPetAi")]
    public bool SmartPetAi { get; set; } = true;

    [JsonPropertyName("smartAllyAi")]
    public bool SmartAllyAi { get; set; } = false;

    // "off" | "trash" (only fights judged easy at the start) | "always".
    [JsonPropertyName("economyMode")]
    public string EconomyMode { get; set; } = Economy.Off;

    // "off" | "trash" (only fights judged easy at the start) | "always".
    [JsonPropertyName("manaEconomyMode")]
    public string ManaEconomyMode { get; set; } = Economy.Off;

    // Economy is lifted for the rest of the fight once HP falls to this percent. 75 = the game's light-wound line,
    // so economy never holds back while a wound is at stake; lower values also hold pills longer.
    [JsonPropertyName("economyLiftHpPct")]
    public int EconomyLiftHpPct { get; set; } = 75;

    [JsonPropertyName("hotkey")]
    public string Hotkey { get; set; } = "F8";

    public static void Load(string modRoot)
    {
        ConfigPath = Path.Combine(modRoot, "config.json");
        _unreadable = false;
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
                    parsed.EconomyMode = Economy.Normalize(parsed.EconomyMode);
                    parsed.ManaEconomyMode = Economy.Normalize(parsed.ManaEconomyMode);
                    parsed.EconomyLiftHpPct = Math.Clamp(parsed.EconomyLiftHpPct, 0, 100);
                    Current = parsed;
                    return;
                }
                throw new System.Text.Json.JsonException("config.json is empty");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CONFIG_LOAD_ERROR: " + ex.Message);
            _unreadable = true;
        }

        Current = new ModConfig();
        Save();
    }

    private static bool _unreadable;

    // An unreadable config.json is never overwritten until a copy exists for the player to repair.
    private static bool KeepUnreadable()
    {
        if (!_unreadable) return true;
        try
        {
            File.Copy(ConfigPath!, ConfigPath + ".bad", overwrite: true);
            _unreadable = false;
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CONFIG_BACKUP_ERROR: " + ex.Message);
            return false;
        }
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
            if (!KeepUnreadable()) return;
            File.WriteAllText(ConfigPath, json, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Console.WriteLine("GUIXU_SMARTER_AUTO_CONFIG_SAVE_ERROR: " + ex.Message);
        }
    }
}
