using System;

namespace Hearthfall;

/// <summary>The main screen in pixels, y down, and how it maps to the scene's points, which count up from its bottom left corner.</summary>
internal readonly record struct ScreenSpace(int X, int Y, int Width, int Height, double Scale)
{
    public Sz Size => new(Width / Scale, Height / Scale);

    public Pt ToScene(double x, double y) => new((x - X) / Scale, (Y + Height - y) / Scale);

    public Box ToScene(double left, double top, double right, double bottom) =>
        new((left - X) / Scale, (Y + Height - bottom) / Scale, (right - left) / Scale, (bottom - top) / Scale);

    /// <summary>
    /// Where the control panel goes, in pixels: centred on the tray icon, 6 points from the taskbar and the screen's edges.
    /// It shrinks on a screen that is too low for it. The work area is what the taskbar leaves free.
    /// </summary>
    public (int X, int Y, int Width, int Height, double Scale) PlacePanel(int left, int top, int right, int bottom, Pt? icon)
    {
        var gap = 6 * Scale;
        var scale = Math.Min(Scale, Math.Min((bottom - top - gap * 2) / Panel.Height, (right - left - gap * 2) / Panel.Width));
        int width = (int)Math.Round(Panel.Width * scale), height = (int)Math.Round(Panel.Height * scale);
        var at = icon ?? new(right, bottom);
        var x = Math.Max(left + gap, Math.Min(at.X - width / 2.0, right - gap - width));
        // The taskbar can also be at the top of the screen.
        var y = at.Y < Y + Height / 2.0 ? top + gap : bottom - gap - height;
        return ((int)Math.Round(x), (int)Math.Round(y), width, height, scale);
    }
}

/// <summary>How often to draw. Like the Mac app it follows fast displays, as long as that leaves the processor half idle.</summary>
internal sealed class Pace
{
    private double cost;

    /// <summary>The number of screen refreshes each frame lasts.</summary>
    public int Refreshes { get; private set; } = 1;

    /// <summary>Takes the seconds spent on a frame into account.</summary>
    public void Note(double seconds, double refreshRate)
    {
        cost += (Math.Min(seconds, .1) - cost) * .05;
        var refresh = 1 / Math.Max(refreshRate, 24);
        if (Cfg.SaveBattery) Refreshes = Math.Max(1, (int)Math.Round(1 / (30 * refresh)));
        else if (Refreshes > 1 && (refresh * Refreshes > 1 / 55.0 || cost < refresh * (Refreshes - 1) * .35)) Refreshes--;
        else if (cost > refresh * Refreshes * .5 && refresh * (Refreshes + 1) <= 1 / 55.0) Refreshes++;
    }
}
