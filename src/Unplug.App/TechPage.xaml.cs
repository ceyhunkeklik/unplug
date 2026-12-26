using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Unplug.App;

/// <summary>Everything known about each monitor, side by side. Reads only while it is open.</summary>
public sealed partial class TechPage : StatePage
{
    const double NameWidth = 210, ColumnWidth = 130, Gap = 16, Sides = 2 * 52;
#if UITEST
    static readonly IDisplayApi s_api = UiTest.Api;
#else
    static readonly IDisplayApi s_api = new WindowsDisplayApi();
#endif

    TechTable? _table;
    string _text = "";
    bool _reading, _again, _wide;

    public TechPage()
    {
        InitializeComponent();
        Sideways.SizeChanged += (_, _) => Fit();
        ActualThemeChanged += (_, _) => { if (_table is not null) Draw(); };
    }

    static Style Look(string key) => (Style)Application.Current.Resources[key];

    protected override async void Show(AppState s)
    {
        if (s.Busy || s.Monitors.Count == 0) return;
        // Several changes in a row need only one more reading, with the newest state.
        if (_reading) { _again = true; return; }
        _reading = true;
        try
        {
            do
            {
                _again = false;
                var known = State.Monitors;
                var table = await Task.Run(() => TechTable.Build(MonitorFactsReader.Read(s_api, new Engine(s_api, Files.LayoutPath)), known));
                if (table.ToText() is var text && text == _text) continue;
                (_table, _text) = (table, text);
                Draw();
            }
            while (_again);
        }
        // Monitors can come and go in the middle of a reading; the next state brings a new one.
        catch (DisplayException e) { Files.LogError(e); }
        finally { _reading = false; }
    }

    double Needed(bool wide) => Sides + _table!.Titles.Length * (ColumnWidth + Gap) - Gap + (wide ? NameWidth + Gap : 0);

    void Fit()
    {
        if (_table is null) return;
        Table.MinWidth = Needed(false);
        Table.Width = Math.Max(Sideways.ActualWidth, Table.MinWidth);
        Table.Height = Sideways.ActualHeight;
        if (_wide != Sideways.ActualWidth >= Needed(true)) Draw();
    }

    /// <summary>The names of the rows have their own column when there is room, and otherwise a line of their own.</summary>
    void Draw()
    {
        _wide = Sideways.ActualWidth >= Needed(true);
        int first = _wide ? 1 : 0, count = _table!.Titles.Length;

        Columns(Titles);
        Titles.Children.Clear();
        for (int i = 0; i < count; i++)
            Put(Titles, new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = _table.Titles[i], Style = Look("BodyStrongTextBlockStyle"), TextWrapping = TextWrapping.Wrap },
                    new TextBlock { Text = _table.Notes[i], Style = Look("Secondary") },
                },
            }, 0, first + i);

        Groups.Children.Clear();
        foreach (var g in _table.Groups)
        {
            var title = new TextBlock { Text = g.Title, Style = Look("BodyStrongTextBlockStyle"), Margin = new Thickness(0, 16, 0, 4) };
            AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level2);
            Groups.Children.Add(title);
            var rows = new StackPanel();
            for (int r = 0; r < g.Rows.Count; r++)
            {
                var row = g.Rows[r];
                var grid = new Grid { RowSpacing = 2 };
                Columns(grid);
                var name = new TextBlock { Text = row.Name, Style = Look("Secondary") };
                Put(grid, name, 0, 0);
                if (!_wide)
                {
                    Grid.SetColumnSpan(name, count);
                    grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                    grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
                }
                for (int i = 0; i < count; i++)
                {
                    var value = new TextBlock { Text = row.Values[i], TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
                    AutomationProperties.SetName(value, $"{row.Name}, {_table.Titles[i]}: {row.Values[i]}");
                    Put(grid, value, _wide ? 0 : 1, first + i);
                }
                rows.Children.Add(new Border
                {
                    Child = grid, Padding = new Thickness(0, 8, 0, 8), BorderThickness = new Thickness(0, r == 0 ? 0 : 1, 0, 0),
                    BorderBrush = (Brush)Application.Current.Resources["DividerStrokeColorDefaultBrush"],
                });
            }
            Groups.Children.Add(new Border { Style = Look("Card"), Padding = new Thickness(16, 4, 16, 4), Child = rows });
        }

        var edid = new StackPanel { Spacing = 12 };
        for (int i = 0; i < count; i++)
        {
            edid.Children.Add(new TextBlock { Text = _table.Titles[i], Style = Look("BodyStrongTextBlockStyle") });
            edid.Children.Add(new TextBlock { Text = _table.RawEdid[i], FontFamily = new FontFamily("Consolas"), FontSize = 12, FlowDirection = FlowDirection.LeftToRight, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap });
        }
        Groups.Children.Add(new Expander
        {
            Header = Loc.T("group.edid"), Content = edid, Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
        });

        Copy.IsEnabled = true;
        Reading.IsActive = false;
        Table.Visibility = Visibility.Visible;
        Fit();

        void Columns(Grid grid)
        {
            grid.ColumnSpacing = Gap;
            grid.ColumnDefinitions.Clear();
            if (_wide) grid.ColumnDefinitions.Add(new() { Width = new GridLength(NameWidth) });
            for (int i = 0; i < count; i++) grid.ColumnDefinitions.Add(new());
        }
        static void Put(Grid grid, FrameworkElement child, int row, int column)
        {
            Grid.SetRow(child, row);
            Grid.SetColumn(child, column);
            grid.Children.Add(child);
        }
    }

    async void Copy_Click(object sender, RoutedEventArgs e)
    {
        var data = new DataPackage();
        data.SetText(_text);
        Clipboard.SetContent(data);
        // Otherwise the text would be gone once this window is closed.
        Clipboard.Flush();
        (CopyIcon.Glyph, CopyText.Text) = ("\uE73E", Loc.T("tech.copied"));
        await Task.Delay(2000);
        (CopyIcon.Glyph, CopyText.Text) = ("\uE8C8", Loc.T("tech.copy"));
    }
}
