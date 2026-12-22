using System;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

/// <summary>A picture in memory that Windows can show as the whole content of a window, with its own transparency for every pixel.</summary>
internal sealed unsafe class WindowImage : IDisposable
{
    private readonly nint context, bitmap, replaced;
    public Surface Surface { get; }

    public WindowImage(int width, int height)
    {
        var info = new Native.BitmapInfo { Bytes = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };
        context = Native.CreateCompatibleDC(0);
        bitmap = Native.CreateDIBSection(context, info, 0, out var pixels, 0, 0);
        if (bitmap == 0)
        {
            Native.DeleteDC(context);
            throw new OutOfMemoryException("Windows could not make a picture the size of the window.");
        }
        replaced = Native.SelectObject(context, bitmap);
        Surface = new(width, height, pixels);
    }

    /// <summary>Puts the picture on screen. Passing what changed saves copying the rest.</summary>
    public bool Show(nint window, int x, int y, Box? changed = null, double opacity = 1)
    {
        Native.Point position = new() { X = x, Y = y }, origin = default;
        var size = new Native.Size { Width = Surface.Width, Height = Surface.Height };
        var blend = new Native.Blend { Opacity = (byte)Math.Round(Math.Clamp(opacity, 0, 1) * 255), Format = 1 };
        var area = default(Native.Rect);
        if (changed is { } box) area = new() { Left = (int)box.X, Top = (int)box.Y, Right = (int)Math.Ceiling(box.MaxX), Bottom = (int)Math.Ceiling(box.MaxY) };
        return Native.UpdateLayeredWindowIndirect(window, new()
        {
            Bytes = sizeof(Native.LayeredUpdate), Position = &position, Extent = &size, Source = context, From = &origin,
            Blend = &blend, Flags = 2, Changed = changed is null ? null : &area,
        });
    }

    public void Dispose()
    {
        Native.SelectObject(context, replaced);
        Native.DeleteObject(bitmap);
        Native.DeleteDC(context);
    }
}

/// <summary>A window without a frame, taskbar button or place in Alt+Tab that never becomes the active window by itself.</summary>
internal class LayeredWindow : Forms.NativeWindow, IDisposable
{
    private WindowImage? image;
    private bool upToDate;

    public LayeredWindow(string title, int style)
    {
        CreateHandle(new Forms.CreateParams { Caption = title, Style = Native.Popup, ExStyle = style | Native.Layered | Native.ToolWindow });
        unsafe
        {
            var stay = 1;
            Native.DwmSetWindowAttribute(Handle, Native.ExcludedFromPeek, &stay, sizeof(int));
        }
    }

    public Drawing.Rectangle Bounds { get; private set; }
    public bool IsVisible { get; private set; }
    public Surface Surface => image!.Surface;

    /// <summary>Moves the window. A new size makes a new, empty surface.</summary>
    public void Fit(Drawing.Rectangle bounds)
    {
        upToDate &= bounds == Bounds;
        Bounds = bounds;
        if (image is not null && image.Surface.Width == bounds.Width && image.Surface.Height == bounds.Height) return;
        image?.Dispose();
        image = new(bounds.Width, bounds.Height);
    }

    /// <summary>Shows what has been drawn on the surface.</summary>
    public void Present(Box? changed = null, double opacity = 1)
    {
        if (changed is { Width: <= 0 } && upToDate) return;
        upToDate = image!.Show(Handle, Bounds.X, Bounds.Y, upToDate ? changed : null, opacity);
    }

    /// <summary>Appears at its current place in front of or behind other windows.</summary>
    public void Show()
    {
        if (IsVisible) return;
        IsVisible = true;
        Native.SetWindowPos(Handle, 0, 0, 0, 0, 0, Native.NoSize | Native.NoMove | Native.NoReorder | Native.KeepInactive | Native.Appear);
    }

    public void Hide()
    {
        if (!IsVisible) return;
        IsVisible = false;
        Native.SetWindowPos(Handle, 0, 0, 0, 0, 0, Native.NoSize | Native.NoMove | Native.NoReorder | Native.KeepInactive | Native.Disappear);
    }

    public virtual void Dispose()
    {
        DestroyHandle();
        image?.Dispose();
        image = null;
    }
}

/// <summary>The snow and everything else on the desktop, in front of all windows but behind the taskbar.</summary>
internal sealed class SnowWindow : LayeredWindow
{
    private const int ClickThrough = Native.Topmost | Native.NoActivate | Native.Transparent;
    private readonly SnowScene scene;
    private readonly Renderer renderer = new();
    // Windows sends a click to whatever shows through a fully transparent pixel, even between a reindeer's legs. An
    // invisible patch around the pointer makes sure clicks on a prop arrive here.
    private readonly ShapeNode touch = new(VectorPath.Rect(new(-24, -24, 48, 48)), Ink.Black.WithAlpha(1 / 255.0)) { ZPosition = -1000 };
    private bool isClickThrough = true, isPressed;

    public ScreenSpace Screen;
    /// <summary>A mouse button went down here.</summary>
    public Action? Clicked;

    public SnowWindow(SnowScene scene) : base("Hearthfall Snow", ClickThrough)
    {
        this.scene = scene;
        scene.AddChild(touch);
        // Windows otherwise takes a window that covers the screen for a full-screen app and moves the taskbar behind it.
        Native.SetProp(Handle, "NonRudeHWND", 1);
    }

    /// <summary>Draws and shows a frame, and takes the mouse while the pointer is over something that reacts to it.</summary>
    public void Draw(Pt pointer)
    {
        touch.IsHidden = !scene.WantsPointer;
        touch.Position = pointer;
        renderer.Render(scene, Surface, Screen.Scale);
        Present(renderer.Changed);
        if (isClickThrough != scene.WantsPointer) return;
        isClickThrough = !scene.WantsPointer;
        var style = Native.GetWindowLong(Handle, Native.ExStyle);
        Native.SetWindowLong(Handle, Native.ExStyle, isClickThrough ? style | Native.Transparent : style & ~(nint)Native.Transparent);
    }

    /// <summary>Lets go of what is being dragged.</summary>
    public void Cancel()
    {
        if (!isPressed) return;
        isPressed = false;
        Native.ReleaseCapture();
        scene.CancelPress();
    }

    protected override void WndProc(ref Forms.Message m)
    {
        // The position is relative to the window, which covers the screen.
        Pt Point(nint data) => Screen.ToScene(Screen.X + (short)data, Screen.Y + (short)(data >> 16));
        switch (m.Msg)
        {
            case 0x21:                    // WM_MOUSEACTIVATE: take the click but leave the active window alone
                m.Result = 3;
                return;
            case 0x20:                    // WM_SETCURSOR
                Native.SetCursor(Forms.Cursors.Arrow.Handle);
                m.Result = 1;
                return;
            case 0x201 or 0x203:          // left button down, or down again quickly
                Clicked?.Invoke();
                Native.SetCapture(Handle);
                isPressed = true;
                scene.PressProp(Point(m.LParam));
                return;
            case 0x204 or 0x207:          // right or middle button down
                Clicked?.Invoke();
                return;
            case 0x200 when isPressed:    // pointer moved
                scene.MovePropPress(Point(m.LParam));
                return;
            case 0x202 when isPressed:    // left button up
                isPressed = false;
                scene.ReleaseProp(Point(m.LParam));
                Native.ReleaseCapture();
                return;
            case 0x215:                   // WM_CAPTURECHANGED: something else took the mouse
                if (isPressed) scene.CancelPress();
                isPressed = false;
                return;
        }
        base.WndProc(ref m);
    }
}

/// <summary>The string lights and the night sky behind them, on the desktop below every other window.</summary>
internal sealed class LightsWindow(SnowScene scene) : LayeredWindow("Hearthfall Lights", Native.NoActivate | Native.Transparent)
{
    private readonly Renderer renderer = new();
    private Surface? sky;
    private double scale;

    /// <summary>Covers the top of the screen, which is all the lights need.</summary>
    public void Cover(ScreenSpace screen)
    {
        var height = Math.Min(screen.Height, (int)Math.Ceiling((scene.NightSkyHeight + scene.TopInset) * screen.Scale));
        var bounds = new Drawing.Rectangle(screen.X, screen.Y, screen.Width, height);
        if (bounds == Bounds && scale == screen.Scale) return;
        Fit(bounds);
        scale = screen.Scale;
        sky?.Dispose();
        sky = new(bounds.Width, bounds.Height);
        new Renderer().Render(scene.NightSky, sky, scale);
        renderer.Refresh(0, bounds.Height);
    }

    public void Draw()
    {
        renderer.Render(scene.GarlandStage, Surface, scale, 0, sky);
        Present(renderer.Changed);
    }

    public override void Dispose()
    {
        base.Dispose();
        sky?.Dispose();
    }
}
