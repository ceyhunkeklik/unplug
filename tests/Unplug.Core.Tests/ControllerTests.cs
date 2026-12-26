using Unplug;
using Xunit;

sealed class FakeWindows : IWindowApi
{
    public Dictionary<nint, WindowPlace> Now = [];
    public Dictionary<nint, WindowPlace> Read() => new(Now);
    public void Move(nint window, WindowPlace place) => Now[window] = place;
}

sealed class FakeGuard : IGuard
{
    public static int Open;
    public FakeGuard() => Open++;
    public void Cancel() => Open--;
    public void Dispose() { }
}

[Collection("Language")]
public class ControllerTests : IDisposable
{
    readonly string _dir = Directory.CreateTempSubdirectory().FullName;
    readonly FakeApi _api = new((0, 0, 2560, 1440), (-1920, 0, 1920, 1080), (2560, 0, 1920, 1080));
    readonly FakeWindows _windows = new();
    Controller Make() => new(new Engine(_api, Path.Combine(_dir, "s.json"), _ => { }), new WindowKeeper(_windows), Path.Combine(_dir, "c.json"), () => new FakeGuard());
    public void Dispose() => Directory.Delete(_dir, true);

    static WindowPlace At(int x, int y, WindowShow show = WindowShow.Normal) => new(new(x, y, x + 800, y + 600), new(x, y, x + 800, y + 600), show, 1);
    string[] Active() => [.. _api.Now.Paths.Select(p => $"mon{p.TargetId}").Order()];

    [Fact]
    public void Starts_even_when_Windows_cannot_list_the_displays_yet()
    {
        _api.Unreachable = true;
        var c = Make();
        Assert.Equal("unreachable", c.State.Error);
        _api.Unreachable = false;
        c.Refresh();
        Assert.NotEmpty(c.State.Monitors);
        Assert.Null(c.State.Error);
    }

    [Fact]
    public void Numbers_follow_the_desk_and_do_not_shift()
    {
        var c = Make();
        Assert.Equal(["mon501", "mon500", "mon502"], c.State.Monitors.Select(m => m.Key));
        c.SetMonitor("mon501", false);
        Assert.Equal(3, c.State.Monitors.Count);
        Assert.Equal([1, 2, 3], Make().State.Monitors.Select(m => m.Number));
        Assert.False(Make().State.Monitors[0].On);
    }

    [Fact]
    public void Preset_applies_and_cycles_back_to_everything()
    {
        var c = Make();
        c.Run(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Name = " Games ", On = ["mon500"] } });
        c.Run(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Name = "Work", On = ["mon500", "mon502"] } });
        c.NextPreset();
        Assert.Equal(["mon500"], Active());
        Assert.Equal("Games", c.State.Presets.Single(p => p.Active).Name);
        c.NextPreset();
        Assert.Equal(["mon500", "mon502"], Active());
        c.NextPreset();
        Assert.Equal(3, Active().Length);
        Assert.Equal(2, Make().State.Presets.Count);
    }

    [Fact]
    public void Suggested_preset_name_follows_the_language()
    {
        var c = Make();
        void Language(string tag) => c.Run(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { Language = tag } });
        void Save(string name) => c.Run(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Id = "a", Name = name, On = ["mon500"] } });
        Language("tr-TR");
        Save(Loc.T("preset.gameMode"));
        Assert.Equal("Oyun Modu", c.State.Presets[0].Name);
        Language("en-US");
        Assert.Equal("Game mode", c.State.Presets[0].Name);
        Save("Oyun");
        Language("de-DE");
        Assert.Equal("Oyun", c.State.Presets[0].Name);
        Language("en-US");
    }

    [Fact]
    public void Last_monitor_gives_an_error_and_stays_on()
    {
        var c = Make();
        c.SetMonitor("mon501", false); c.SetMonitor("mon502", false); c.SetMonitor("mon500", false);
        Assert.NotNull(c.State.Error);
        Assert.Equal(["mon500"], Active());
        Assert.Equal(0, FakeGuard.Open);
    }

    [Fact]
    public void Shortcut_moves_instead_of_doing_two_things()
    {
        var c = Make();
        var first = c.State.Monitors[0].Hotkey.Keys!.Value;
        c.Run(new Command { Cmd = Cmd.SetHotkey, Target = HotkeyActions.AllOn, Hotkey = first });
        Assert.Null(c.State.Monitors[0].Hotkey.Keys);
        Assert.Equal(first, c.State.AllOnHotkey.Keys);
        Assert.Equal(c.Hotkeys().Count(), c.Hotkeys().Select(h => h.Keys).Distinct().Count());
        Assert.True(new Hotkey(HotkeyMods.Ctrl | HotkeyMods.Alt, '7').BlocksTyping);
        Assert.False(first.BlocksTyping);
    }

    [Theory, InlineData(true, 2), InlineData(false, 3)]
    public void After_sleep_the_setting_decides(bool keep, int expected)
    {
        var c = Make(); var full = _api.Now;
        c.Run(new Command { Cmd = Cmd.SetSettings, Settings = new Settings { KeepOffAfterSleep = keep } });
        c.SetMonitor("mon501", false);
        c.BeforeSleep();
        _api.Now = full;
        c.AfterSleep();
        Assert.Equal(expected, Active().Length);
    }

    [Fact]
    public void Windows_return_to_the_monitor_that_comes_back()
    {
        var c = Make();
        _windows.Now = new() { [1] = At(-1800, 50), [2] = At(-1500, 100), [3] = At(100, 100), [4] = At(-1900, 0, WindowShow.Maximized) };
        // Windows pushes the orphans to the main monitor at the moment of the change.
        _api.OnApply = () => { foreach (var w in new nint[] { 1, 2, 4 }) _windows.Now[w] = At(10 * (int)w, 10); };
        c.SetMonitor("mon501", false);
        _api.OnApply = null;
        _windows.Now[2] = At(700, 700); // the user moves this one
        c.SetMonitor("mon502", false);
        c.AllOn();
        Assert.Equal(At(-1800, 50), _windows.Now[1]);
        Assert.Equal(At(700, 700), _windows.Now[2]);
        Assert.Equal(At(100, 100), _windows.Now[3]);
        Assert.Equal(At(-1900, 0, WindowShow.Maximized), _windows.Now[4]);
    }

    [Fact]
    public void Windows_follow_their_monitor_when_the_main_one_goes_off()
    {
        var c = Make();
        _windows.Now = new() { [1] = At(2700, 50) };
        c.SetMonitor("mon500", false);
        var m = _api.Now.Modes[_api.Now.Paths.First(p => p.TargetId == 502).SourceMode];
        Assert.Equal(m.X + 140, _windows.Now[1].Rect.Left);
        c.AllOn();
        Assert.Equal(At(2700, 50), _windows.Now[1]);
    }

    [Fact]
    public void State_and_commands_survive_the_pipe_format()
    {
        var s = Protocol.DecodeState(Protocol.Encode(Make().State))!;
        Assert.Equal(3, s.Monitors.Count);
        Assert.Equal(new Hotkey(HotkeyMods.Ctrl | HotkeyMods.Alt | HotkeyMods.Shift, '1'), s.Monitors[0].Hotkey.Keys);
        var c = Protocol.DecodeCommand(Protocol.Encode(new Command { Cmd = Cmd.SavePreset, Preset = new Preset { Name = "Ğ\n", On = ["a"] } }))!;
        Assert.Equal("Ğ\n", c.Preset!.Name);
        Assert.DoesNotContain('\n', Protocol.Encode(c));
    }
}
