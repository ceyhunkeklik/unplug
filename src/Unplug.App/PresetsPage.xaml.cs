using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Unplug.App;

public sealed partial class PresetsPage : StatePage
{
    readonly Dictionary<string, Row> _rows = [];

    public PresetsPage() => InitializeComponent();

    static Style Secondary => (Style)Application.Current.Resources["Secondary"];

    protected override void Show(AppState s)
    {
        Empty.Visibility = s.Presets.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // Rows are reused while the list is the same, so a shortcut being recorded is not interrupted.
        if (!s.Presets.Select(p => p.Id).SequenceEqual(_rows.Keys))
        {
            List.Children.Clear();
            _rows.Clear();
            foreach (var p in s.Presets) List.Children.Add((_rows[p.Id] = new Row(this)).Root);
        }
        foreach (var p in s.Presets) _rows[p.Id].Show(s, p);
    }

    sealed class Row
    {
        readonly MonitorMap _map = new() { Compact = true, Interactive = false, Width = 120, Height = 60, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock _name = new() { TextTrimming = TextTrimming.CharacterEllipsis };
        readonly TextBlock _on = new() { Style = Secondary };
        readonly Button _apply = new() { MinWidth = 88, VerticalAlignment = VerticalAlignment.Center };
        readonly Button _more;
        readonly HotkeyBox _keys = new(HorizontalAlignment.Left);
        PresetInfo _preset = new();

        public Border Root { get; }

        public Row(PresetsPage page)
        {
            _apply.Click += (_, _) => Send(new Command { Cmd = Cmd.ApplyPreset, Target = _preset.Id });
            var edit = new MenuFlyoutItem { Text = Loc.T("action.edit"), Icon = new FontIcon { Glyph = "\uE70F" } };
            edit.Click += async (_, _) => await page.Edit(new Preset { Id = _preset.Id, Name = _preset.Name, On = [.. _preset.On] }, _preset.Hotkey);
            var delete = new MenuFlyoutItem { Text = Loc.T("action.delete"), Icon = new FontIcon { Glyph = "\uE74D" } };
            delete.Click += async (_, _) => await page.Delete(_preset);
            _more = new() { Content = new FontIcon { Glyph = "\uE712", FontSize = 16 }, Padding = new Thickness(8), VerticalAlignment = VerticalAlignment.Center, Flyout = new MenuFlyout { Items = { edit, delete } } };

            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _name, _on } };
            var shortcut = new Pair();
            shortcut.Children.Add(new TextBlock { Text = Loc.T("preset.shortcut"), Style = Secondary, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 0, 0) });
            shortcut.Children.Add(_keys);

            var grid = new Grid
            {
                ColumnSpacing = 16, RowSpacing = 8,
                ColumnDefinitions = { new() { Width = GridLength.Auto }, new(), new() { Width = GridLength.Auto }, new() { Width = GridLength.Auto } },
                RowDefinitions = { new() { Height = GridLength.Auto }, new() { Height = GridLength.Auto } },
            };
            Add(grid, _map, 0, 0);
            Grid.SetRowSpan(_map, 2);
            Add(grid, text, 0, 1);
            Add(grid, _apply, 0, 2);
            Add(grid, _more, 0, 3);
            Add(grid, shortcut, 1, 1);
            Grid.SetColumnSpan(shortcut, 3);
            Root = new Border { Style = (Style)Application.Current.Resources["Card"], Child = grid };
            // In a narrow window the names and the buttons need the space more than the small map does.
            Root.SizeChanged += (_, e) => _map.Visibility = e.NewSize.Width < 440 ? Visibility.Collapsed : Visibility.Visible;
        }

        static void Add(Grid grid, FrameworkElement child, int row, int column)
        {
            Grid.SetRow(child, row);
            Grid.SetColumn(child, column);
            grid.Children.Add(child);
        }

        public void Show(AppState s, PresetInfo p)
        {
            _preset = p;
            _map.Show(s.Monitors, p.On);
            var names = s.Monitors.Where(m => p.On.Contains(m.Key)).Select(m => m.Name).ToList();
            _name.Text = p.Name;
            _on.Text = names.Count == 0 ? Loc.T("preset.notConnected") : Loc.T("preset.on", string.Join(", ", names));
            _apply.Content = Loc.T(p.Active ? "preset.active" : "preset.apply");
            _apply.IsEnabled = !p.Active && !s.Busy && names.Count > 0;
            AutomationProperties.SetName(_more, Loc.T("preset.more", p.Name));
            _keys.Purpose = p.Name;
            _keys.Show(HotkeyActions.Preset(p.Id), p.Hotkey);
        }
    }

    async void New_Click(object sender, RoutedEventArgs e) =>
        await Edit(new Preset { Name = State.Presets.Count == 0 ? Loc.T("preset.gameMode") : "", On = [.. State.Monitors.Where(m => m.On).Select(m => m.Key)] }, new());

    ContentDialog Dialog(string title, string primary) => new()
    {
        XamlRoot = XamlRoot, Title = title, PrimaryButtonText = primary, CloseButtonText = Loc.T("action.cancel"), Language = App.TextLanguage,
        FlowDirection = Loc.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
        // Dialogs live outside the page, so they do not inherit a theme set on it.
        RequestedTheme = ActualTheme,
    };

    async Task Edit(Preset p, HotkeyInfo hotkey)
    {
        var monitors = State.Monitors;
        var keys = hotkey.Keys;
        var name = new TextBox { Header = Loc.T("preset.name"), Text = p.Name, MaxLength = 40 };
        var map = new MonitorMap { Height = 200 };
        var hint = new TextBlock { Text = Loc.T("preset.choose"), Style = Secondary };
        var box = new HotkeyBox(HorizontalAlignment.Left, k => keys = k) { Purpose = Loc.T("preset.shortcut") };
        box.Show(HotkeyActions.Preset(p.Id), hotkey);
        var shortcut = new StackPanel { Spacing = 8, Children = { new TextBlock { Text = Loc.T("preset.shortcut") }, box } };
        var dialog = Dialog(Loc.T(p.Id == "" ? "preset.new" : "preset.editTitle"), Loc.T("action.save"));
        // The margin keeps the scroll bar of a small window off the content.
        dialog.Content = new ScrollViewer { Content = new StackPanel { Spacing = 12, Width = 460, Margin = new Thickness(0, 0, 16, 0), Children = { name, hint, map, shortcut } } };
        dialog.DefaultButton = ContentDialogButton.Primary;
        void Check() => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(name.Text) && p.On.Count > 0;
        map.Clicked += key =>
        {
            if (!p.On.Remove(key)) p.On.Add(key);
            map.Show(monitors, p.On);
            Check();
        };
        name.TextChanged += (_, _) => Check();
        map.Show(monitors, p.On);
        Check();
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        p.Name = name.Text;
        Send(new Command { Cmd = Cmd.SavePreset, Preset = p, Hotkey = keys });
    }

    async Task Delete(PresetInfo p)
    {
        var dialog = Dialog(Loc.T("preset.deleteAsk", p.Name), Loc.T("action.delete"));
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) Send(new Command { Cmd = Cmd.DeletePreset, Target = p.Id });
    }
}
