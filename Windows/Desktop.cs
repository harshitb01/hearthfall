using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Hearthfall.Windows;

/// <summary>Reads where other apps' windows and the taskbar are, and keeps the app's own windows in their places between them.</summary>
internal sealed unsafe class Desktop
{
    private readonly Native.WindowVisitor visit;
    private readonly List<DesktopWindow> windows = [];
    private readonly HashSet<nint> shown = [];
    private readonly Lazy<Native.IVirtualDesktopManager?> virtualDesktops = new(() =>
    {
        try { return (Native.IVirtualDesktopManager)new Native.VirtualDesktopManager(); }
        catch (Exception e) when (e is COMException or InvalidCastException) { return null; }
    });
    private ScreenSpace screen;
    private nint monitor, taskbar;
    private bool passedTaskbar, taskbarIsCovered, switched;

    /// <summary>The user went to another virtual desktop.</summary>
    public Action? Switched;

    public Desktop() => visit = Visit;

    // ---- The main screen ----

    /// <summary>The main screen, and the part of it the taskbar leaves free.</summary>
    public static (ScreenSpace Screen, Native.Rect Work) MainScreen()
    {
        var monitor = Native.MonitorFromPoint(default, Native.PrimaryMonitor);
        var info = new Native.MonitorInfo { Bytes = sizeof(Native.MonitorInfo) };
        if (!Native.GetMonitorInfo(monitor, ref info)) info.Screen = info.Work = new() { Right = 1280, Bottom = 720 };
        if (Native.GetDpiForMonitor(monitor, 0, out var dpi, out _) != 0) dpi = 96;
        var s = info.Screen;
        return (new(s.Left, s.Top, s.Right - s.Left, s.Bottom - s.Top, dpi / 96.0), info.Work);
    }

    public static Pt Pointer => Native.GetCursorPos(out var p) ? new(p.X, p.Y) : new(-100000, -100000);

    // ---- Windows and the taskbar ----

    private static nint Taskbar => Native.FindWindow(0, 0, "Shell_TrayWnd", null);

    public DesktopSnapshot Read(ScreenSpace screen)
    {
        ReadWindows(screen);
        return new(windows, TaskbarTop(screen));
    }

    /// <summary>How far a taskbar along the bottom of the screen rises above its edge. A full-screen app can cover it.</summary>
    private double TaskbarTop(ScreenSpace screen)
    {
        var taskbar = Taskbar;
        if (taskbar == 0 || !Native.IsWindowVisible(taskbar) || !Native.GetWindowRect(taskbar, out var bar)) return 0;
        if (Cfg.UseWindowPositions ? taskbarIsCovered : !IsTopmost(taskbar)) return 0;
        var isAtBottom = bar.Right - bar.Left > bar.Bottom - bar.Top && bar.Top > screen.Y + screen.Height / 2;
        return isAtBottom ? Math.Max(0, screen.Y + screen.Height - bar.Top) / screen.Scale : 0;
    }

    /// <summary>Whether an app fills the main screen. The user can switch this off along with everything else about windows.</summary>
    public bool HasFullscreenApp(ScreenSpace screen)
    {
        ReadWindows(screen);
        return windows.Any(w => w.IsFullscreen);
    }

    private void ReadWindows(ScreenSpace screen)
    {
        windows.Clear();
        taskbarIsCovered = passedTaskbar = switched = false;
        if (!Cfg.UseWindowPositions) return;
        this.screen = screen;
        monitor = Native.MonitorFromPoint(default, Native.PrimaryMonitor);
        taskbar = Taskbar;
        Native.EnumWindows(visit, 0);
        shown.Clear();
        foreach (var w in windows) shown.Add(w.Id);
        if (switched) Switched?.Invoke();
    }

    /// <summary>Called for every window from front to back.</summary>
    private bool Visit(nint window, nint data)
    {
        if (window == taskbar) passedTaskbar = true;
        if (window == taskbar || !Native.IsWindowVisible(window) || Native.IsIconic(window)) return true;
        Native.GetWindowThreadProcessId(window, out var process);
        if (process == Environment.ProcessId) return true;
        // "Show desktop" brings the desktop to the front. Whatever is behind it is out of sight.
        if (HoldsIcons(window)) return false;
        long style = Native.GetWindowLong(window, Native.Style), extended = Native.GetWindowLong(window, Native.ExStyle);
        // Leave out tooltips, menus, click-through overlays and other helpers. Dialogs have a caption and stay in.
        var hasCaption = (style & Native.Caption) == Native.Caption;
        if ((extended & (Native.ToolWindow | Native.Transparent)) != 0) return true;
        if (!hasCaption && (extended & Native.AppWindow) == 0 && Native.GetWindow(window, Native.Owner) != 0) return true;
        if (BelongsToShell(window)) return true;

        int cloaked;
        if (Native.DwmGetWindowAttribute(window, Native.Cloaked, &cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            switched |= cloaked == 2 && shown.Contains(window) && IsOnAnotherDesktop(window);
            return true;
        }
        Native.Rect r;
        if (Native.DwmGetWindowAttribute(window, Native.VisibleFrame, &r, sizeof(Native.Rect)) != 0 && !Native.GetWindowRect(window, out r)) return true;
        if (r.Right <= screen.X || r.Left >= screen.X + screen.Width || r.Bottom <= screen.Y || r.Top >= screen.Y + screen.Height) return true;
        if ((extended & Native.Layered) != 0 && Native.GetLayeredWindowAttributes(window, out _, out var alpha, out var flags) && (flags & 2) != 0 && alpha < 13) return true;

        var host = screen.Size;
        var info = new Native.MonitorInfo { Bytes = sizeof(Native.MonitorInfo) };
        if (Native.MonitorFromWindow(window, Native.NearestMonitor) is var home && home != monitor && Native.GetMonitorInfo(home, ref info))
            host = new((info.Screen.Right - info.Screen.Left) / screen.Scale, (info.Screen.Bottom - info.Screen.Top) / screen.Scale);
        // A maximised window fills the screen too when the taskbar hides itself, but it keeps its caption.
        var found = new DesktopWindow(window, screen.ToScene(r.Left, r.Top, r.Right, r.Bottom), host, hasCaption && Native.IsZoomed(window));
        // The Mac skips windows that float above the others.
        if ((extended & Native.Topmost) != 0 && !found.IsFullscreen) return true;
        taskbarIsCovered |= found.IsFullscreen && !passedTaskbar;
        windows.Add(found);
        return true;
    }

    /// <summary>The desktop itself, the Start menu, Task View and the like.</summary>
    private static bool BelongsToShell(nint window)
    {
        const int capacity = 64;
        var name = stackalloc char[capacity];
        return new ReadOnlySpan<char>(name, Native.GetClassName(window, name, capacity)) is "Progman" or "WorkerW" or "Shell_SecondaryTrayWnd"
            or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "ForegroundStaging";
    }

    private static bool HoldsIcons(nint window) => Native.FindWindow(window, 0, "SHELLDLL_DefView", null) != 0;

    private bool IsOnAnotherDesktop(nint window) =>
        virtualDesktops.Value is not { } manager || manager.IsWindowOnCurrentVirtualDesktop(window, out var isCurrent) != 0 || isCurrent == 0;

    // ---- Layers ----

    private static bool IsTopmost(nint window) => (Native.GetWindowLong(window, Native.ExStyle) & Native.Topmost) != 0;

    private static void Place(nint window, nint after) =>
        Native.SetWindowPos(window, after, 0, 0, 0, 0, Native.NoSize | Native.NoMove | Native.KeepInactive | Native.NoOwnerOrder);

    /// <summary>Keeps the snow above all windows but behind the taskbar, as the Mac keeps it behind the Dock.</summary>
    public static void KeepBehindTaskbar(nint snow)
    {
        var taskbar = Taskbar;
        if (taskbar == 0 || !IsTopmost(taskbar))
        {
            // The taskbar gives up its place to a full-screen app. The snow does not.
            if (!IsTopmost(snow)) Place(snow, Native.AlwaysOnTop);
            return;
        }
        var steps = 0;
        for (var w = Native.GetWindow(snow, Native.Above); w != 0 && steps < 500; w = Native.GetWindow(w, Native.Above), steps++)
            if (w == taskbar) return;
        Place(snow, taskbar);
    }

    /// <summary>
    /// Keeps the lights right above the desktop, below every app. "Show desktop" brings the desktop to the front, and the
    /// lights have to follow it there and back.
    /// </summary>
    public static void KeepOnDesktop(nint lights)
    {
        var desktop = Native.FindWindow(0, 0, "Progman", null);
        if (!HoldsIcons(desktop))
            for (nint w = 0; (w = Native.FindWindow(0, w, "WorkerW", null)) != 0;)
                if (HoldsIcons(w)) { desktop = w; break; }
        if (desktop == 0) return;
        var above = Native.GetWindow(desktop, Native.Above);
        for (var w = above; w != 0; w = Native.GetWindow(w, Native.Above))
        {
            if (w == lights) return;
            if (Native.IsWindowVisible(w)) break;
        }
        Place(lights, above);
    }
}
