using Microsoft.UI.Xaml;

namespace Unplug.App;

public sealed partial class MonitorsPage : StatePage
{
    readonly Dictionary<string, MonitorCard> _cards = [];

    public MonitorsPage()
    {
        InitializeComponent();
        Map.Clicked += key =>
        {
            if (State.Monitors.Find(m => m.Key == key) is { } m) Send(new Command { Cmd = Cmd.SetMonitor, Target = key, On = !m.On });
        };
    }

    protected override void Show(AppState s)
    {
        var on = s.Monitors.Where(m => m.On).Select(m => m.Key).ToHashSet();
        Map.Show(s.Monitors, on);
        Map.IsEnabled = !s.Busy;
        AllOn.IsEnabled = !s.Busy && on.Count < s.Monitors.Count;

        // Cards are kept between updates so an open one stays open.
        foreach (var gone in _cards.Keys.Where(k => s.Monitors.All(m => m.Key != k)).ToList())
        {
            List.Children.Remove(_cards[gone]);
            _cards.Remove(gone);
        }
        for (int i = 0; i < s.Monitors.Count; i++)
        {
            var m = s.Monitors[i];
            if (!_cards.TryGetValue(m.Key, out var card))
            {
                _cards[m.Key] = card = new MonitorCard();
                List.Children.Insert(i, card);
            }
            card.Show(m, canSwitch: !s.Busy && !(m.On && on.Count == 1));
        }
    }

    void AllOn_Click(object sender, RoutedEventArgs e) => Send(new Command { Cmd = Cmd.AllOn });
}
