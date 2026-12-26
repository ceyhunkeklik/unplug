namespace Unplug;

/// <summary>One monitor taken from a snapshot, optionally with a different desktop position.</summary>
public readonly record struct Part(Snapshot From, int Index, (int X, int Y)? Position = null);

/// <summary>Builds display topologies out of saved ones. Pure logic, no Windows calls.</summary>
public static class Planner
{
    public static Topology Build(Snapshot snap, IReadOnlySet<string> wanted, IReadOnlyDictionary<string, Luid> adaptersNow, IReadOnlyList<Target> targetsNow)
    {
        var parts = snap.Monitors.Select((m, i) => (m.Key, i)).Where(m => wanted.Contains(m.Key)).Select(m => new Part(snap, m.i)).ToList();
        if (parts.Count == 0) throw new DisplayException(Loc.T("error.lastOne"));
        var t = Combine(parts, adaptersNow, targetsNow);
        // A full restore must stay exactly what was saved, so only partial or assembled layouts are adjusted.
        if (parts.Count != snap.Monitors.Count || snap.Assembled) CloseGaps(t);
        return t;
    }

    public static Topology Combine(IEnumerable<Part> parts, IReadOnlyDictionary<string, Luid> adaptersNow, IReadOnlyList<Target> targetsNow)
    {
        var paths = new List<PathInfo>();
        var modes = new List<ModeInfo>();
        var moved = new Dictionary<(Snapshot, int), int>();
        var sources = new Dictionary<(Luid, uint), (Snapshot, int)>();
        var saved = new Dictionary<Snapshot, Topology>();
        uint aware = 0;

        foreach (var part in parts)
        {
            var snap = part.From;
            if (!saved.TryGetValue(snap, out var t)) saved[snap] = t = snap.Topology;
            aware = t.AwareFlags;
            Luid Now(Luid old) => snap.Adapters.TryGetValue(Snapshot.LuidKey(old), out var path) && adaptersNow.TryGetValue(path, out var now) ? now : old;

            var p = t.Paths[part.Index];
            p.SourceAdapter = Now(p.SourceAdapter);
            p.TargetAdapter = Now(p.TargetAdapter);
            var hit = targetsNow.FirstOrDefault(x => x.Key == snap.Monitors[part.Index].Key);
            if (hit.Key is not null) { p.TargetAdapter = hit.Adapter; p.TargetId = hit.Id; }

            // Two monitors sharing a source would mirror each other. That is only right if they did so when saved.
            var origin = (snap, p.SourceMode);
            uint wantedId = p.SourceId;
            for (uint id = 0; sources.TryGetValue((p.SourceAdapter, p.SourceId), out var owner) && owner != origin; id++) p.SourceId = id;
            bool renumbered = p.SourceId != wantedId;
            sources[(p.SourceAdapter, p.SourceId)] = origin;

            int Take(int old, uint? newId, bool isSource)
            {
                if (old == PathInfo.None) return PathInfo.None;
                if (moved.TryGetValue((snap, old), out var done)) return done;
                var m = t.Modes[old];
                m.Adapter = Now(m.Adapter);
                if (newId is { } id) m.Id = id;
                if (isSource && part.Position is { } at) (m.X, m.Y) = at;
                modes.Add(m);
                return moved[(snap, old)] = modes.Count - 1;
            }
            p.SourceMode = Take(p.SourceMode, renumbered ? p.SourceId : null, true);
            p.TargetMode = Take(p.TargetMode, p.TargetId, false);
            p.DesktopMode = Take(p.DesktopMode, p.TargetId, false);
            p.Flags |= PathInfo.Active;
            paths.Add(p);
        }
        return new Topology { Paths = [.. paths], Modes = [.. modes], AwareFlags = aware };
    }

    /// <summary>
    /// Windows needs a primary at (0,0) and monitors that touch without overlapping.
    /// Monitors keep their place where possible and otherwise move the shortest distance.
    /// </summary>
    public static void CloseGaps(Topology t)
    {
        var modes = t.Modes;
        var src = t.Paths.Select(p => p.SourceMode).Where(i => i != PathInfo.None).Distinct().ToList();
        if (src.Count == 0) return;
        int primary = src.FindIndex(i => modes[i].X == 0 && modes[i].Y == 0);
        int anchor = src[Math.Max(primary, 0)];
        int dx = modes[anchor].X, dy = modes[anchor].Y;
        foreach (var i in src) { modes[i].X -= dx; modes[i].Y -= dy; }

        var placed = new List<int> { anchor };
        var left = src.Where(i => i != anchor).ToList();
        while (left.Count > 0)
        {
            var best = (Dist: long.MaxValue, Mode: -1, X: 0, Y: 0);
            foreach (var i in left)
                foreach (var (x, y) in Candidates(modes, i, placed))
                {
                    long ddx = x - modes[i].X, ddy = y - modes[i].Y, d = ddx * ddx + ddy * ddy;
                    if (d < best.Dist && placed.All(q => !Overlaps(modes[i], x, y, modes[q]))) best = (d, i, x, y);
                }
            modes[best.Mode].X = best.X;
            modes[best.Mode].Y = best.Y;
            placed.Add(best.Mode);
            left.Remove(best.Mode);
        }
    }

    static IEnumerable<(int X, int Y)> Candidates(ModeInfo[] modes, int i, List<int> placed)
    {
        var m = modes[i];
        int w = (int)m.Width, h = (int)m.Height;
        foreach (var q in placed)
        {
            var p = modes[q];
            int pr = p.X + (int)p.Width, pb = p.Y + (int)p.Height;
            // Slide along the edge, but keep a shared edge the mouse can cross.
            int sy = Math.Min(h, (int)p.Height) / 4, sx = Math.Min(w, (int)p.Width) / 4;
            bool touchesX = m.X == pr || m.X + w == p.X, touchesY = m.Y == pb || m.Y + h == p.Y;
            if (touchesX && m.Y < pb && m.Y + h > p.Y || touchesY && m.X < pr && m.X + w > p.X) yield return (m.X, m.Y);
            int y = Math.Clamp(m.Y, p.Y - h + sy, pb - sy), x = Math.Clamp(m.X, p.X - w + sx, pr - sx);
            yield return (pr, y);
            yield return (p.X - w, y);
            yield return (x, pb);
            yield return (x, p.Y - h);
        }
    }

    static bool Overlaps(ModeInfo m, int x, int y, ModeInfo p) =>
        x < p.X + (int)p.Width && x + (int)m.Width > p.X && y < p.Y + (int)p.Height && y + (int)m.Height > p.Y;
}
