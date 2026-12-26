using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Unplug.App;

public sealed partial class MonitorCard : UserControl
{
    MonitorInfo _monitor = new();
    bool _updating;

    public MonitorCard() => InitializeComponent();

    public void Show(MonitorInfo m, bool canSwitch)
    {
        _updating = true;
        _monitor = m;
        Number.Text = m.Number.ToString();
        Title.Text = m.Name;
        Summary.Text = m.Primary ? $"{m.Summary} · {Loc.T("monitor.main")}" : m.Summary;
        Switch.IsOn = m.On;
        Switch.IsEnabled = canSwitch;
        AutomationProperties.SetName(Switch, m.Name);
        AutomationProperties.SetName(Card, m.Name);
        if (Label.FocusState == FocusState.Unfocused) Label.Text = m.Name;

        Details.Children.Clear();
        Details.RowDefinitions.Clear();
        for (int i = 0; i < m.Details.Count; i++)
        {
            if (i % 3 == 0) Details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = m.Details[i].Name, Style = (Style)Application.Current.Resources["Secondary"] },
                    new TextBlock { Text = m.Details[i].Value, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true },
                },
            };
            Grid.SetRow(cell, i / 3);
            Grid.SetColumn(cell, i % 3);
            Details.Children.Add(cell);
        }
        _updating = false;
    }

    void Switch_Toggled(object sender, RoutedEventArgs e)
    {
        if (!_updating) App.Client.Send(new Command { Cmd = Cmd.SetMonitor, Target = _monitor.Key, On = Switch.IsOn });
    }

    void Rename()
    {
        if (Label.Text.Trim() != _monitor.Name) App.Client.Send(new Command { Cmd = Cmd.Rename, Target = _monitor.Key, Text = Label.Text });
    }

    void Label_LostFocus(object sender, RoutedEventArgs e) => Rename();
    void Label_KeyDown(object sender, KeyRoutedEventArgs e) { if (e.Key == VirtualKey.Enter) Rename(); }
}
