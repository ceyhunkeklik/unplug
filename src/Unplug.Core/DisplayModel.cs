using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace Unplug;

[StructLayout(LayoutKind.Sequential)]
public record struct Luid(uint Low, int High);

/// <summary>DISPLAYCONFIG_PATH_INFO (72 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PathInfo
{
    public Luid SourceAdapter; public uint SourceId; public uint SourceModeRaw; public uint SourceStatus;
    public Luid TargetAdapter; public uint TargetId; public uint TargetModeRaw;
    public uint OutputTechnology, Rotation, Scaling, RefreshNum, RefreshDen, ScanLine;
    public int TargetAvailable; public uint TargetStatus;
    public uint Flags;

    public const uint Active = 1, VirtualMode = 8;
    public const int None = -1;

    readonly bool Virtual => (Flags & VirtualMode) != 0;

    // With virtual mode support, each 32-bit index field holds two 16-bit values.
    public int SourceMode
    {
        readonly get => Virtual ? Idx16(SourceModeRaw >> 16) : Idx32(SourceModeRaw);
        set => SourceModeRaw = Virtual ? (SourceModeRaw & 0xFFFF) | ((uint)value & 0xFFFF) << 16 : (uint)value;
    }
    public int TargetMode
    {
        readonly get => Virtual ? Idx16(TargetModeRaw >> 16) : Idx32(TargetModeRaw);
        set => TargetModeRaw = Virtual ? (TargetModeRaw & 0xFFFF) | ((uint)value & 0xFFFF) << 16 : (uint)value;
    }
    public int DesktopMode
    {
        readonly get => Virtual ? Idx16(TargetModeRaw & 0xFFFF) : None;
        set { if (Virtual) TargetModeRaw = (TargetModeRaw & 0xFFFF0000) | ((uint)value & 0xFFFF); }
    }
    static int Idx16(uint v) => (v & 0xFFFF) == 0xFFFF ? None : (int)(v & 0xFFFF);
    static int Idx32(uint v) => v == 0xFFFFFFFF ? None : (int)v;
}

/// <summary>DISPLAYCONFIG_MODE_INFO (64 bytes). The union is kept whole; only source mode fields are named.</summary>
[StructLayout(LayoutKind.Explicit, Size = 64)]
public struct ModeInfo
{
    [FieldOffset(0)] public uint Type;
    [FieldOffset(4)] public uint Id;
    [FieldOffset(8)] public Luid Adapter;
    [FieldOffset(16)] public uint Width;
    [FieldOffset(20)] public uint Height;
    [FieldOffset(24)] public uint PixelFormat;
    [FieldOffset(28)] public int X;
    [FieldOffset(32)] public int Y;
    [FieldOffset(56)] public ulong Tail;
    // The same bytes in a target mode: DISPLAYCONFIG_VIDEO_SIGNAL_INFO.
    [FieldOffset(16)] public ulong PixelRate;
    [FieldOffset(24)] public uint HSyncNum;
    [FieldOffset(28)] public uint HSyncDen;
    [FieldOffset(40)] public uint ActiveW;
    [FieldOffset(44)] public uint ActiveH;
    [FieldOffset(48)] public uint TotalW;
    [FieldOffset(52)] public uint TotalH;
    [FieldOffset(60)] public uint ScanLine;
    public const uint Source = 1;
}

public sealed class Topology
{
    public required PathInfo[] Paths { get; init; }
    public required ModeInfo[] Modes { get; init; }
    /// <summary>SDC_*_AWARE flags matching the way this topology was queried.</summary>
    public uint AwareFlags { get; init; }
}

public record struct Detail(string Name, string Value);

/// <summary>Per-monitor settings that live outside the display topology.</summary>
public sealed class Extras
{
    public string GdiName { get; set; } = "";
    public bool? Hdr { get; set; }
    public bool? HdrSupported { get; set; }
    public bool? WideColor { get; set; }
    public uint BitsPerColor { get; set; }
    public int? ScaleRelative { get; set; }
    public int? ScalePercent { get; set; }
    public uint? SdrWhite { get; set; }
    public string? ColorProfile { get; set; }
    public ushort[]? Gamma { get; set; }
    /// <summary>For display only.</summary>
    public string? GraphicsCard { get; set; }
}

public sealed class SavedMonitor
{
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public Extras Extras { get; set; } = new();
}

/// <summary>The layout to return to. Monitors[i] belongs to path i.</summary>
public sealed class Snapshot
{
    public byte[] Paths { get; set; } = [];
    public byte[] Modes { get; set; } = [];
    public uint AwareFlags { get; set; }
    public List<SavedMonitor> Monitors { get; set; } = [];
    /// <summary>"low:high" LUID to adapter device path. LUIDs change on reboot; the path does not.</summary>
    public Dictionary<string, string> Adapters { get; set; } = [];
    /// <summary>Monitors this program has turned off since the snapshot.</summary>
    public HashSet<string> Off { get; set; } = [];
    /// <summary>The layout was assembled from parts, so gaps and overlaps must be closed when it is applied.</summary>
    public bool Assembled { get; set; }

    [JsonIgnore]
    public Topology Topology
    {
        get => new()
        {
            Paths = MemoryMarshal.Cast<byte, PathInfo>(Paths).ToArray(),
            Modes = MemoryMarshal.Cast<byte, ModeInfo>(Modes).ToArray(),
            AwareFlags = AwareFlags,
        };
        set
        {
            Paths = MemoryMarshal.AsBytes<PathInfo>(value.Paths).ToArray();
            Modes = MemoryMarshal.AsBytes<ModeInfo>(value.Modes).ToArray();
            AwareFlags = value.AwareFlags;
        }
    }
    public static string LuidKey(Luid l) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{l.Low}:{l.High}");
}

[JsonSerializable(typeof(Snapshot))]
public partial class SnapshotJson : JsonSerializerContext;

public record struct Target(string Key, string Name, Luid Adapter, uint Id);

public sealed class DisplayException(string message) : Exception(message);

public interface IDisplayApi
{
    Topology QueryActive();
    /// <summary>Connected monitors, active or not.</summary>
    List<Target> ConnectedTargets();
    /// <summary>Adapter device path to its current LUID.</summary>
    Dictionary<string, Luid> Adapters();
    (string Key, string Name) Identify(Luid adapter, uint targetId);
    int Apply(Topology topology, bool allowChanges);
    /// <summary>Asks Windows itself for its last saved layout, then for plain "extend".</summary>
    int ApplyWindowsDefault();
    Extras ReadExtras(PathInfo path);
    void WriteExtras(PathInfo path, Extras wanted, Extras current);
}
