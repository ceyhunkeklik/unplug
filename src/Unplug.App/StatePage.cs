using Microsoft.UI.Xaml.Controls;

namespace Unplug.App;

/// <summary>A page that redraws itself whenever the background process reports a change.</summary>
public abstract partial class StatePage : Page
{
    protected StatePage()
    {
        Loaded += (_, _) => { App.Client.Changed += Refresh; Refresh(); };
        Unloaded += (_, _) => App.Client.Changed -= Refresh;
    }

    protected static AppState State => App.Client.State;
    protected static void Send(Command c) => App.Client.Send(c);

    void Refresh() => Show(State);
    protected abstract void Show(AppState state);
}
