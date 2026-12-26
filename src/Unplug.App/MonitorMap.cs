using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;

namespace Unplug.App;

/// <summary>The desk drawn to scale. Monitors that are on are filled, monitors that are off are only an outline.</summary>
public sealed partial class MonitorMap : UserControl
{
    readonly Canvas _canvas = new();
    IReadOnlyList<MonitorInfo> _monitors = [];
    IReadOnlySet<string> _on = new HashSet<string>();

    public MonitorMap()
    {
        Content = _canvas;
        // It shows the real desk, so it is never mirrored for right-to-left languages.
        FlowDirection = FlowDirection.LeftToRight;
        SizeChanged += (_, _) => Draw();
        ActualThemeChanged += (_, _) => Draw();
    }

    /// <summary>Only number labels, for thumbnails.</summary>
    public bool Compact { get; set; }
    public bool Interactive { get; set; } = true;
    public event Action<string>? Clicked;

    public void Show(IReadOnlyList<MonitorInfo> monitors, IReadOnlySet<string> on)
    {
        (_monitors, _on) = (monitors, on);
        Draw();
    }

    void Draw()
    {
        _canvas.Children.Clear();
        var shown = _monitors.Where(m => m.Width > 0 && m.Height > 0).ToList();
        if (shown.Count == 0 || ActualWidth < 1 || ActualHeight < 1) return;
        double left = shown.Min(m => m.X), top = shown.Min(m => m.Y);
        double width = shown.Max(m => m.X + m.Width) - left, height = shown.Max(m => m.Y + m.Height) - top;
        double scale = Math.Min(ActualWidth / width, ActualHeight / height);
        double x0 = (ActualWidth - width * scale) / 2, y0 = (ActualHeight - height * scale) / 2, gap = Compact ? 1 : 3;

        foreach (var m in shown)
        {
            var tile = Tile(m, _on.Contains(m.Key), m.Width * scale - 2 * gap, m.Height * scale - 2 * gap);
            Canvas.SetLeft(tile, x0 + (m.X - left) * scale + gap);
            Canvas.SetTop(tile, y0 + (m.Y - top) * scale + gap);
            _canvas.Children.Add(tile);
        }
    }

    FrameworkElement Tile(MonitorInfo m, bool on, double w, double h)
    {
        (w, h) = (Math.Max(w, 8), Math.Max(h, 8));
        FrameworkElement label;
        TextBlock? state = null;
        var stateText = Loc.T(on ? m.Primary ? "monitor.main" : "state.on" : "state.off");
        var number = new TextBlock { Text = m.Number.ToString(), HorizontalAlignment = HorizontalAlignment.Center, FontWeight = FontWeights.SemiBold, FontSize = Math.Clamp(h * (Compact ? 0.45 : 0.24), 9, 40) };
        if (Compact || h < 70 || w < 90) label = number;
        else
        {
            label = new StackPanel
            {
                Children =
                {
                    number,
                    new TextBlock { Text = m.Name, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13 },
                    (state = new TextBlock { Text = stateText, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Opacity = 0.8 }),
                },
            };
        }
        label.VerticalAlignment = VerticalAlignment.Center;

        // A style lets theme resources follow light, dark and high contrast modes.
        var button = new MapTile
        {
            Style = (Style)XamlReader.Load(on ? OnStyle : OffStyle),
            Width = w, Height = h, Content = label, Padding = new Thickness(Compact ? 0 : 6),
            MinWidth = 0, MinHeight = 0,
            CornerRadius = new CornerRadius(Compact ? 3 : 8),
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            IsHitTestVisible = Interactive, IsTabStop = Interactive,
        };
        AutomationProperties.SetName(button, $"{m.Number}, {m.Name}, {stateText}");
        if (Interactive)
        {
            var action = Loc.T(on ? "action.turnOff" : "action.turnOn");
            ToolTipService.SetToolTip(button, action);
            button.Click += (_, _) => Clicked?.Invoke(m.Key);
            // Under the pointer the tile lifts a little and says what a click does.
            void Hover(bool over)
            {
                button.CenterPoint = new((float)w / 2, (float)h / 2, 0);
                button.Scale = over ? new(1.03f, 1.03f, 1) : new(1);
                Canvas.SetZIndex(button, over ? 1 : 0);
                if (state is not null) (state.Text, state.Opacity) = over ? (action, 1) : (stateText, 0.8);
            }
            button.ScaleTransition = new Vector3Transition();
            button.PointerEntered += (_, _) => Hover(true);
            button.PointerExited += (_, _) => Hover(false);
            button.GotFocus += (_, _) => Hover(button.FocusState == FocusState.Keyboard);
            button.LostFocus += (_, _) => Hover(false);
        }
        return button;
    }

    /// <summary>The hand cursor can only be set from inside a control.</summary>
    sealed partial class MapTile : Button
    {
        public MapTile() => ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.Hand);
    }

    const string Ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'";
    const string OnStyle = $"<Style {Ns} BasedOn='{{StaticResource AccentButtonStyle}}'/>";
    const string OffStyle = $"<Style {Ns} BasedOn='{{StaticResource DefaultButtonStyle}}'><Setter Property='Background' Value='Transparent'/><Setter Property='Foreground' Value='{{ThemeResource TextFillColorSecondaryBrush}}'/><Setter Property='BorderBrush' Value='{{ThemeResource ControlStrongStrokeColorDefaultBrush}}'/></Style>";
}
