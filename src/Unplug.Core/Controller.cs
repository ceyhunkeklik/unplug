namespace Unplug;

/// <summary>
/// Everything the app can do. Not thread safe: the background process calls it from one worker thread.
/// </summary>
public sealed class Controller
{
    const string SuggestedName = "preset.gameMode";

    readonly Engine _engine;
    readonly WindowKeeper _keeper;
    readonly string _configPath;
    readonly Func<IGuard> _guard;
    readonly Config _config;
    HashSet<string> _offBeforeSleep = [];

    public Controller(Engine engine, WindowKeeper keeper, string configPath, Func<IGuard> guard)
    {
        (_engine, _keeper, _configPath, _guard) = (engine, keeper, configPath, guard);
        _config = Config.Load(configPath);
        Loc.Use(_config.Settings.Language);
        try
        {
            _engine.Reconcile();
            State = BuildState(null);
        }
        // Displays can be out of reach for a moment at sign-in. The next refresh fills in the rest.
        catch (DisplayException e) { State = new AppState { Settings = _config.Settings, Error = e.Message }; }
    }

    public AppState State { get; private set; }
    public event Action? Changed;

    /// <summary>Set by the background process: actions whose shortcut Windows refused.</summary>
    public IReadOnlySet<string> TakenHotkeys { get; set; } = new HashSet<string>();

    public IEnumerable<(string Action, Hotkey Keys)> Hotkeys()
    {
        var actions = _config.Monitors.Select(HotkeyActions.Monitor)
            .Concat(_config.Presets.Select(p => HotkeyActions.Preset(p.Id)))
            .Append(HotkeyActions.AllOn).Append(HotkeyActions.NextPreset);
        foreach (var a in actions) if (HotkeyFor(a) is { } k) yield return (a, k);
    }

    Hotkey? HotkeyFor(string action)
    {
        if (_config.Hotkeys.TryGetValue(action, out var set)) return set;
        // Defaults use three modifiers because Ctrl+Alt alone is AltGr.
        const HotkeyMods mods = HotkeyMods.Ctrl | HotkeyMods.Alt | HotkeyMods.Shift;
        if (action == HotkeyActions.AllOn) return new(mods, '0');
        if (action == HotkeyActions.NextPreset) return new(mods, 'P');
        int i = _config.Monitors.FindIndex(m => HotkeyActions.Monitor(m) == action);
        return i is >= 0 and < 9 ? new Hotkey(mods, '1' + i) : null;
    }

    public void RunHotkey(string action)
    {
        if (action == HotkeyActions.AllOn) AllOn();
        else if (action == HotkeyActions.NextPreset) NextPreset();
        else if (action.StartsWith("preset:", StringComparison.Ordinal)) ApplyPreset(action["preset:".Length..]);
        else if (action.StartsWith("monitor:", StringComparison.Ordinal) && State.Monitors.Find(m => m.Key == action["monitor:".Length..]) is { } m) SetMonitor(m.Key, !m.On);
    }

    public void Run(Command c)
    {
        switch (c.Cmd)
        {
            case Cmd.SetMonitor: SetMonitor(c.Target, c.On); break;
            case Cmd.ApplyPreset: ApplyPreset(c.Target); break;
            case Cmd.AllOn: AllOn(); break;
            case Cmd.Refresh: Refresh(); break;
            case Cmd.SavePreset when c.Preset is { On.Count: > 0 } p && !string.IsNullOrWhiteSpace(p.Name): SavePreset(p, c.Hotkey); break;
            case Cmd.DeletePreset:
                _config.Presets.RemoveAll(p => p.Id == c.Target);
                _config.Hotkeys.Remove(HotkeyActions.Preset(c.Target));
                SaveConfig();
                break;
            case Cmd.SetHotkey: SetHotkey(c.Target, c.Hotkey); SaveConfig(); break;
            case Cmd.SetSettings when c.Settings is { } s: _config.Settings = s; Loc.Use(s.Language); SaveConfig(); break;
            case Cmd.Rename:
                if (string.IsNullOrWhiteSpace(c.Text)) _config.Labels.Remove(c.Target); else _config.Labels[c.Target] = c.Text.Trim();
                SaveConfig();
                break;
        }
    }

    void SavePreset(Preset p, Hotkey? keys)
    {
        // The suggested name is stored as empty, so it follows the language until the user picks another one.
        p.Name = p.Name.Trim() == Loc.T(SuggestedName) ? "" : p.Name.Trim();
        if (p.Id == "") p.Id = Guid.NewGuid().ToString("N")[..8];
        int i = _config.Presets.FindIndex(x => x.Id == p.Id);
        if (i >= 0) _config.Presets[i] = p; else _config.Presets.Add(p);
        if (HotkeyFor(HotkeyActions.Preset(p.Id)) != keys) SetHotkey(HotkeyActions.Preset(p.Id), keys);
        SaveConfig();
    }

    void SetHotkey(string action, Hotkey? keys)
    {
        if (keys is { IsValid: false }) return;
        // One shortcut does one thing, so taking it here removes it wherever else it was.
        if (keys is { } k)
            foreach (var other in Hotkeys().Where(h => h.Keys == k && h.Action != action).ToList()) _config.Hotkeys[other.Action] = null;
        _config.Hotkeys[action] = keys;
    }

    void SaveConfig()
    {
        _config.Save(_configPath);
        Publish(null);
    }

    public void SetMonitor(string key, bool on)
    {
        var wanted = _engine.ActiveKeys();
        if (on ? wanted.Add(key) : wanted.Remove(key)) Change(wanted);
        else Refresh();
    }

    public void ApplyPreset(string id)
    {
        if (_config.Presets.Find(p => p.Id == id) is { } p) Change(p.On);
    }

    public void AllOn() => Change(_engine.ActiveKeys().Union(_engine.OffKeys()).ToHashSet());

    /// <summary>Steps through "everything on" and then each preset.</summary>
    public void NextPreset()
    {
        if (_config.Presets.Count == 0) return;
        int now = State.Presets.FindIndex(p => p.Active);
        if (now + 1 < _config.Presets.Count) ApplyPreset(_config.Presets[now + 1].Id);
        else if (State.Monitors.Any(m => !m.On)) AllOn();
        else ApplyPreset(_config.Presets[0].Id);
    }

    public void Refresh()
    {
        _engine.Reconcile();
        Publish(null);
    }

    public void BeforeSleep() => _offBeforeSleep = _engine.OffKeys();

    /// <summary>Windows may turn every monitor on when it wakes up. This turns the same ones off again, once.</summary>
    public void AfterSleep()
    {
        var off = _offBeforeSleep;
        _offBeforeSleep = [];
        var active = _engine.ActiveKeys();
        if (_config.Settings.KeepOffAfterSleep && active.Overlaps(off) && !active.IsSubsetOf(off)) Change(active.Except(off).ToHashSet());
        else Refresh();
    }

    void Change(IReadOnlySet<string> wanted)
    {
        string? error = null;
        State.Busy = true;
        State.Error = null;
        Changed?.Invoke();
        try
        {
            var before = _engine.ActiveKeys();
            using var guard = _guard();
            try
            {
                bool windows = _config.Settings.RestoreWindows;
                if (windows) _keeper.BeforeChange(_engine.Active());
                _engine.SetActive(wanted);
                if (windows) _keeper.AfterChange(_engine.Active());
            }
            catch (Exception e)
            {
                error = e is DisplayException ? e.Message : Loc.T("error.unexpected", e.Message);
                bool untouched = false;
                try { untouched = _engine.ActiveKeys().SetEquals(before); } catch (Exception) { }
                if (!untouched) error += " " + Loc.T(_engine.Rescue() ? "error.allBack" : "error.extend");
            }
            guard.Cancel();
        }
        catch (DisplayException e) { error = e.Message; }
        Publish(error);
    }

    void Publish(string? error)
    {
        State = BuildState(error);
        Changed?.Invoke();
    }

    AppState BuildState(string? error)
    {
        var monitors = _engine.All();
        // New monitors are numbered left to right, top to bottom.
        var unseen = monitors.Where(m => !_config.Monitors.Contains(m.Key)).OrderBy(m => m.Source.X).ThenBy(m => m.Source.Y).Select(m => m.Key).ToList();
        if (unseen.Count > 0)
        {
            _config.Monitors.AddRange(unseen);
            _config.Save(_configPath);
        }
        var on = monitors.Where(m => m.On).Select(m => m.Key).ToHashSet();
        var known = monitors.Select(m => m.Key).ToHashSet();
        return new AppState
        {
            Monitors = [.. monitors.Select(Describe).OrderBy(m => m.Number)],
            Presets = [.. _config.Presets.Select(p => new PresetInfo
            {
                Id = p.Id, Name = p.Name == "" ? Loc.T(SuggestedName) : p.Name, On = p.On, Active = on.SetEquals(p.On.Where(known.Contains)), Hotkey = Info(HotkeyActions.Preset(p.Id)),
            })],
            Settings = _config.Settings,
            AllOnHotkey = Info(HotkeyActions.AllOn),
            NextPresetHotkey = Info(HotkeyActions.NextPreset),
            Error = error,
        };
    }

    /// <summary>Call after <see cref="TakenHotkeys"/> changes.</summary>
    public void HotkeysChecked() => Publish(State.Error);

    HotkeyInfo Info(string action) => new() { Keys = HotkeyFor(action), Taken = TakenHotkeys.Contains(action) };

    MonitorInfo Describe(MonitorState m)
    {
        var (s, e) = (m.Source, m.Extras);
        var edid = Edid.Parse(WindowsDisplayApi.ReadEdid(m.Key));
        var details = new List<Detail>();
        void Add(string key, string? value) { if (!string.IsNullOrEmpty(value)) details.Add(new(Loc.T(key), Loc.Ltr(value))); }
        Add("row.desktopResolution", $"{s.Width} × {s.Height}");
        Add("row.refreshRate", $"{Loc.Number(m.Hz)} Hz");
        Add("row.position", $"{s.X}, {s.Y}");
        Add("row.orientation", TechTable.Orientation(m.Path.Rotation));
        Add("row.scale", e.ScalePercent is { } scale ? TechTable.Percent(scale) : null);
        Add("row.hdr", TechTable.Hdr(e));
        Add("row.bits", e.BitsPerColor > 0 ? $"{e.BitsPerColor} bit" : null);
        Add("row.profile", e.ColorProfile is { } c ? TechTable.FileName(c) : null);
        Add("row.connector", TechTable.Connector(m.Path.OutputTechnology));
        Add("row.graphicsCard", e.GraphicsCard);
        Add("row.diagonal", edid?.Inches is { } inches ? Loc.T("value.inches", Loc.Number(inches, "0.0")) : null);
        Add("row.made", edid?.Year?.ToString());
        return new MonitorInfo
        {
            Key = m.Key,
            Number = _config.Monitors.IndexOf(m.Key) + 1,
            Name = _config.Labels.GetValueOrDefault(m.Key, TechTable.NameOf(m.Name, m.Path.OutputTechnology)),
            On = m.On,
            Primary = s is { X: 0, Y: 0 },
            X = s.X, Y = s.Y, Width = (int)s.Width, Height = (int)s.Height,
            Summary = Loc.Ltr($"{s.Width} × {s.Height} · {Loc.Number(m.Hz, "0")} Hz" + (e.Hdr == true ? " · HDR" : "")),
            Details = details,
            Hotkey = Info(HotkeyActions.Monitor(m.Key)),
        };
    }
}
