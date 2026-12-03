using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

internal sealed class Overlay : Window
{
    private readonly Scene scene;
    private readonly WinterCanvas canvas;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private nint handle;
    private Drawing.Rectangle area;
    private double dpi = 1;
    private double lastFrame, lastPoll;
    private Frame? taskbar;
    private bool passthrough = true;
    public bool Paused { get; set; }
    public Func<Drawing.Point, bool>? IsOverControls { get; set; }

    public Overlay(Scene scene)
    {
        this.scene = scene;
        canvas = new WinterCanvas(scene);
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowActivated = false;
        ShowInTaskbar = false;
        Topmost = true;
        Content = canvas;
        SourceInitialized += (_, _) =>
        {
            handle = new WindowInteropHelper(this).Handle;
            Desktop.SetPassthrough(handle, true);
            Fit(Desktop.WorkArea);
        };
        CompositionTarget.Rendering += Render;
        Closed += (_, _) => CompositionTarget.Rendering -= Render;
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            var point = e.GetPosition(canvas);
            if (!scene.Press(new((float)point.X, (float)point.Y), clock.Elapsed.TotalSeconds, ClickInterval)) return;
            if (!canvas.CaptureMouse()) scene.CancelPress();
            e.Handled = true;
        };
        PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (!scene.HasPress) return;
            var point = e.GetPosition(canvas);
            scene.LetGo(new((float)point.X, (float)point.Y), clock.Elapsed.TotalSeconds, ClickInterval);
            canvas.ReleaseMouseCapture();
            e.Handled = true;
        };
        LostMouseCapture += (_, _) => { if (scene.HasPress) scene.CancelPress(); };
    }

    public void RefreshWindows() => lastPoll = -10;

    private static double ClickInterval => Forms.SystemInformation.DoubleClickTime / 1000.0;

    private void Fit(Drawing.Rectangle bounds)
    {
        area = bounds;
        Desktop.PlaceOverlay(handle, area);
        dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        scene.Resize((float)(area.Width / dpi), (float)(area.Height / dpi));
    }

    private void Render(object? sender, EventArgs args)
    {
        if (handle == 0) return;
        var now = clock.Elapsed.TotalSeconds;
        var elapsed = now - lastFrame;
        if (elapsed < (scene.Options.LowPower ? 1.0 / 30 : 1.0 / 60) - .001) return;
        lastFrame = now;
        if (now - lastPoll >= .08)
        {
            var currentArea = Desktop.WorkArea;
            var currentDpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (currentArea != area || Math.Abs(currentDpi - dpi) > .001) Fit(currentArea);
            if (!Paused)
            {
                var windows = scene.Options.TrackWindows ? Desktop.ReadWindows(area, dpi) : Array.Empty<DesktopWindow>();
                scene.SyncWindows(windows, (float)(now - lastPoll));
                taskbar = Desktop.TaskbarInside(area, dpi);
                canvas.SetOcclusion(taskbar, scene.Options.TrackWindows || Desktop.DesktopIsForeground);
            }
            lastPoll = now;
        }

        canvas.ShowScene = !Paused;
        var pointer = Desktop.Pointer(area, dpi);
        var available = !Paused && pointer.X >= 0 && pointer.X < scene.Width && pointer.Y >= 0 &&
            pointer.Y < scene.Height && taskbar?.Contains(pointer) != true &&
            IsOverControls?.Invoke(Forms.Cursor.Position) != true;
        var button = (Forms.Control.MouseButtons & Forms.MouseButtons.Left) != 0;
        if (!Paused)
        {
            if (scene.HasPress && button) scene.Drag(pointer, (float)Math.Min(elapsed, .05));
            scene.Step((float)elapsed, available ? pointer : null, button);
        }
        else if (scene.HasPress)
        {
            scene.CancelPress();
            canvas.ReleaseMouseCapture();
        }
        if (!scene.HasPress && canvas.IsMouseCaptured) canvas.ReleaseMouseCapture();

        var next = !scene.HasPress && (!available || !scene.CanPress(pointer, now, ClickInterval));
        if (passthrough != next)
        {
            passthrough = next;
            Desktop.SetPassthrough(handle, passthrough);
        }
        canvas.InvalidateVisual();
    }
}
