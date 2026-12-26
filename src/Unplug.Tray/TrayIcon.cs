using System.Diagnostics;
using System.Runtime.InteropServices;
using static Unplug.Tray.Native;

namespace Unplug.Tray;

/// <summary>The icon next to the clock, its menu and the global shortcuts. Plain Win32, so nothing heavy stays in memory.</summary>
sealed unsafe class TrayIcon
{
    const uint IconMessage = WmApp + 1, StateMessage = WmApp + 2, PauseMessage = WmApp + 3;
    const nuint RefreshTimer = 1, ResumeTimer = 2;

    static TrayIcon s_this = null!;
    readonly Worker _worker;
    readonly uint _taskbarCreated = RegisterWindowMessageW("TaskbarCreated");
    readonly List<(string Action, Hotkey Keys)> _hotkeys = [];
    nint _window, _icon;
    bool _paused;
    string? _shownError;

    public TrayIcon(Worker worker) { s_this = this; _worker = worker; }

    public int Run()
    {
        FollowSystemTheme();
        nint instance = GetModuleHandleW(null);
        // 32512 is the resource id the compiler gives the application icon.
        _icon = LoadImageW(instance, 32512, 1, GetSystemMetrics(49), GetSystemMetrics(50), 0);
        fixed (char* name = "UnplugTray")
        {
            var c = new WndClass { Size = sizeof(WndClass), Proc = &WndProc, Instance = instance, Name = name };
            RegisterClassExW(&c);
        }
        // A hidden top-level window: message-only windows do not receive display and power broadcasts.
        _window = CreateWindowExW(0x80, "UnplugTray", "Unplug", 0x80000000, 0, 0, 0, 0, 0, 0, instance, 0);
        // The installer starts this program again after an update. 11: not after a crash, a hang or a restart of Windows.
        RegisterApplicationRestart(null, 11);
        ShowIcon(NimAdd);
        _worker.Changed += () => PostMessageW(_window, StateMessage, 0, 0);
        _worker.PauseHotkeys += on => PostMessageW(_window, PauseMessage, on ? 1u : 0u, 0);
        PostMessageW(_window, StateMessage, 0, 0);

        Msg m;
        while (GetMessageW(&m, 0, 0, 0) > 0) DispatchMessageW(&m);
        return 0;
    }

    [UnmanagedCallersOnly]
    static nint WndProc(nint window, uint message, nuint w, nint l)
    {
        try { if (s_this.Handle(message, w, l) is { } result) return result; }
        catch (Exception e) { Files.LogError(e); }
        return DefWindowProcW(window, message, w, l);
    }

    nint? Handle(uint message, nuint w, nint l)
    {
        if (message == _taskbarCreated) { ShowIcon(NimAdd); return 0; }
        switch (message)
        {
            case IconMessage:
                switch ((uint)(l & 0xFFFF))
                {
                    case WmContextMenu: ShowMenu((short)(w & 0xFFFF), (short)(w >> 16 & 0xFFFF)); break;
                    case NinSelect or NinKeySelect: OpenWindow(); break;
                }
                return 0;
            case StateMessage: StateChanged(); return 0;
            case PauseMessage:
                _paused = w != 0;
                RegisterHotkeys(force: true);
                return 0;
            case WmHotkey when (int)w < _hotkeys.Count:
                var action = _hotkeys[(int)w].Action;
                _worker.Post(c => c.RunHotkey(action));
                return 0;
            case WmDisplayChange:
                // Several arrive for one change; wait until they stop.
                SetTimer(_window, RefreshTimer, 1000, 0);
                return 0;
            case WmPowerBroadcast when w == Suspend: _worker.Finish(c => c.BeforeSleep(), TimeSpan.FromSeconds(1)); return 1;
            // Monitors need a few seconds to report back after sleep.
            case WmPowerBroadcast when w == ResumeAutomatic: SetTimer(_window, ResumeTimer, 6000, 0); return 1;
            case WmTimer:
                KillTimer(_window, w);
                if (w == RefreshTimer) _worker.Post(c => c.Refresh());
                if (w == ResumeTimer) _worker.Post(c => c.AfterSleep());
                return 0;
            // The installer asks this way before it replaces or removes the program. A normal shutdown does not need it.
            case WmEndSession when w != 0 && (l & EndSessionCloseApp) != 0: Exit(); return 0;
            case WmClose:
                ShowIcon(NimDelete);
                PostQuitMessage(0);
                return 0;
        }
        return null;
    }

    void StateChanged()
    {
        RegisterHotkeys();
        ShowIcon(NimModify);
        var error = _worker.State.Error;
        if (error is not null && error != _shownError) ShowIcon(NimModify, error);
        _shownError = error;
    }

    void ShowIcon(uint message, string? error = null)
    {
        var d = new NotifyIconData { Size = sizeof(NotifyIconData), Window = _window, Id = 1, Flags = NifMessage | NifIcon | NifTip | NifShowTip, Callback = IconMessage, Icon = _icon };
        var s = _worker.State;
        int off = s.Monitors.Count(m => !m.On);
        Copy(s.Busy ? $"Unplug: {Loc.T("tray.busy")}" : off == 0 ? "Unplug" : $"Unplug: {Loc.T("tray.off", off)}", d.Tip, 128);
        if (error is not null)
        {
            d.Flags |= NifInfo;
            d.InfoFlags = 2;
            Copy("Unplug", d.InfoTitle, 64);
            Copy(error, d.Info, 256);
        }
        Shell_NotifyIconW(message, &d);
        if (message == NimAdd) { d.Version = 4; Shell_NotifyIconW(NimSetVersion, &d); }
    }

    static void Copy(string text, char* to, int size) => text.AsSpan(0, Math.Min(text.Length, size - 1)).CopyTo(new Span<char>(to, size));

    void RegisterHotkeys(bool force = false)
    {
        var wanted = new List<(string, Hotkey)>();
        if (!_paused)
        {
            var s = _worker.State;
            void Add(string action, HotkeyInfo h) { if (h.Keys is { } k) wanted.Add((action, k)); }
            foreach (var m in s.Monitors) Add(HotkeyActions.Monitor(m.Key), m.Hotkey);
            foreach (var p in s.Presets) Add(HotkeyActions.Preset(p.Id), p.Hotkey);
            Add(HotkeyActions.AllOn, s.AllOnHotkey);
            Add(HotkeyActions.NextPreset, s.NextPresetHotkey);
        }
        if (!force && wanted.SequenceEqual(_hotkeys)) return;

        for (int i = 0; i < _hotkeys.Count; i++) UnregisterHotKey(_window, i);
        _hotkeys.Clear();
        _hotkeys.AddRange(wanted);
        var taken = new HashSet<string>();
        for (int i = 0; i < _hotkeys.Count; i++)
            if (RegisterHotKey(_window, i, (uint)_hotkeys[i].Keys.Mods | ModNoRepeat, (uint)_hotkeys[i].Keys.Key) == 0) taken.Add(_hotkeys[i].Action);
        if (_paused) return;
        _worker.Post(c =>
        {
            if (taken.SetEquals(c.TakenHotkeys)) return;
            c.TakenHotkeys = taken;
            c.HotkeysChecked();
        });
    }

    void ShowMenu(int x, int y)
    {
        var s = _worker.State;
        var actions = new List<Action> { () => { } }; // id 0 means nothing was picked
        nint menu = CreatePopupMenu();
        void Item(string text, HotkeyInfo? keys, uint flags, Action run)
        {
            var label = text.Replace("&", "&&");
            if (keys is { Keys: { } k, Taken: false }) label += "\t" + k;
            AppendMenuW(menu, flags | (s.Busy ? MfGrayed : 0), (nuint)actions.Count, label);
            actions.Add(run);
        }
        void Line() => AppendMenuW(menu, MfSeparator, 0, null);

        foreach (var m in s.Monitors)
            Item($"{m.Number}  {m.Name}", m.Hotkey, m.On ? MfChecked : 0, () => _worker.Post(c => c.SetMonitor(m.Key, !m.On)));
        Line();
        foreach (var p in s.Presets)
            Item(p.Name, p.Hotkey, MftRadio | (p.Active ? MfChecked : 0), () => _worker.Post(c => c.ApplyPreset(p.Id)));
        Item(Loc.T("action.allOn"), s.AllOnHotkey, s.Monitors.All(m => m.On) ? MfGrayed : 0, () => _worker.Post(c => c.AllOn()));
        Line();
        Item(Loc.T("tray.open"), null, 0, OpenWindow);
        Item(Loc.T("tray.exit"), null, 0, Exit);

        // Without focus the menu would not close when the user clicks elsewhere.
        SetForegroundWindow(_window);
        int picked = TrackPopupMenuEx(menu, TpmReturnCmd | TpmRightButton | TpmBottomAlign | (Loc.RightToLeft ? TpmLayoutRtl : 0), x, y, _window, 0);
        DestroyMenu(menu);
        if (picked > 0 && picked < actions.Count) actions[picked]();
    }

    /// <summary>Nobody could turn the monitors back on once this process is gone, so they come back first.</summary>
    void Exit()
    {
        _worker.Finish(c => { if (c.State.Monitors.Exists(m => !m.On)) c.AllOn(); }, TimeSpan.FromSeconds(45));
        PostMessageW(_window, WmClose, 0, 0);
    }

    public static void OpenWindow()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "Unplug.exe");
        AllowSetForegroundWindow(-1);
        try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
