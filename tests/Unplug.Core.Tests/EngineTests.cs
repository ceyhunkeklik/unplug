using System.Runtime.InteropServices;
using Unplug;
using Xunit;

public class EngineTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(_dir, true);
    Engine Make(FakeApi api) => new(api, Path.Combine(_dir, "s.json"), _ => { });
    static void Off(Engine e, string key) => e.SetActive(e.ActiveKeys().Where(k => k != key).ToHashSet());
    static void On(Engine e, string key) => e.SetActive(e.ActiveKeys().Append(key).ToHashSet());

    // Left portrait, primary in the middle, right monitor with an uneven offset, one above.
    static FakeApi Desk() => new((0, 0, 2560, 1440), (-1440, -560, 1440, 2560), (2560, 213, 1920, 1080), (300, -1080, 1920, 1080));

    static string Describe(FakeApi api) => string.Join("|", api.Now.Paths.OrderBy(p => p.TargetId).Select(p =>
    {
        ReadOnlySpan<ModeInfo> modes = [api.Now.Modes[p.SourceMode], api.Now.Modes[p.TargetMode], api.Now.Modes[p.DesktopMode]];
        var e = api.Settings[p.TargetId];
        return $"{p.TargetId},{p.SourceId},{p.RefreshNum},{p.Rotation},{p.Flags},{Convert.ToHexString(MemoryMarshal.AsBytes(modes))},{e.Hdr},{e.ScaleRelative},{e.Gamma![0]}";
    }));

    [Fact]
    public void Struct_sizes_match_Windows()
    {
        Assert.Equal(72, Marshal.SizeOf<PathInfo>());
        Assert.Equal(64, Marshal.SizeOf<ModeInfo>());
    }

    /// <summary>The numbers a virtual machine reports: no virtual mode flag, but still two values in each index field.</summary>
    [Fact]
    public void Reads_the_display_of_a_virtual_machine()
    {
        var api = Desk();
        api.Now = new Topology
        {
            Paths = [new PathInfo { SourceAdapter = api.Gpu, SourceModeRaw = 0x0001FFFF, TargetAdapter = api.Gpu, TargetId = 500, TargetModeRaw = 0x0000FFFF, Flags = 1 }],
            Modes = [new ModeInfo { Type = 2, Id = 500 }, new ModeInfo { Type = 1, Width = 1024, Height = 768 }],
            AwareFlags = 0x28000,
        };
        var m = Assert.Single(Make(api).All());
        Assert.Equal((1024u, 768u, 2u), (m.Source.Width, m.Source.Height, m.Signal.Type));
        Assert.Equal(PathInfo.None, m.Path.DesktopMode);
    }

    [Theory, InlineData(500), InlineData(501), InlineData(502), InlineData(503)]
    public void Off_and_restore_gives_back_everything(int id)
    {
        var api = Desk(); var engine = Make(api); var before = Describe(api);
        Off(engine, $"mon{id}");
        Assert.Equal(3, api.Now.Paths.Length);
        Assert.NotEqual(before, Describe(api));
        engine.AllOn();
        Assert.Equal(before, Describe(api));
    }

    [Fact]
    public void Any_order_of_off_and_on_ends_where_it_started()
    {
        var api = Desk(); var engine = Make(api); var before = Describe(api);
        foreach (var k in new[] { "mon500", "mon502", "mon501" }) Off(engine, k);
        foreach (var k in new[] { "mon502", "mon500", "mon501" }) On(engine, k);
        Assert.Equal(before, Describe(api));
    }

    [Fact]
    public void Restore_works_after_adapter_ids_change()
    {
        var api = Desk(); var before = Describe(api).Length;
        Off(Make(api), "mon501");
        api.Reboot();
        Make(api).AllOn();
        Assert.Equal(4, api.Now.Paths.Length);
        Assert.Equal(-1440, api.Now.Paths.Select(p => api.Now.Modes[p.SourceMode]).Min(m => m.X));
        Assert.Equal(before, Describe(api).Length);
        Assert.All(api.Now.Modes, m => Assert.Equal(api.Gpu, m.Adapter));
    }

    [Fact]
    public void Last_monitor_is_never_turned_off()
    {
        var api = new FakeApi((0, 0, 1920, 1080), (1920, 0, 1920, 1080)); var engine = Make(api);
        Off(engine, "mon500");
        Assert.Throws<DisplayException>(() => Off(engine, "mon501"));
        Assert.Single(api.Now.Paths);
    }

    [Fact]
    public void Refused_change_leaves_nothing_marked_off()
    {
        var api = Desk(); var engine = Make(api); var before = Describe(api);
        api.Refuse = true;
        Assert.Throws<DisplayException>(() => Off(engine, "mon501"));
        Assert.Empty(engine.OffKeys());
        Assert.Equal(before, Describe(api));
    }

    [Fact]
    public void Unplugged_monitor_does_not_block_the_others()
    {
        var api = Desk(); var engine = Make(api);
        Off(engine, "mon501"); Off(engine, "mon502");
        api.Unplugged.Add(502);
        engine.AllOn();
        Assert.Equal(3, api.Now.Paths.Length);
    }

    [Fact]
    public void New_arrangement_in_Windows_replaces_the_old_reference()
    {
        var api = Desk(); var engine = Make(api);
        Off(engine, "mon502"); engine.AllOn();
        for (int i = 0; i < api.Now.Modes.Length; i++) if (api.Now.Modes[i] is { Type: 1, X: 2560 }) api.Now.Modes[i].Y = 77;
        var changed = Describe(api);
        Off(engine, "mon502"); engine.AllOn();
        Assert.Equal(changed, Describe(api));
    }

    [Fact]
    public void Restore_with_nothing_off_keeps_a_newer_arrangement()
    {
        var api = Desk(); var engine = Make(api);
        Off(engine, "mon502"); engine.AllOn();
        for (int i = 0; i < api.Now.Modes.Length; i++) if (api.Now.Modes[i] is { Type: 1, X: 2560 }) api.Now.Modes[i].Y = 77;
        var changed = Describe(api);
        engine.AllOn();
        Assert.Equal(changed, Describe(api));
    }

    [Fact]
    public void Random_desks_always_stay_valid()
    {
        var rnd = new Random(1);
        (uint, uint)[] sizes = [(1920, 1080), (2560, 1440), (3840, 2160), (1080, 1920), (3440, 1440)];
        // Desks are drawn in order so they stay the same every time, then checked in parallel because each step writes to disk.
        var desks = new List<((int X, int Y, uint W, uint H)[] Monitors, int[] Off)>();
        for (int run = 0; run < 2000; run++)
        {
            var list = new List<(int X, int Y, uint W, uint H)>();
            int x = 0;
            for (int i = 0, n = rnd.Next(2, 6); i < n; i++) { var (w, h) = sizes[rnd.Next(5)]; list.Add((x, i == 0 ? 0 : rnd.Next(-500, 500), w, h)); x += (int)w; }
            if (!FakeApi.ValidLayout(new FakeApi([.. list]).Now)) continue;
            desks.Add(([.. list], [.. Enumerable.Range(500, list.Count).OrderBy(_ => rnd.Next()).Take(list.Count - 1)]));
        }
        Assert.NotEmpty(desks);
        Parallel.For(0, desks.Count, new ParallelOptions { MaxDegreeOfParallelism = 8 }, d =>
        {
            var api = new FakeApi(desks[d].Monitors);
            var engine = new Engine(api, Path.Combine(_dir, $"s{d}.json"), _ => { });
            var before = Describe(api);
            foreach (var i in desks[d].Off) Off(engine, $"mon{i}");
            engine.AllOn();
            Assert.Equal(before, Describe(api));
        });
    }

    [Fact]
    public void Two_monitors_can_go_off_and_return_in_one_step()
    {
        var api = Desk(); var engine = Make(api); var before = Describe(api);
        engine.SetActive(new HashSet<string> { "mon500" });
        Assert.Single(api.Now.Paths);
        Assert.Equal(4, engine.All().Count);
        engine.SetActive(new HashSet<string> { "mon501", "mon503" });
        engine.AllOn();
        Assert.Equal(before, Describe(api));
        Assert.Empty(engine.OffKeys());
    }

    [Fact]
    public void Changes_made_while_a_monitor_is_off_are_kept()
    {
        var api = Desk(); var engine = Make(api);
        Off(engine, "mon501");
        api.Settings[500].Hdr = true;
        int i = Array.FindIndex(api.Now.Paths, p => p.TargetId == 500);
        api.Now.Paths[i].RefreshNum = 60000;
        engine.AllOn();
        Assert.True(api.Settings[500].Hdr);
        Assert.Equal(60000u, api.Now.Paths.First(p => p.TargetId == 500).RefreshNum);
        Assert.Equal(-1440, api.Now.Paths.Select(p => api.Now.Modes[p.SourceMode]).Min(m => m.X));
    }

    [Fact]
    public void Monitor_plugged_in_meanwhile_does_not_lose_the_ones_that_are_off()
    {
        var api = Desk(); var engine = Make(api);
        Off(engine, "mon501");
        api.Plug(600, 4480, 213, 1920, 1080);
        Off(engine, "mon502");
        engine.AllOn();
        Assert.Equal(5, api.Now.Paths.Length);
        var left = api.Now.Modes[api.Now.Paths.First(p => p.TargetId == 501).SourceMode];
        Assert.Equal((-1440, -560), (left.X, left.Y));
        Assert.Equal((ushort)2, api.Settings[501].Gamma![0]);
    }

    [Fact]
    public void Windows_turning_a_monitor_on_is_accepted()
    {
        var api = Desk(); var engine = Make(api); var full = api.Now;
        Off(engine, "mon501");
        api.Now = full;
        engine.Reconcile();
        Assert.Empty(engine.OffKeys());
        Assert.All(engine.All(), m => Assert.True(m.On));
    }
}
