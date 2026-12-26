using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace Unplug;

public sealed unsafe class WindowsDisplayApi : IDisplayApi
{
    const uint QdcAllPaths = 1, QdcActive = 2, QdcVirtualMode = 0x10, QdcVirtualRefresh = 0x40;
    const uint SdcApply = 0x80, SdcSupplied = 0x20, SdcAllowChanges = 0x400, SdcVirtualMode = 0x8000, SdcVirtualRefresh = 0x20000;
    const uint SdcDatabaseCurrent = 0xF, SdcExtend = 4;
    const int InsufficientBuffer = 122;

    // DISPLAYCONFIG_DEVICE_INFO_TYPE. -3 and -4 (per-monitor scale) are undocumented.
    const int SourceName = 1, TargetName = 2, AdapterName = 4, GetColor = 9, SetColor = 10, GetWhite = 11,
        GetColor2 = 15, SetHdr = 16, SetWcg = 17, GetScale = -3, SetScale = -4;
    static readonly int[] ScaleSteps = [100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500];

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint nPaths, PathInfo* paths, ref uint nModes, ModeInfo* modes, nint topologyId);
    [DllImport("user32.dll")] static extern int SetDisplayConfig(uint nPaths, PathInfo* paths, uint nModes, ModeInfo* modes, uint flags);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(byte* packet);
    [DllImport("user32.dll")] static extern int DisplayConfigSetDeviceInfo(byte* packet);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern nint CreateDCW(string? driver, string? device, string? port, nint mode);
    [DllImport("gdi32.dll")] static extern int DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern int GetDeviceGammaRamp(nint dc, ushort* ramp);
    [DllImport("gdi32.dll")] static extern int SetDeviceGammaRamp(nint dc, ushort* ramp);
    [DllImport("gdi32.dll")] static extern int GetICMProfileW(nint dc, ref uint size, char* name);

    static Topology Query(uint scope)
    {
        // Ask with the fullest detail first; Windows 10 refuses the newer flag. PathInfo relies on the virtual mode one.
        (uint Qdc, uint Sdc)[] levels = [(QdcVirtualMode | QdcVirtualRefresh, SdcVirtualMode | SdcVirtualRefresh), (QdcVirtualMode, SdcVirtualMode)];
        int rc = 0;
        foreach (var (qdc, sdc) in levels)
        {
            for (int attempt = 0; attempt < 5; attempt++)
            {
                rc = GetDisplayConfigBufferSizes(scope | qdc, out uint np, out uint nm);
                if (rc != 0) break;
                var paths = new PathInfo[np];
                var modes = new ModeInfo[nm];
                fixed (PathInfo* p = paths) fixed (ModeInfo* m = modes) rc = QueryDisplayConfig(scope | qdc, ref np, p, ref nm, m, 0);
                if (rc == 0) return new Topology { Paths = paths[..(int)np], Modes = modes[..(int)nm], AwareFlags = sdc };
                if (rc != InsufficientBuffer) break;
            }
        }
        throw new DisplayException(Loc.T("error.query", rc));
    }

    public Topology QueryActive() => Query(QdcActive);

    static byte[]? Get(int type, int size, Luid adapter, uint id)
    {
        var b = Packet(type, size, adapter, id);
        fixed (byte* p = b) return DisplayConfigGetDeviceInfo(p) == 0 ? b : null;
    }

    static void Set(int type, Luid adapter, uint id, int value)
    {
        var b = Packet(type, 24, adapter, id);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(20), value);
        fixed (byte* p = b) DisplayConfigSetDeviceInfo(p);
    }

    static byte[] Packet(int type, int size, Luid adapter, uint id)
    {
        var b = new byte[size];
        BinaryPrimitives.WriteInt32LittleEndian(b, type);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), size);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), adapter.Low);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(12), adapter.High);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16), id);
        return b;
    }

    static int I32(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    static string Text(byte[] b, int at, int bytes)
    {
        var s = Encoding.Unicode.GetString(b, at, bytes);
        int end = s.IndexOf('\0');
        return end < 0 ? s : s[..end];
    }

    /// <summary>The name is empty when the monitor has none, as built-in panels do.</summary>
    public (string Key, string Name) Identify(Luid adapter, uint targetId)
    {
        var b = Get(TargetName, 420, adapter, targetId);
        var path = b is null ? "" : Text(b, 164, 256);
        var name = b is null ? "" : Text(b, 36, 128);
        return (path != "" ? path : $"{Snapshot.LuidKey(adapter)}:{targetId}", name);
    }

    public List<Target> ConnectedTargets()
    {
        var found = new List<Target>();
        foreach (var p in Query(QdcAllPaths).Paths)
        {
            if (p.TargetAvailable == 0 || found.Any(t => t.Adapter == p.TargetAdapter && t.Id == p.TargetId)) continue;
            var (key, name) = Identify(p.TargetAdapter, p.TargetId);
            found.Add(new Target(key, name, p.TargetAdapter, p.TargetId));
        }
        return found;
    }

    public Dictionary<string, Luid> Adapters()
    {
        var map = new Dictionary<string, Luid>();
        foreach (var luid in Query(QdcAllPaths).Paths.SelectMany(p => new[] { p.SourceAdapter, p.TargetAdapter }).Distinct())
            if (Get(AdapterName, 276, luid, 0) is { } b && Text(b, 20, 256) is { Length: > 0 } path) map[path] = luid;
        return map;
    }

    public int Apply(Topology t, bool allowChanges)
    {
        // No SDC_SAVE_TO_DATABASE: Windows keeps its own saved layout, so a restart also undoes the change.
        uint flags = SdcApply | SdcSupplied | t.AwareFlags | (allowChanges ? SdcAllowChanges : 0);
        fixed (PathInfo* p = t.Paths) fixed (ModeInfo* m = t.Modes)
            return SetDisplayConfig((uint)t.Paths.Length, p, (uint)t.Modes.Length, m, flags);
    }

    public int ApplyWindowsDefault()
    {
        int rc = SetDisplayConfig(0, null, 0, null, SdcApply | SdcDatabaseCurrent);
        return rc == 0 ? 0 : SetDisplayConfig(0, null, 0, null, SdcApply | SdcExtend);
    }

    public Extras ReadExtras(PathInfo p)
    {
        var e = new Extras();
        if (Get(SourceName, 84, p.SourceAdapter, p.SourceId) is { } n) e.GdiName = Text(n, 20, 64);

        if (Get(GetColor2, 36, p.TargetAdapter, p.TargetId) is { } c2)
        {
            int v = I32(c2, 20);
            e.HdrSupported = (v & 0x10) != 0;
            e.Hdr = (v & 0x20) != 0;
            e.WideColor = (v & 0x80) != 0;
            e.BitsPerColor = (uint)I32(c2, 28);
        }
        else if (Get(GetColor, 32, p.TargetAdapter, p.TargetId) is { } c)
        {
            int v = I32(c, 20);
            e.HdrSupported = (v & 1) != 0;
            e.Hdr = (v & 2) != 0;
            e.BitsPerColor = (uint)I32(c, 28);
        }
        if (Get(GetWhite, 24, p.TargetAdapter, p.TargetId) is { } w) e.SdrWhite = (uint)I32(w, 20);
        if (Get(GetScale, 32, p.SourceAdapter, p.SourceId) is { } s)
        {
            int min = I32(s, 20), cur = I32(s, 24), step = Math.Abs(min) + cur;
            e.ScaleRelative = cur;
            if (step >= 0 && step < ScaleSteps.Length) e.ScalePercent = ScaleSteps[step];
        }

        e.GraphicsCard = Adapter(e.GdiName)?.Name;

        WithDc(e.GdiName, dc =>
        {
            var ramp = new ushort[768];
            fixed (ushort* r = ramp) if (GetDeviceGammaRamp(dc, r) != 0) e.Gamma = ramp;
            uint size = 1024;
            var name = stackalloc char[1024];
            if (GetICMProfileW(dc, ref size, name) != 0) e.ColorProfile = new string(name);
        });
        return e;
    }

    public void WriteExtras(PathInfo p, Extras want, Extras now)
    {
        if (want.ScaleRelative is { } scale && now.ScaleRelative is not null && want.ScaleRelative != now.ScaleRelative)
            Set(SetScale, p.SourceAdapter, p.SourceId, scale);
        if (want.Hdr is { } hdr && now.Hdr is not null && want.Hdr != now.Hdr)
            Set(want.WideColor is null ? SetColor : SetHdr, p.TargetAdapter, p.TargetId, hdr ? 1 : 0);
        if (want.WideColor is { } wcg && now.WideColor is not null && want.WideColor != now.WideColor)
            Set(SetWcg, p.TargetAdapter, p.TargetId, wcg ? 1 : 0);
        if (want.Gamma is { Length: 768 } gamma && (now.Gamma is null || !gamma.AsSpan().SequenceEqual(now.Gamma)))
            WithDc(now.GdiName, dc => { fixed (ushort* r = gamma) SetDeviceGammaRamp(dc, r); });
    }

    static void WithDc(string gdiName, Action<nint> use)
    {
        if (gdiName == "") return;
        nint dc = CreateDCW(null, gdiName, null, 0);
        if (dc == 0) return;
        try { use(dc); } finally { DeleteDC(dc); }
    }

    // ---- Details for display only ----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string RegistryKey;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int EnumDisplayDevicesW(string? device, uint index, ref DisplayDevice info, uint flags);

    internal static (string Name, string RegistryKey)? Adapter(string gdiName)
    {
        var d = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
        for (uint i = 0; EnumDisplayDevicesW(null, i, ref d, 0) != 0; i++)
            if (d.Name == gdiName) return (d.Description, d.RegistryKey);
        return null;
    }

    internal static uint? ColorEncoding(PathInfo p) =>
        (Get(GetColor2, 36, p.TargetAdapter, p.TargetId) ?? Get(GetColor, 32, p.TargetAdapter, p.TargetId)) is { } b ? (uint)I32(b, 24) : null;

    /// <summary>The copy of the monitor's own data that Windows keeps, so the monitor itself is not asked.</summary>
    internal static byte[]? ReadEdid(string key)
    {
        try
        {
            var parts = key.Split('#');
            if (parts.Length < 3) return null;
            using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{parts[1]}\{parts[2]}\Device Parameters");
            return k?.GetValue("EDID") as byte[];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }
}
