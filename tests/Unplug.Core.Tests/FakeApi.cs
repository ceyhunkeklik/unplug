using Unplug;

/// <summary>Stands in for Windows: rejects layouts Windows would reject and forgets settings of a monitor that goes off.</summary>
sealed class FakeApi : IDisplayApi
{
    public Luid Gpu = new(100, 0);
    public Topology Now;
    public Dictionary<uint, Extras> Settings = [];
    public HashSet<uint> Unplugged = [];
    public bool Refuse, Unreachable;
    public Action? OnApply;
    uint[] _all;

    public FakeApi(params (int X, int Y, uint W, uint H)[] monitors)
    {
        var paths = new List<PathInfo>();
        var modes = new List<ModeInfo>();
        for (uint i = 0; i < monitors.Length; i++)
        {
            var (x, y, w, h) = monitors[i];
            var p = new PathInfo
            {
                SourceAdapter = Gpu, SourceId = i, TargetAdapter = Gpu, TargetId = 500 + i, Flags = 9,
                RefreshNum = 143981 + i, RefreshDen = 1000, Rotation = 1, SourceModeRaw = i,
            };
            p.TargetMode = modes.Count; modes.Add(new ModeInfo { Type = 2, Id = 500 + i, Adapter = Gpu, Tail = 7 + i });
            p.SourceMode = modes.Count; modes.Add(new ModeInfo { Type = 1, Id = i, Adapter = Gpu, X = x, Y = y, Width = w, Height = h });
            p.DesktopMode = modes.Count; modes.Add(new ModeInfo { Type = 3, Id = 500 + i, Adapter = Gpu, Tail = 70 + i });
            paths.Add(p);
            Settings[500 + i] = new Extras { Hdr = i == 1, Gamma = [.. Enumerable.Repeat((ushort)(i + 1), 768)], ScaleRelative = (int)i };
        }
        Now = new Topology { Paths = [.. paths], Modes = [.. modes], AwareFlags = 0x28000 };
        _all = [.. paths.Select(p => p.TargetId)];
    }

    public Topology QueryActive() => Unreachable ? throw new DisplayException("unreachable") : Now;
    public List<Target> ConnectedTargets() => [.. _all.Where(i => !Unplugged.Contains(i)).Select(i => new Target($"mon{i}", $"M{i}", Gpu, i))];
    public Dictionary<string, Luid> Adapters() => new() { ["gpu"] = Gpu };
    public (string, string) Identify(Luid a, uint id) => ($"mon{id}", $"M{id}");
    public int ApplyWindowsDefault() => 31;

    public int Apply(Topology t, bool allowChanges)
    {
        if (Refuse) return 87;
        foreach (var p in t.Paths)
        {
            if (p.TargetAdapter != Gpu || p.SourceAdapter != Gpu || Unplugged.Contains(p.TargetId)) return 87;
            if (t.Modes[p.SourceMode].Type != 1 || t.Modes[p.TargetMode].Type != 2 || t.Modes[p.DesktopMode].Type != 3) return 87;
            if (t.Modes[p.TargetMode].Id != p.TargetId || t.Modes[p.TargetMode].Adapter != Gpu) return 87;
        }
        // Two paths on one source would mirror each other.
        if (t.Paths.Select(p => (p.SourceAdapter, p.SourceId)).Distinct().Count() != t.Paths.Length) return 87;
        if (t.Paths.Any(p => t.Modes[p.SourceMode].Id != p.SourceId)) return 87;
        if (!ValidLayout(t)) return 1610;
        var was = Now.Paths.Select(p => p.TargetId).ToHashSet();
        foreach (var p in t.Paths.Where(p => !was.Contains(p.TargetId))) Settings[p.TargetId] = new Extras { Hdr = false, ScaleRelative = 0, Gamma = new ushort[768] };
        Now = t;
        OnApply?.Invoke();
        return 0;
    }

    public static bool ValidLayout(Topology t)
    {
        var r = t.Paths.Select(p => t.Modes[p.SourceMode]).ToList();
        if (!r.Any(m => m.X == 0 && m.Y == 0)) return false;
        bool Overlap(ModeInfo a, ModeInfo b) => a.X < b.X + (int)b.Width && b.X < a.X + (int)a.Width && a.Y < b.Y + (int)b.Height && b.Y < a.Y + (int)a.Height;
        bool Touch(ModeInfo a, ModeInfo b)
        {
            int ox = Math.Min(a.X + (int)a.Width, b.X + (int)b.Width) - Math.Max(a.X, b.X);
            int oy = Math.Min(a.Y + (int)a.Height, b.Y + (int)b.Height) - Math.Max(a.Y, b.Y);
            return ox == 0 && oy > 0 || oy == 0 && ox > 0;
        }
        for (int i = 0; i < r.Count; i++) for (int j = i + 1; j < r.Count; j++) if (Overlap(r[i], r[j])) return false;
        var seen = new HashSet<int> { 0 };
        for (bool grew = true; grew;)
        {
            grew = false;
            for (int i = 0; i < r.Count; i++) if (!seen.Contains(i) && seen.Any(s => Touch(r[s], r[i]))) grew = seen.Add(i);
        }
        return seen.Count == r.Count;
    }

    public Extras ReadExtras(PathInfo p) => Settings[p.TargetId];
    public void WriteExtras(PathInfo p, Extras want, Extras now) => Settings[p.TargetId] = want;

    /// <summary>What a hot-plug looks like: Windows itself puts the monitor on a free source.</summary>
    public void Plug(uint id, int x, int y, uint w, uint h)
    {
        uint source = Enumerable.Range(0, 9).Select(i => (uint)i).First(i => Now.Paths.All(p => p.SourceId != i));
        var modes = Now.Modes.ToList();
        var p = new PathInfo { SourceAdapter = Gpu, SourceId = source, TargetAdapter = Gpu, TargetId = id, Flags = 9, RefreshNum = 60, RefreshDen = 1, Rotation = 1 };
        p.TargetMode = modes.Count; modes.Add(new ModeInfo { Type = 2, Id = id, Adapter = Gpu });
        p.SourceMode = modes.Count; modes.Add(new ModeInfo { Type = 1, Id = source, Adapter = Gpu, X = x, Y = y, Width = w, Height = h });
        p.DesktopMode = modes.Count; modes.Add(new ModeInfo { Type = 3, Id = id, Adapter = Gpu });
        Now = new Topology { Paths = [.. Now.Paths, p], Modes = [.. modes], AwareFlags = Now.AwareFlags };
        Settings[id] = new Extras { Hdr = false, Gamma = new ushort[768], ScaleRelative = 0 };
        if (!_all.Contains(id)) _all = [.. _all, id];
    }

    public void Reboot()
    {
        var old = Gpu;
        Gpu = new Luid(9999, 1);
        var paths = Now.Paths.ToArray();
        var modes = Now.Modes.ToArray();
        for (int i = 0; i < paths.Length; i++) { paths[i].SourceAdapter = Gpu; paths[i].TargetAdapter = Gpu; }
        for (int i = 0; i < modes.Length; i++) modes[i].Adapter = Gpu;
        Now = new Topology { Paths = paths, Modes = modes, AwareFlags = Now.AwareFlags };
    }
}
