using System;
using System.Diagnostics;
using System.Threading;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

/// <summary>Has frames drawn in step with the screen, on the app's own thread and also while a menu or dialog is open there.</summary>
internal sealed class FramePump : Forms.NativeWindow, IDisposable
{
    private const int FrameIsDue = 0x8000;
    private readonly Action<double> draw;
    private readonly Pace pace = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly ManualResetEventSlim running = new();
    private readonly AutoResetEvent drawn = new(false);
    private volatile bool ended;
    private double due;

    public FramePump(Action<double> draw)
    {
        this.draw = draw;
        CreateHandle(new());
        var window = Handle;
        new Thread(() => KeepTime(window)) { IsBackground = true, Name = "Frame timer" }.Start();
    }

    /// <summary>Seconds since the app started.</summary>
    public double Now => clock.Elapsed.TotalSeconds;
    public double RefreshRate = 60;

    public bool IsRunning
    {
        set { if (value) running.Set(); else running.Reset(); }
    }

    private void KeepTime(nint window)
    {
        double last = 0;
        while (true)
        {
            running.Wait();
            if (ended) return;
            for (var i = 0; i < pace.Refreshes; i++)
            {
                // Waits until Windows has put the last frame together. With the display off it may not wait at all.
                if (Native.DwmFlush() != 0 || Now - last < .002) Thread.Sleep(15);
                last = Now;
            }
            Volatile.Write(ref due, last);
            // The next frame is only timed once this one is done, which leaves room for input in between.
            if (Native.PostMessage(window, FrameIsDue, 0, 0)) drawn.WaitOne();
        }
    }

    protected override void WndProc(ref Forms.Message m)
    {
        if (m.Msg != FrameIsDue) { base.WndProc(ref m); return; }
        try
        {
            if (!running.IsSet || ended) return;
            var start = Now;
            draw(Volatile.Read(ref due));
            pace.Note(Now - start, RefreshRate);
        }
        finally { drawn.Set(); }
    }

    public void Dispose()
    {
        ended = true;
        running.Set();
        drawn.Set();
        DestroyHandle();
    }
}

/// <summary>Knows when the display is switched off.</summary>
internal sealed class DisplayWatch : Forms.NativeWindow, IDisposable
{
    private readonly Action<bool> changed;
    private readonly nint registration;

    public DisplayWatch(Action<bool> changed)
    {
        this.changed = changed;
        CreateHandle(new());
        registration = Native.RegisterPowerSettingNotification(Handle, Native.DisplayState, 0);
    }

    protected override unsafe void WndProc(ref Forms.Message m)
    {
        // WM_POWERBROADCAST with a changed setting
        if (m.Msg == 0x218 && m.WParam == 0x8013 && (Native.PowerSetting*)m.LParam is var setting && setting->Setting == Native.DisplayState)
            changed(setting->Value != 0);
        base.WndProc(ref m);
    }

    public void Dispose()
    {
        if (registration != 0) Native.UnregisterPowerSettingNotification(registration);
        DestroyHandle();
    }
}
