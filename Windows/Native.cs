using System;
using System.Runtime.InteropServices;

namespace Hearthfall.Windows;

/// <summary>The parts of the Windows API the app uses.</summary>
internal static unsafe class Native
{
    public struct Point { public int X, Y; }
    public struct Size { public int Width, Height; }
    public struct Rect { public int Left, Top, Right, Bottom; }

    public const int Style = -16, ExStyle = -20;
    public const long Caption = 0xC00000;
    public const int Popup = unchecked((int)0x80000000);
    public const int Topmost = 0x8, Transparent = 0x20, ToolWindow = 0x80, AppWindow = 0x40000, Layered = 0x80000, NoActivate = 0x8000000;
    public const uint NoSize = 1, NoMove = 2, NoReorder = 4, KeepInactive = 0x10, Appear = 0x40, Disappear = 0x80, NoOwnerOrder = 0x200;
    public const nint AlwaysOnTop = -1;
    public const uint Below = 2, Above = 3, Owner = 4;

    // ---- Windows ----

    public delegate bool WindowVisitor(nint window, nint data);
    [DllImport("user32.dll")] public static extern bool EnumWindows(WindowVisitor visitor, nint data);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] public static extern nint GetWindow(nint window, uint relation);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll", EntryPoint = "GetClassNameW")] public static extern int GetClassName(nint window, char* name, int capacity);
    [DllImport("user32.dll", EntryPoint = "FindWindowExW", CharSet = CharSet.Unicode)]
    public static extern nint FindWindow(nint parent, nint after, string className, string? title);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern nint GetWindowLong(nint window, int field);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern nint SetWindowLong(nint window, int field, nint value);
    [DllImport("user32.dll")] public static extern bool GetLayeredWindowAttributes(nint window, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetPropW", CharSet = CharSet.Unicode)] public static extern bool SetProp(nint window, string name, nint value);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] public static extern bool PostMessage(nint window, uint message, nint wide, nint data);

    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(nint window, int attribute, void* value, int size);
    [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(nint window, int attribute, void* value, int size);
    /// <summary>Attributes: the visible frame without its invisible resize borders; staying during "peek at desktop"; hidden by the shell or an app.</summary>
    public const int VisibleFrame = 9, ExcludedFromPeek = 12, Cloaked = 14;

    // ---- Screens ----

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo { public int Bytes; public Rect Screen, Work; public uint Flags; }

    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(Point point, uint fallback);
    [DllImport("user32.dll")] public static extern nint MonitorFromWindow(nint window, uint fallback);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] public static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    public const uint PrimaryMonitor = 1, NearestMonitor = 2;

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint context);
    [DllImport("gdi32.dll")] private static extern int GetDeviceCaps(nint context, int index);

    /// <summary>How often the main screen refreshes, per second.</summary>
    public static double RefreshRate
    {
        get
        {
            var screen = GetDC(0);
            var rate = GetDeviceCaps(screen, 116);
            ReleaseDC(0, screen);
            return rate > 1 ? rate : 60;
        }
    }

    // ---- Input ----

    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern nint SetCapture(nint window);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern nint SetCursor(nint cursor);

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public int Bytes; public uint Tick; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput info);

    /// <summary>Seconds since the mouse or keyboard was last used.</summary>
    public static double IdleSeconds
    {
        get
        {
            var last = new LastInput { Bytes = sizeof(LastInput) };
            return GetLastInputInfo(ref last) ? unchecked((uint)Environment.TickCount - last.Tick) / 1000.0 : 0;
        }
    }

    /// <summary>The left, right or middle mouse button is down, in whichever app.</summary>
    public static bool MouseIsPressed => GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 || GetAsyncKeyState(4) < 0;

    // ---- Per-pixel transparency ----

    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfo
    {
        public int Bytes, Width, Height;
        public short Planes, Bits;
        public int Compression, ImageBytes, XPerMetre, YPerMetre, ColoursUsed, ColoursNeeded, Palette;
    }

    public struct Blend { public byte Operation, Flags, Opacity, Format; }

    [StructLayout(LayoutKind.Sequential)]
    public struct LayeredUpdate
    {
        public int Bytes;
        public nint Screen;
        public Point* Position;
        public Size* Extent;
        public nint Source;
        public Point* From;
        public uint ColourKey;
        public Blend* Blend;
        public uint Flags;
        public Rect* Changed;
    }

    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindowIndirect(nint window, in LayeredUpdate update);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint context);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(nint context);
    [DllImport("gdi32.dll")] public static extern nint CreateDIBSection(nint context, in BitmapInfo info, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint context, nint item);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint item);

    // ---- Power ----

    [DllImport("user32.dll")] public static extern nint RegisterPowerSettingNotification(nint recipient, in Guid setting, uint flags);
    [DllImport("user32.dll")] public static extern bool UnregisterPowerSettingNotification(nint registration);
    public static readonly Guid DisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    [StructLayout(LayoutKind.Sequential)]
    public struct PowerSetting { public Guid Setting; public uint Bytes; public byte Value; }

    // ---- Virtual desktops ----

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IVirtualDesktopManager
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(nint window, out int isCurrent);
    }

    [ComImport, Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")]
    public class VirtualDesktopManager;
}
