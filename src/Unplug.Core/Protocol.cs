using System.Text.Json;
using System.Text.Json.Serialization;

namespace Unplug;

/// <summary>What the window shows. The background process sends a new one after every change.</summary>
public sealed class AppState
{
    public List<MonitorInfo> Monitors { get; set; } = [];
    public List<PresetInfo> Presets { get; set; } = [];
    public Settings Settings { get; set; } = new();
    public HotkeyInfo AllOnHotkey { get; set; } = new();
    public HotkeyInfo NextPresetHotkey { get; set; } = new();
    public bool Busy { get; set; }
    public string? Error { get; set; }
}

public sealed class HotkeyInfo
{
    public Hotkey? Keys { get; set; }
    /// <summary>Windows refused it because another program already uses it.</summary>
    public bool Taken { get; set; }
}

public sealed class MonitorInfo
{
    public string Key { get; set; } = "";
    public int Number { get; set; }
    public string Name { get; set; } = "";
    public bool On { get; set; }
    public bool Primary { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string Summary { get; set; } = "";
    public List<Detail> Details { get; set; } = [];
    public HotkeyInfo Hotkey { get; set; } = new();
}

public sealed class PresetInfo
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public HashSet<string> On { get; set; } = [];
    public bool Active { get; set; }
    public HotkeyInfo Hotkey { get; set; } = new();
}

public enum Cmd { SetMonitor, ApplyPreset, AllOn, SavePreset, DeletePreset, SetHotkey, SetSettings, Rename, PauseHotkeys, Refresh }

public sealed class Command
{
    public Cmd Cmd { get; set; }
    /// <summary>Monitor key, preset id or hotkey action, depending on the command.</summary>
    public string Target { get; set; } = "";
    public bool On { get; set; }
    public string? Text { get; set; }
    public Preset? Preset { get; set; }
    /// <summary>For SetHotkey and SavePreset. Null removes the shortcut.</summary>
    public Hotkey? Hotkey { get; set; }
    public Settings? Settings { get; set; }
}

[JsonSerializable(typeof(AppState))]
[JsonSerializable(typeof(Command))]
public partial class ProtocolJson : JsonSerializerContext;

/// <summary>One JSON document per line over a pipe only the current user can open.</summary>
public static class Protocol
{
    public const string PipeName = "Unplug";
    /// <summary>What already uses these keys, by the name the user knows, or null.</summary>
    public static string? UsedBy(this AppState s, Hotkey keys, string exceptAction)
    {
        foreach (var m in s.Monitors) if (m.Hotkey.Keys == keys && HotkeyActions.Monitor(m.Key) != exceptAction) return m.Name;
        foreach (var p in s.Presets) if (p.Hotkey.Keys == keys && HotkeyActions.Preset(p.Id) != exceptAction) return p.Name;
        if (s.NextPresetHotkey.Keys == keys && HotkeyActions.NextPreset != exceptAction) return Loc.T("hotkey.next");
        return s.AllOnHotkey.Keys == keys && HotkeyActions.AllOn != exceptAction ? Loc.T("action.allOn") : null;
    }

    public static string Encode(AppState s) => JsonSerializer.Serialize(s, ProtocolJson.Default.AppState);
    public static string Encode(Command c) => JsonSerializer.Serialize(c, ProtocolJson.Default.Command);
    public static AppState? DecodeState(string line) => JsonSerializer.Deserialize(line, ProtocolJson.Default.AppState);
    public static Command? DecodeCommand(string line) => JsonSerializer.Deserialize(line, ProtocolJson.Default.Command);
}
