using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Unplug;

/// <summary>Raw technical values of one monitor. Null means nobody reported it.</summary>
public sealed class MonitorFacts
{
    public string Key { get; init; } = "";
    /// <summary>The name Windows reports.</summary>
    public string Name { get; init; } = "";
    public bool On { get; init; }
    /// <summary>Live for a monitor that is on, last known for one that was turned off here, null if it was never seen on.</summary>
    public MonitorState? State { get; init; }
    public uint? Technology { get; init; }
    public byte[]? RawEdid { get; init; }
    public Edid? Edid { get; init; }

    // Only while the monitor is on
    public string? DriverVersion { get; set; }
    public DateOnly? DriverDate { get; set; }
    public uint? ColorEncoding { get; set; }
    public double? Peak { get; set; }
    public double? FullFrame { get; set; }
    public double? Minimum { get; set; }
    public (uint X, uint Y)? EffectiveDpi { get; set; }
    public (uint X, uint Y)? RawDpi { get; set; }
    public List<(int W, int H, int[] Hz)> Modes { get; set; } = [];
}

/// <summary>Collects <see cref="MonitorFacts"/>. Only reads, and sends nothing to the monitors.</summary>
public static unsafe class MonitorFactsReader
{
    public static List<MonitorFacts> Read(IDisplayApi api, Engine engine)
    {
        var states = engine.All();
        var facts = states.Select(s => Make(s.Key, s.Name, s, s.Path.OutputTechnology)).ToList();
        // Connected, but turned off somewhere else, for example in Windows Settings.
        facts.AddRange(api.ConnectedTargets().Where(t => states.All(s => s.Key != t.Key)).Select(t => Make(t.Key, t.Name, null, null)));
        var outputs = Outputs();
        foreach (var f in facts)
        {
            if (f is not { On: true, State: { Extras.GdiName: { Length: > 0 } gdi } state }) continue;
            (f.DriverVersion, f.DriverDate) = Driver(gdi);
            f.ColorEncoding = WindowsDisplayApi.ColorEncoding(state.Path);
            f.Modes = Modes(gdi);
            if (!outputs.TryGetValue(gdi, out var o)) continue;
            (f.Peak, f.FullFrame, f.Minimum) = (o.Max, o.MaxFullFrame, o.Min);
            if (GetDpiForMonitor(o.Monitor, 0, out uint ex, out uint ey) == 0) f.EffectiveDpi = (ex, ey);
            if (GetDpiForMonitor(o.Monitor, 2, out uint rx, out uint ry) == 0) f.RawDpi = (rx, ry);
        }
        return facts;
    }

    static MonitorFacts Make(string key, string name, MonitorState? state, uint? technology)
    {
        var raw = WindowsDisplayApi.ReadEdid(key);
        return new MonitorFacts { Key = key, Name = name, On = state?.On == true, State = state, Technology = technology, RawEdid = raw, Edid = Edid.Parse(raw) };
    }

    static (string?, DateOnly?) Driver(string gdi)
    {
        const string root = @"\Registry\Machine\";
        if (WindowsDisplayApi.Adapter(gdi) is not { } card || !card.RegistryKey.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return (null, null);
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(card.RegistryKey[root.Length..]);
            var date = DateOnly.TryParseExact(k?.GetValue("DriverDate") as string, "M-d-yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null;
            return (k?.GetValue("DriverVersion") as string, date);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return (null, null); }
    }

    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int EnumDisplaySettingsExW(string device, uint index, byte* mode, uint flags);
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(Guid* id, nint* factory);

    static List<(int, int, int[])> Modes(string gdi)
    {
        // DEVMODEW: size at 68, width 172, height 176, flags 180 (2 = interlaced), frequency 184.
        var b = stackalloc byte[220];
        var s = new Span<byte>(b, 220);
        s.Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(s[68..], 220);
        var found = new HashSet<(int W, int H, int Hz)>();
        for (uint i = 0; EnumDisplaySettingsExW(gdi, i, b, 0) != 0; i++)
            if ((*(uint*)(b + 180) & 2) == 0) found.Add((*(int*)(b + 172), *(int*)(b + 176), *(int*)(b + 184)));
        return [.. found.GroupBy(m => (m.W, m.H)).OrderByDescending(g => (long)g.Key.W * g.Key.H).ThenByDescending(g => g.Key.W)
            .Select(g => (g.Key.W, g.Key.H, g.Select(m => m.Hz).Where(hz => hz > 1).OrderDescending().ToArray()))];
    }

    /// <summary>DXGI_OUTPUT_DESC1</summary>
    [StructLayout(LayoutKind.Sequential)]
    struct OutputDesc
    {
        public fixed char Device[32]; public Rect Desktop; public int Attached, Rotation; public nint Monitor;
        public uint BitsPerColor, ColorSpace; public fixed float Points[8]; public float Min, Max, MaxFullFrame;
    }

    static Dictionary<string, (nint Monitor, double? Max, double? MaxFullFrame, double? Min)> Outputs()
    {
        var found = new Dictionary<string, (nint, double?, double?, double?)>();
        var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        var output6 = new Guid("068346e8-aaec-4b84-add7-137f513f77a1");
        nint factory = 0;
        if (CreateDXGIFactory1(&factoryId, &factory) < 0) return found;
        // Method numbers in the COM tables: 0 QueryInterface, 2 Release, 7 EnumOutputs, 12 EnumAdapters1, 27 GetDesc1.
        static nint M(nint o, int i) => (*(nint**)o)[i];
        static void Release(nint o) => ((delegate* unmanaged<nint, uint>)M(o, 2))(o);
        nint adapter, output, o6;
        for (uint a = 0; ((delegate* unmanaged<nint, uint, nint*, int>)M(factory, 12))(factory, a, &adapter) >= 0; a++)
        {
            for (uint i = 0; ((delegate* unmanaged<nint, uint, nint*, int>)M(adapter, 7))(adapter, i, &output) >= 0; i++)
            {
                if (((delegate* unmanaged<nint, Guid*, nint*, int>)M(output, 0))(output, &output6, &o6) >= 0)
                {
                    OutputDesc d;
                    if (((delegate* unmanaged<nint, OutputDesc*, int>)M(o6, 27))(o6, &d) >= 0)
                        found[new string(d.Device)] = (d.Monitor, d.Max > 0 ? d.Max : null, d.MaxFullFrame > 0 ? d.MaxFullFrame : null, d.Max > 0 ? d.Min : null);
                    Release(o6);
                }
                Release(output);
            }
            Release(adapter);
        }
        Release(factory);
        return found;
    }
}
