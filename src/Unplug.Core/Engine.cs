using System.Text.Json;

namespace Unplug;

/// <summary>A monitor as it is now, or as it will be once it is turned back on.</summary>
public sealed record MonitorState(string Key, string Name, bool On, PathInfo Path, ModeInfo Source, ModeInfo Signal, Extras Extras)
{
    public double Hz => Path.RefreshDen == 0 ? 0 : (double)Path.RefreshNum / Path.RefreshDen;
}

/// <summary>Turns monitors off and on while remembering the full layout to come back to.</summary>
public sealed class Engine(IDisplayApi api, string statePath, Action<int>? sleep = null)
{
    readonly Action<int> _sleep = sleep ?? Thread.Sleep;

    public HashSet<string> ActiveKeys() => [.. api.QueryActive().Paths.Select(p => api.Identify(p.TargetAdapter, p.TargetId).Key)];

    public HashSet<string> OffKeys() => Load()?.Off ?? [];

    public List<MonitorState> Active()
    {
        var t = api.QueryActive();
        return [.. t.Paths.Select(p =>
        {
            var (key, name) = api.Identify(p.TargetAdapter, p.TargetId);
            return new MonitorState(key, name, true, p, SourceOf(t, p), SignalOf(t, p), api.ReadExtras(p));
        })];
    }

    /// <summary>
    /// Active monitors plus the ones turned off here, all at their place in the full layout,
    /// so a picture of the desk does not jump around as monitors go off.
    /// </summary>
    public List<MonitorState> All()
    {
        var list = Active();
        if (Load() is not { Off.Count: > 0 } s) return list;
        var t = s.Topology;
        for (int i = 0; i < s.Monitors.Count; i++)
        {
            var m = s.Monitors[i];
            var home = SourceOf(t, t.Paths[i]);
            int at = list.FindIndex(x => x.Key == m.Key);
            if (at >= 0)
            {
                var source = list[at].Source;
                (source.X, source.Y) = (home.X, home.Y);
                list[at] = list[at] with { Source = source };
            }
            else if (s.Off.Contains(m.Key)) list.Add(new MonitorState(m.Key, m.Name, false, t.Paths[i], home, SignalOf(t, t.Paths[i]), m.Extras));
        }
        return list;
    }

    static ModeInfo SourceOf(Topology t, PathInfo p) => p.SourceMode == PathInfo.None ? default : t.Modes[p.SourceMode];

    static ModeInfo SignalOf(Topology t, PathInfo p) => p.TargetMode == PathInfo.None ? default : t.Modes[p.TargetMode];

    Snapshot? Load()
    {
        try { return JsonSerializer.Deserialize(File.ReadAllText(statePath), SnapshotJson.Default.Snapshot); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    void Save(Snapshot s) => Files.Write(statePath, JsonSerializer.Serialize(s, SnapshotJson.Default.Snapshot));

    Snapshot Capture()
    {
        var t = api.QueryActive();
        return new Snapshot
        {
            Topology = t,
            Monitors = [.. t.Paths.Select(p =>
            {
                var (key, name) = api.Identify(p.TargetAdapter, p.TargetId);
                return new SavedMonitor { Key = key, Name = name, Extras = api.ReadExtras(p) };
            })],
            Adapters = AdapterMap(),
        };
    }

    Dictionary<string, string> AdapterMap() => api.Adapters().ToDictionary(a => Snapshot.LuidKey(a.Value), a => a.Key);

    /// <summary>
    /// The layout to come back to. With every monitor on, that is simply what is on screen. With some off, it is the
    /// saved layout, updated with what the user has since changed on the monitors that stayed on.
    /// </summary>
    Snapshot Reference()
    {
        var now = Capture();
        var active = now.Monitors.Select(m => m.Key).ToHashSet();
        var old = Load();
        old?.Off.ExceptWith(active);
        if (old is not { Off.Count: > 0 }) return now;

        var (oldT, nowT) = (old.Topology, now.Topology);
        bool changed = false;
        var parts = new List<Part>();
        for (int i = 0; i < old.Monitors.Count; i++)
        {
            int j = now.Monitors.FindIndex(m => m.Key == old.Monitors[i].Key);
            if (j < 0) { parts.Add(new Part(old, i)); continue; }
            var home = SourceOf(oldT, oldT.Paths[i]);
            if (SameMode(oldT, oldT.Paths[i], nowT, nowT.Paths[j])) parts.Add(new Part(old, i));
            else { parts.Add(new Part(now, j, (home.X, home.Y))); changed = true; }
        }
        for (int j = 0; j < now.Monitors.Count; j++)
            if (!old.Monitors.Exists(m => m.Key == now.Monitors[j].Key)) { parts.Add(new Part(now, j)); changed = true; }

        return new Snapshot
        {
            Topology = Planner.Combine(parts, api.Adapters(), api.ConnectedTargets()),
            Monitors = [.. parts.Select(p => now.Monitors.Find(m => m.Key == p.From.Monitors[p.Index].Key) ?? p.From.Monitors[p.Index])],
            // Adapters that are gone right now keep their old entry, so their monitors can still be matched later.
            Adapters = old.Adapters.Concat(now.Adapters).GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.Last().Value),
            Off = old.Off,
            Assembled = old.Assembled || changed,
        };
    }

    static bool SameMode(Topology a, PathInfo p, Topology b, PathInfo q)
    {
        var (m, n) = (SourceOf(a, p), SourceOf(b, q));
        return m.Width == n.Width && m.Height == n.Height && p.Rotation == q.Rotation && p.Scaling == q.Scaling
            && (ulong)p.RefreshNum * q.RefreshDen == (ulong)q.RefreshNum * p.RefreshDen;
    }

    /// <summary>Leaves exactly these monitors on. Unknown or unplugged ones are ignored.</summary>
    public void SetActive(IReadOnlySet<string> on)
    {
        var active = ActiveKeys();
        var s = Reference();
        var connected = api.ConnectedTargets().Select(t => t.Key).ToHashSet();
        var wanted = s.Monitors.Select(m => m.Key).Where(k => on.Contains(k) && connected.Contains(k)).ToHashSet();
        if (wanted.Count == 0) throw new DisplayException(Loc.T("error.lastOne"));
        if (wanted.SetEquals(active)) return;

        var off = active.Union(s.Off).Except(wanted).ToHashSet();
        // Written before the change, so a crash halfway still leaves a way back.
        s.Off.UnionWith(off);
        Save(s);
        try { Apply(s, wanted); }
        catch
        {
            s.Off.ExceptWith(ActiveKeys());
            Save(s);
            throw;
        }
        s.Off = off;
        Save(s);
    }

    public void AllOn() => SetActive(ActiveKeys().Union(OffKeys()).ToHashSet());

    /// <summary>Accepts what Windows did by itself, such as turning everything back on after a restart.</summary>
    public void Reconcile()
    {
        if (Load() is not { Off.Count: > 0 } s) return;
        int before = s.Off.Count;
        s.Off.ExceptWith(ActiveKeys());
        if (s.Off.Count != before) Save(s);
    }

    /// <summary>For when something went wrong: everything on, by any means.</summary>
    public bool Rescue()
    {
        for (int i = 0; i < 3; i++)
        {
            try { AllOn(); return true; }
            catch (Exception) { _sleep(1000); }
        }
        if (api.ApplyWindowsDefault() != 0) return false;
        try { Reconcile(); } catch (Exception) { }
        return true;
    }

    void Apply(Snapshot s, HashSet<string> wanted)
    {
        var plan = Planner.Build(s, wanted, api.Adapters(), api.ConnectedTargets());
        int rc = api.Apply(plan, allowChanges: false);
        if (rc != 0) rc = api.Apply(plan, allowChanges: true);
        if (rc != 0) throw new DisplayException(Loc.T("error.refused", rc));

        for (int i = 0; !ActiveKeys().SetEquals(wanted); i++)
        {
            if (i == 40) throw new DisplayException(Loc.T("error.timeout"));
            _sleep(250);
        }
        // Windows can still be loading profiles while a monitor wakes up, so check a second time.
        _sleep(1000);
        ApplyExtras(s);
        _sleep(1500);
        ApplyExtras(s);
    }

    void ApplyExtras(Snapshot s)
    {
        foreach (var p in api.QueryActive().Paths)
        {
            var key = api.Identify(p.TargetAdapter, p.TargetId).Key;
            if (s.Monitors.Find(m => m.Key == key) is { } saved) api.WriteExtras(p, saved.Extras, api.ReadExtras(p));
        }
    }
}

public static class Files
{
    /// <summary>Where settings, the saved layout and the error log live.</summary>
    public static string Folder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unplug");
    public static string ConfigPath => Path.Combine(Folder, "config.json");
    public static string LayoutPath => Path.Combine(Folder, "layout.json");

    /// <summary>Keeps unexpected errors where the user can find them. The file starts over once it gets large.</summary>
    public static void LogError(Exception error)
    {
        try
        {
            var path = Path.Combine(Folder, "errors.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var entry = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {Path.GetFileName(Environment.ProcessPath)}\n{error}\n\n";
            if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.WriteAllText(path, entry); else File.AppendAllText(path, entry);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Replaces the file in one step, so a crash never leaves half a file.</summary>
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = $"{path}.{Environment.ProcessId}.tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, true);
    }
}
