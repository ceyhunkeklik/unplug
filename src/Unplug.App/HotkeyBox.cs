using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Windows.UI.Core;

namespace Unplug.App;

/// <summary>Shows a shortcut. Click it and press new keys to change it.</summary>
public sealed partial class HotkeyBox : UserControl
{
    readonly Button _button = new() { MinWidth = 190 };
    readonly Button _clear = new() { Content = new FontIcon { Glyph = "\uE711", FontSize = 12 }, Padding = new Thickness(8) };
    readonly TextBlock _note = new() { MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
    readonly Button _move = new() { Content = Loc.T("hotkey.move"), Visibility = Visibility.Collapsed };
    readonly Action<Hotkey?>? _draft;
    string _action = "";
    HotkeyInfo _info = new();
    Hotkey? _taking;
    bool _recording;

    /// <param name="align">Right in lists, left where it follows other text.</param>
    /// <param name="draft">Receives the keys instead of the background process, for a preset that is not saved yet.</param>
    public HotkeyBox(HorizontalAlignment align = HorizontalAlignment.Right, Action<Hotkey?>? draft = null)
    {
        _draft = draft;
        _note.Style = (Style)Application.Current.Resources["Secondary"];
        _note.TextAlignment = align == HorizontalAlignment.Right ? TextAlignment.Right : TextAlignment.Left;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { _button, _clear } };
        row.HorizontalAlignment = _note.HorizontalAlignment = _move.HorizontalAlignment = align;
        Content = new StackPanel { Spacing = 4, Children = { row, _note, _move } };
        ToolTipService.SetToolTip(_clear, Loc.T("hotkey.remove"));
        AutomationProperties.SetName(_clear, Loc.T("hotkey.remove"));
        _button.Click += (_, _) => Record(!_recording);
        _button.PreviewKeyDown += OnKey;
        _button.LostFocus += (_, _) => Record(false);
        _clear.Click += (_, _) => Set(null);
        _move.Click += (_, _) => Set(_taking);
        Unloaded += (_, _) => Record(false);
    }

    /// <summary>What the shortcut does, for screen readers.</summary>
    public string Purpose { set => AutomationProperties.SetHelpText(_button, value); }

    public void Show(string action, HotkeyInfo info)
    {
        (_action, _info) = (action, info);
        if (!_recording) Draw(null);
    }

    void Set(Hotkey? keys)
    {
        _taking = null;
        if (_draft is null) App.Client.Send(new Command { Cmd = Cmd.SetHotkey, Target = _action, Hotkey = keys });
        else
        {
            _info = new HotkeyInfo { Keys = keys };
            _draft(keys);
        }
        Draw(null);
    }

    void Record(bool on)
    {
        if (_recording == on) return;
        _recording = on;
        if (on) _taking = null;
        // Otherwise pressing a shortcut that is already in use would run it.
        App.Client.Send(new Command { Cmd = Cmd.PauseHotkeys, On = on });
        Draw(null);
#if UITEST
        if (on && UiTest.Keys is { } keys) DispatcherQueue.TryEnqueue(async () => { await Task.Delay(1500); Pressed(keys); });
#endif
    }

    void Draw(string? note)
    {
        _button.Content = _recording ? Loc.T("hotkey.press") : _info.Keys?.ToString() ?? Loc.T("hotkey.none");
        _clear.Visibility = _info.Keys is null || _recording ? Visibility.Collapsed : Visibility.Visible;
        var owner = _taking is { } wanted ? App.Client.State.UsedBy(wanted, _action) : null;
        note ??= _recording ? Loc.T("hotkey.esc")
            : owner is not null ? Loc.T("hotkey.usedBy", _taking!.Value.ToString(), owner)
            : _info.Taken ? Loc.T("hotkey.taken")
            : _info.Keys is { BlocksTyping: true } ? Loc.T("hotkey.altGr")
            : "";
        _note.Text = note;
        _note.Visibility = note == "" ? Visibility.Collapsed : Visibility.Visible;
        _move.Visibility = owner is null || _recording ? Visibility.Collapsed : Visibility.Visible;
    }

    void OnKey(object sender, KeyRoutedEventArgs e)
    {
        if (!_recording) return;
        e.Handled = true;
        if (e.Key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftWindows or VirtualKey.RightWindows
            or VirtualKey.LeftControl or VirtualKey.RightControl or VirtualKey.LeftShift or VirtualKey.RightShift or VirtualKey.LeftMenu or VirtualKey.RightMenu) return;
        static bool Down(VirtualKey k) => InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);
        var mods = (Down(VirtualKey.Control) ? HotkeyMods.Ctrl : 0) | (Down(VirtualKey.Menu) ? HotkeyMods.Alt : 0) | (Down(VirtualKey.Shift) ? HotkeyMods.Shift : 0)
            | (Down(VirtualKey.LeftWindows) || Down(VirtualKey.RightWindows) ? HotkeyMods.Win : 0);
        if (e.Key == VirtualKey.Escape && mods == 0) Record(false);
        else Pressed(new Hotkey(mods, (int)e.Key));
    }

    void Pressed(Hotkey keys)
    {
        if (!keys.IsValid) { Draw(Loc.T("hotkey.invalid")); return; }
        Record(false);
        // Taking a shortcut away from something else needs a second, deliberate click.
        if (App.Client.State.UsedBy(keys, _action) is null) { Set(keys); return; }
        _taking = keys;
        Draw(null);
    }
}
