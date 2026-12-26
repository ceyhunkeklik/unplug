using System.Runtime.InteropServices;

namespace Unplug.Tray;

static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)]
    public struct WndClass { public int Size; public uint Style; public delegate* unmanaged<nint, uint, nuint, nint, nint> Proc; public int ClsExtra, WndExtra; public nint Instance, Icon, Cursor, Background; public char* Menu, Name; public nint IconSmall; }
    [StructLayout(LayoutKind.Sequential)]
    public struct Msg { public nint Window; public uint Id; public nuint W; public nint L; public uint Time; public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    public struct NotifyIconData
    {
        public int Size; public nint Window; public uint Id, Flags, Callback; public nint Icon;
        public fixed char Tip[128]; public uint State, StateMask; public fixed char Info[256]; public uint Version;
        public fixed char InfoTitle[64]; public uint InfoFlags; public Guid Item; public nint BalloonIcon;
    }

    public const uint WmDestroy = 2, WmClose = 0x10, WmQueryEndSession = 0x11, WmEndSession = 0x16, WmDisplayChange = 0x7E, WmContextMenu = 0x7B,
        WmTimer = 0x113, WmPowerBroadcast = 0x218, WmHotkey = 0x312, WmApp = 0x8000, NinSelect = 0x400, NinKeySelect = 0x401;
    public const nint EndSessionCloseApp = 1;
    public const nuint Suspend = 4, ResumeAutomatic = 0x12;
    public const uint NimAdd = 0, NimModify = 1, NimDelete = 2, NimSetVersion = 4, NifMessage = 1, NifIcon = 2, NifTip = 4, NifInfo = 0x10, NifShowTip = 0x80;
    public const uint MfGrayed = 1, MfChecked = 8, MfSeparator = 0x800, MftRadio = 0x200, TpmReturnCmd = 0x100, TpmRightButton = 2, TpmBottomAlign = 0x20, TpmLayoutRtl = 0x8000;
    public const uint ModNoRepeat = 0x4000;

    [DllImport("user32.dll")] public static extern ushort RegisterClassExW(WndClass* c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] public static extern nint DefWindowProcW(nint w, uint m, nuint wp, nint lp);
    [DllImport("user32.dll")] public static extern int GetMessageW(Msg* m, nint w, uint min, uint max);
    [DllImport("user32.dll")] public static extern nint DispatchMessageW(Msg* m);
    [DllImport("user32.dll")] public static extern int PostMessageW(nint w, uint m, nuint wp, nint lp);
    [DllImport("user32.dll")] public static extern void PostQuitMessage(int code);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] public static extern nuint SetTimer(nint w, nuint id, uint ms, nint proc);
    [DllImport("user32.dll")] public static extern int KillTimer(nint w, nuint id);
    [DllImport("user32.dll")] public static extern int RegisterHotKey(nint w, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern int UnregisterHotKey(nint w, int id);
    [DllImport("user32.dll")] public static extern nint CreatePopupMenu();
    [DllImport("user32.dll")] public static extern int DestroyMenu(nint menu);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int AppendMenuW(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")] public static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint param);
    [DllImport("user32.dll")] public static extern int SetForegroundWindow(nint w);
    [DllImport("user32.dll")] public static extern int AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] public static extern nint LoadImageW(nint instance, nint name, uint type, int cx, int cy, uint flags);
    [DllImport("shell32.dll")] public static extern int Shell_NotifyIconW(uint message, NotifyIconData* data);
    [DllImport("kernel32.dll")] public static extern nint GetModuleHandleW(char* name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterApplicationRestart(string? arguments, uint flags);

    // Undocumented, but the only way to get a dark native menu. Harmless if a future Windows drops it.
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    public static void FollowSystemTheme() { try { SetPreferredAppMode(1); } catch (EntryPointNotFoundException) { } }
}
