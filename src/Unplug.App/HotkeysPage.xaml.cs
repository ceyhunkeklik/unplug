using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Unplug.App;

public sealed partial class HotkeysPage : StatePage
{
    readonly Dictionary<string, (TextBlock Title, HotkeyBox Box)> _rows = [];

    public HotkeysPage() => InitializeComponent();

    protected override void Show(AppState s)
    {
        var rows = new List<(string Action, string Title, string Text, HotkeyInfo Info)>();
        foreach (var m in s.Monitors) rows.Add((HotkeyActions.Monitor(m.Key), $"{m.Number}. {m.Name}", Loc.T("hotkey.toggle"), m.Hotkey));
        foreach (var p in s.Presets) rows.Add((HotkeyActions.Preset(p.Id), p.Name, Loc.T("hotkey.applyPreset"), p.Hotkey));
        rows.Add((HotkeyActions.NextPreset, Loc.T("hotkey.next"), Loc.T("hotkey.nextHint"), s.NextPresetHotkey));
        rows.Add((HotkeyActions.AllOn, Loc.T("action.allOn"), Loc.T("hotkey.allOnHint"), s.AllOnHotkey));

        // Rows are reused while the list is the same, so a shortcut being recorded is not interrupted.
        if (!rows.Select(r => r.Action).SequenceEqual(_rows.Keys))
        {
            List.Children.Clear();
            _rows.Clear();
            foreach (var r in rows) List.Children.Add(Row(r.Action, r.Text));
        }
        foreach (var r in rows)
        {
            _rows[r.Action].Title.Text = r.Title;
            _rows[r.Action].Box.Purpose = r.Title;
            _rows[r.Action].Box.Show(r.Action, r.Info);
        }
    }

    Border Row(string action, string text)
    {
        var title = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
        var box = new HotkeyBox { VerticalAlignment = VerticalAlignment.Center };
        _rows[action] = (title, box);
        var grid = new Grid { ColumnSpacing = 16, ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
        grid.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, new TextBlock { Text = text, Style = (Style)Application.Current.Resources["Secondary"] } },
        });
        Grid.SetColumn(box, 1);
        grid.Children.Add(box);
        return new Border { Style = (Style)Application.Current.Resources["Card"], Child = grid };
    }
}
