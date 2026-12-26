using System.Runtime.InteropServices;

namespace Unplug;

[StructLayout(LayoutKind.Sequential)]
public record struct Rect(int Left, int Top, int Right, int Bottom)
{
    public readonly Rect Shift(int dx, int dy) => new(Left + dx, Top + dy, Right + dx, Bottom + dy);
    public readonly bool Contains(int x, int y) => x >= Left && x < Right && y >= Top && y < Bottom;
}

/// <summary>Where a window is. Normal is its place when neither maximised nor minimised.</summary>
public readonly record struct WindowPlace(Rect Rect, Rect Normal, WindowShow Show, uint ProcessId)
{
    /// <summary>Minimised windows sit at a dummy position, so their normal place decides where they belong.</summary>
    public Rect Home => Show == WindowShow.Minimized ? Normal : Rect;
    public WindowPlace Shift(int dx, int dy) =>
        this with { Rect = Show == WindowShow.Minimized ? Rect : Rect.Shift(dx, dy), Normal = Normal.Shift(dx, dy) };
}

public enum WindowShow { Normal, Minimized, Maximized }

public interface IWindowApi
{
    Dictionary<nint, WindowPlace> Read();
    void Move(nint window, WindowPlace place);
}

/// <summary>
/// Puts windows back when the monitor they lived on returns. A window the user has moved in the meantime is left alone.
/// </summary>
public sealed class WindowKeeper(IWindowApi api)
{
    sealed record Away(WindowPlace Home, string Monitor, Rect MonitorRect, WindowPlace Now);

    readonly Dictionary<nint, Away> _away = [];
    Dictionary<nint, (WindowPlace Place, string Monitor, Rect Rect)> _before = [];

    static Rect RectOf(MonitorState m) =>
        new(m.Source.X, m.Source.Y, m.Source.X + (int)m.Source.Width, m.Source.Y + (int)m.Source.Height);

    public void BeforeChange(IEnumerable<MonitorState> active)
    {
        var monitors = active.Select(m => (m.Key, Rect: RectOf(m))).ToList();
        var now = api.Read();
        foreach (var w in _away.Keys.Where(w => !now.TryGetValue(w, out var p) || p != _away[w].Now).ToList()) _away.Remove(w);

        _before = [];
        foreach (var (w, place) in now)
        {
            if (_away.ContainsKey(w)) continue;
            int x = (place.Home.Left + place.Home.Right) / 2, y = (place.Home.Top + place.Home.Bottom) / 2;
            var home = monitors.Find(m => m.Rect.Contains(x, y));
            if (home.Key is not null) _before[w] = (place, home.Key, home.Rect);
        }
    }

    public void AfterChange(IEnumerable<MonitorState> active)
    {
        var monitors = active.ToDictionary(m => m.Key, RectOf);
        var now = api.Read();
        var all = _before.Select(b => (b.Key, new Away(b.Value.Place, b.Value.Monitor, b.Value.Rect, default)))
            .Concat(_away.Select(a => (a.Key, a.Value))).ToList();
        foreach (var (w, a) in all)
        {
            _away.Remove(w);
            if (!now.TryGetValue(w, out var place) || place.ProcessId != a.Home.ProcessId) continue;
            if (!monitors.TryGetValue(a.Monitor, out var rect)) { _away[w] = a with { Now = place }; continue; }
            // The monitor may sit at other coordinates now, for example because the main monitor changed.
            var target = a.Home.Shift(rect.Left - a.MonitorRect.Left, rect.Top - a.MonitorRect.Top);
            if (target != place) api.Move(w, target);
        }
        _before = [];
    }
}

public sealed unsafe class WindowsWindowApi : IWindowApi
{
    [StructLayout(LayoutKind.Sequential)]
    struct Placement { public int Length, Flags, Show, MinX, MinY, MaxX, MaxY; public Rect Normal; }

    [DllImport("user32.dll")] static extern int EnumWindows(delegate* unmanaged<nint, nint, int> callback, nint state);
    [DllImport("user32.dll")] static extern int IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern int IsHungAppWindow(nint window);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(nint window);
    [DllImport("user32.dll")] static extern int GetClassNameW(nint window, char* name, int size);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll")] static extern int GetWindowRect(nint window, Rect* rect);
    [DllImport("user32.dll")] static extern int GetWindowPlacement(nint window, Placement* placement);
    [DllImport("user32.dll")] static extern int SetWindowPlacement(nint window, Placement* placement);
    [DllImport("user32.dll")] static extern int SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, int attribute, int* value, int size);

    const int ExStyle = -20, Cloaked = 14, ShowMinimized = 2, ShowMaximized = 3, ShowNoActivate = 4, ShowMinNoActive = 7, AsyncPlacement = 4;
    const long ToolWindow = 0x80;
    const uint NoZOrder = 4, NoActivate = 0x10, NoOwnerZOrder = 0x200, Async = 0x4000;

    [ThreadStatic] static List<nint>? s_found;

    [UnmanagedCallersOnly]
    static int Visit(nint window, nint state) { s_found!.Add(window); return 1; }

    public Dictionary<nint, WindowPlace> Read()
    {
        s_found = [];
        EnumWindows(&Visit, 0);
        var result = new Dictionary<nint, WindowPlace>();
        var name = stackalloc char[64];
        foreach (var w in s_found)
        {
            int cloaked = 0;
            Rect r;
            var p = new Placement { Length = sizeof(Placement) };
            if (IsWindowVisible(w) == 0 || GetWindowTextLengthW(w) == 0 || (GetWindowLongPtrW(w, ExStyle) & ToolWindow) != 0) continue;
            if (DwmGetWindowAttribute(w, Cloaked, &cloaked, 4) == 0 && cloaked != 0) continue;
            if (new string(name, 0, GetClassNameW(w, name, 64)) is "Progman" or "WorkerW" or "Shell_TrayWnd") continue;
            if (GetWindowRect(w, &r) == 0 || GetWindowPlacement(w, &p) == 0) continue;
            GetWindowThreadProcessId(w, out uint pid);
            result[w] = new WindowPlace(r, p.Normal, p.Show switch { ShowMinimized => WindowShow.Minimized, ShowMaximized => WindowShow.Maximized, _ => WindowShow.Normal }, pid);
        }
        return result;
    }

    public void Move(nint w, WindowPlace to)
    {
        if (IsHungAppWindow(w) != 0) return;
        var p = new Placement { Length = sizeof(Placement), Flags = AsyncPlacement, MinX = -1, MinY = -1, MaxX = -1, MaxY = -1, Normal = to.Normal };
        if (to.Show == WindowShow.Minimized)
        {
            p.Show = ShowMinNoActive;
            SetWindowPlacement(w, &p);
            return;
        }
        p.Show = ShowNoActivate;
        SetWindowPlacement(w, &p);
        if (to.Show == WindowShow.Maximized)
        {
            // A maximised window only changes monitor if it is first a normal window over there.
            p.Show = ShowMaximized;
            SetWindowPlacement(w, &p);
            return;
        }
        // Snapped windows differ from their normal place. The second call corrects apps that resize for a new scale.
        for (int i = 0; i < 2; i++)
            SetWindowPos(w, 0, to.Rect.Left, to.Rect.Top, to.Rect.Right - to.Rect.Left, to.Rect.Bottom - to.Rect.Top, NoZOrder | NoActivate | NoOwnerZOrder | Async);
    }
}
