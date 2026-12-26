using System.Text.Json;
using System.Text.Json.Serialization;

namespace Unplug;

public sealed class Preset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Monitors that stay on. All others go off.</summary>
    public HashSet<string> On { get; set; } = [];
}

[Flags]
public enum HotkeyMods { None = 0, Alt = 1, Ctrl = 2, Shift = 4, Win = 8 }

public record struct Hotkey(HotkeyMods Mods, int Key)
{
    [JsonIgnore] public readonly bool IsValid => (Mods & ~HotkeyMods.Shift) != 0 && KeyName(Key) is not null;

    /// <summary>AltGr reaches Windows as Ctrl+Alt, so this would swallow characters such as { or @ on a Turkish keyboard.</summary>
    [JsonIgnore] public readonly bool BlocksTyping => Mods == (HotkeyMods.Ctrl | HotkeyMods.Alt) && Key is >= 0x30 and <= 0x5A or >= 0xBA and <= 0xE2;

    public override readonly string ToString()
    {
        var parts = new List<string>();
        if (Mods.HasFlag(HotkeyMods.Win)) parts.Add("Win");
        if (Mods.HasFlag(HotkeyMods.Ctrl)) parts.Add(Loc.T("key.ctrl"));
        if (Mods.HasFlag(HotkeyMods.Alt)) parts.Add("Alt");
        if (Mods.HasFlag(HotkeyMods.Shift)) parts.Add(Loc.T("key.shift"));
        parts.Add(KeyName(Key) ?? "?");
        return string.Join("+", parts);
    }

    static string? KeyName(int vk) => vk switch
    {
        >= 0x30 and <= 0x39 or >= 0x41 and <= 0x5A => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => $"F{vk - 0x6F}",
        >= 0x60 and <= 0x69 => $"Num {vk - 0x60}",
        0x20 => Loc.T("key.space"), 0x21 => "PgUp", 0x22 => "PgDn", 0x23 => "End", 0x24 => "Home",
        0x25 => Loc.T("key.left"), 0x26 => Loc.T("key.up"), 0x27 => Loc.T("key.right"), 0x28 => Loc.T("key.down"), 0x2D => "Ins", 0x2E => "Del", 0x13 => "Pause",
        _ => null,
    };
}

public sealed class Settings
{
    public bool RestoreWindows { get; set; } = true;
    public bool KeepOffAfterSleep { get; set; } = true;
    /// <summary>Whether the window asks GitHub for a newer version when it opens.</summary>
    public bool CheckForUpdates { get; set; } = true;
    /// <summary>A language tag such as "tr-TR". Empty follows Windows.</summary>
    public string Language { get; set; } = "";
}

public sealed class Config
{
    public Settings Settings { get; set; } = new();
    public List<Preset> Presets { get; set; } = [];
    /// <summary>Action name (see <see cref="HotkeyActions"/>) to shortcut. A null value means the user removed it.</summary>
    public Dictionary<string, Hotkey?> Hotkeys { get; set; } = [];
    /// <summary>Every monitor seen so far, in order. The position is its number, so numbers never shift.</summary>
    public List<string> Monitors { get; set; } = [];
    public Dictionary<string, string> Labels { get; set; } = [];

    public static Config Load(string path)
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), ConfigJson.Default.Config) ?? new(); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return new(); }
        catch (JsonException)
        {
            // Keep the unreadable file, since it may hold presets worth recovering by hand.
            File.Move(path, path + ".unreadable", true);
            return new();
        }
    }

    /// <summary>For the window, which must know the language before it can ask the background process.</summary>
    public static string ReadLanguage(string path)
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(path), ConfigJson.Default.Config)?.Settings.Language ?? ""; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return ""; }
    }

    public void Save(string path) => Files.Write(path, JsonSerializer.Serialize(this, ConfigJson.Default.Config));
}

public static class HotkeyActions
{
    public const string AllOn = "all-on", NextPreset = "next-preset";
    public static string Monitor(string key) => "monitor:" + key;
    public static string Preset(string id) => "preset:" + id;
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Config))]
public partial class ConfigJson : JsonSerializerContext;
