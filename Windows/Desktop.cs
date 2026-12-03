using System;
using System.Collections.Generic;
using System.Drawing;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

internal static class Desktop
{
    private const int ExStyle = -20;
    private const long Transparent = 0x20, ToolWindow = 0x80, AppWindow = 0x40000, NoActivate = 0x08000000;
    private const uint NoSize = 1, NoMove = 2, NoZOrder = 4, NoFocus = 0x10, FrameChanged = 0x20;

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindow callback, nint data);
    private delegate bool EnumWindow(nint window, nint data);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")]
    private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint relationship);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(nint window, StringBuilder text, int capacity);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string? title);
    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out NativeRect rect);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowStyle(nint window, int field);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowStyle(nint window, int field, nint value);
    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int ReadDwmRect(nint window, int attribute, out NativeRect value, int size);
    [DllImport("dwmapi.dll", EntryPoint = "DwmGetWindowAttribute")]
    private static extern int ReadDwmFlag(nint window, int attribute, out int value, int size);

    public static Rectangle WorkArea => Forms.Screen.PrimaryScreen?.WorkingArea ?? new(0, 0, 1280, 720);

    public static void PlaceOverlay(nint window, Rectangle area)
    {
        SetWindowPos(window, new nint(-1), area.X, area.Y, area.Width, area.Height, NoFocus);
    }

    public static void SetPassthrough(nint window, bool passthrough)
    {
        var current = GetWindowStyle(window, ExStyle).ToInt64();
        var style = (current | ToolWindow | NoActivate) & ~AppWindow;
        style = passthrough ? style | Transparent : style & ~Transparent;
        if (current == style) return;
        SetWindowStyle(window, ExStyle, new nint(style));
        SetWindowPos(window, 0, 0, 0, 0, 0, NoSize | NoMove | NoFocus | NoZOrder | FrameChanged);
    }

    public static Vector2 Pointer(Rectangle area, double scale)
    {
        var p = Forms.Cursor.Position;
        return new((float)((p.X - area.X) / scale), (float)((p.Y - area.Y) / scale));
    }

    public static bool DesktopIsForeground
    {
        get
        {
            var foreground = GetForegroundWindow();
            return foreground == 0 || ClassOf(foreground) is "Progman" or "WorkerW" or "Shell_TrayWnd";
        }
    }

    public static Frame? TaskbarInside(Rectangle area, double scale)
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == 0 || !IsWindowVisible(taskbar) || !GetWindowRect(taskbar, out var rect)) return null;
        var intersection = Rectangle.Intersect(area, Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
        return intersection.Width > 2 && intersection.Height > 2 ? ToFrame(intersection, area, scale) : null;
    }

    public static IReadOnlyList<DesktopWindow> ReadWindows(Rectangle area, double scale)
    {
        var windows = new List<DesktopWindow>();
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window) || IsIconic(window)) return true;
            GetWindowThreadProcessId(window, out var owner);
            if (owner == Environment.ProcessId) return true;
            var style = GetWindowStyle(window, ExStyle).ToInt64();
            if ((style & ToolWindow) != 0 || (GetWindow(window, 4) != 0 && (style & AppWindow) == 0)) return true;
            if (ClassOf(window) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return true;
            if (ReadDwmFlag(window, 14, out var cloaked, sizeof(int)) == 0 && cloaked != 0) return true;
            // Visible DWM frames omit the invisible resize borders.
            if (ReadDwmRect(window, 9, out var rect, 16) != 0 && !GetWindowRect(window, out rect)) return true;
            var bounds = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
            if (bounds.Width > 0 && bounds.Height > 0 && bounds.IntersectsWith(area))
                windows.Add(new(window, ToFrame(bounds, area, scale)));
            return true;
        }, 0);
        return windows;
    }

    private static string ClassOf(nint window)
    {
        var name = new StringBuilder(128);
        GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    private static Frame ToFrame(Rectangle rectangle, Rectangle area, double scale) => new(
        (float)((rectangle.X - area.X) / scale), (float)((rectangle.Y - area.Y) / scale),
        (float)(rectangle.Width / scale), (float)(rectangle.Height / scale));
}
