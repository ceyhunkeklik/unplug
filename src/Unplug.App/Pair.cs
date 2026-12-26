using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Unplug.App;

/// <summary>Two elements next to each other, or below each other when a long language or large text leaves no room.</summary>
public sealed partial class Pair : Panel
{
    const double Gap = 12;
    bool _stacked;

    /// <summary>Puts the second element at the far end of the line.</summary>
    public bool FarEnd { get; set; }

    protected override Size MeasureOverride(Size available)
    {
        var (a, b) = (Children[0], Children[1]);
        Size free = new(double.PositiveInfinity, double.PositiveInfinity);
        a.Measure(free);
        b.Measure(free);
        double wide = a.DesiredSize.Width + Gap + b.DesiredSize.Width;
        _stacked = wide > available.Width;
        if (!_stacked) return new(FarEnd && !double.IsInfinity(available.Width) ? available.Width : wide, Math.Max(a.DesiredSize.Height, b.DesiredSize.Height));
        a.Measure(new(available.Width, double.PositiveInfinity));
        b.Measure(new(available.Width, double.PositiveInfinity));
        return new(Math.Max(a.DesiredSize.Width, b.DesiredSize.Width), a.DesiredSize.Height + Gap / 2 + b.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var (a, b) = (Children[0], Children[1]);
        if (_stacked)
        {
            a.Arrange(new(0, 0, final.Width, a.DesiredSize.Height));
            b.Arrange(new(0, a.DesiredSize.Height + Gap / 2, Math.Min(b.DesiredSize.Width, final.Width), b.DesiredSize.Height));
            return final;
        }
        a.Arrange(new(0, 0, a.DesiredSize.Width, final.Height));
        b.Arrange(new(FarEnd ? final.Width - b.DesiredSize.Width : a.DesiredSize.Width + Gap, 0, b.DesiredSize.Width, final.Height));
        return final;
    }
}
