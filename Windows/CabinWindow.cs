using System;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

/// <summary>Shows the winter cabin over the whole main screen until someone touches the mouse or keyboard.</summary>
internal sealed class CabinWindow() : LayeredWindow("Hearthfall Cabin", Native.Topmost)
{
    private const double FadeIn = .45, FadeOut = .28, Grace = .65;
    private Cabin? cabin;
    private Cabin.Words words;
    private Pt pointerAtStart, lastPointer;
    private double scale, openedAt, wordsAt, leftAt, shownAtLeaving;
    private bool isLeaving, touched;

    public bool IsActive => cabin is not null;
    /// <summary>Nothing behind the cabin can be seen.</summary>
    public bool CoversScreen { get; private set; }

    public void Start(ScreenSpace screen, string? song, Func<double> clock)
    {
        if (IsActive) return;
        scale = screen.Scale;
        cabin = new(screen.Size);
        Fit(new Drawing.Rectangle(screen.X, screen.Y, screen.Width, screen.Height));
        words = Cabin.Words.For(DateTime.Now, song);
        // The first frame draws the whole landscape. Start the clock after that so the fade is smooth.
        cabin.Tick(clock());
        cabin.Render(Surface, scale, words);
        Present(opacity: 0);
        openedAt = clock();
        wordsAt = openedAt + 1;
        pointerAtStart = lastPointer = Desktop.Pointer;
        isLeaving = touched = CoversScreen = false;
        KeyIsPressed();
        Native.SetWindowPos(Handle, Native.AlwaysOnTop, 0, 0, 0, 0, Native.NoSize | Native.NoMove);
        Show();
        // Keys then come here instead of going to the app behind.
        Native.SetForegroundWindow(Handle);
        Forms.Cursor.Hide();
    }

    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    public void Frame(double time, string? song)
    {
        if (cabin is null) return;
        // Touching anything ends the show, once the click that started it is over.
        var pointer = Desktop.Pointer;
        var isUsed = KeyIsPressed() | touched | (pointer != lastPointer && (pointer - pointerAtStart).Length >= 16 * scale);
        (touched, lastPointer) = (false, pointer);
        if (!isLeaving && isUsed && time - openedAt > Grace) Leave(time);
        var opacity = isLeaving ? shownAtLeaving * (1 - Ease((time - leftAt) / FadeOut)) : Ease((time - openedAt) / FadeIn);
        if (isLeaving && time - leftAt >= FadeOut) { End(); return; }

        if (time >= wordsAt)
        {
            wordsAt = time + 1;
            words = Cabin.Words.For(DateTime.Now, song);
            // Stay in front of anything that has come up since.
            Native.SetWindowPos(Handle, Native.AlwaysOnTop, 0, 0, 0, 0, Native.NoSize | Native.NoMove | Native.KeepInactive);
        }
        cabin.Tick(time);
        cabin.Render(Surface, scale, words);
        Present(opacity: opacity);
        CoversScreen = opacity >= 1;
    }

    private void Leave(double time)
    {
        shownAtLeaving = Ease((time - openedAt) / FadeIn);
        (isLeaving, leftAt, CoversScreen) = (true, time, false);
        Forms.Cursor.Show();
    }

    /// <summary>Goes away at once.</summary>
    public void End()
    {
        if (cabin is null) return;
        if (!isLeaving) Forms.Cursor.Show();
        Hide();
        cabin.Dispose();
        cabin = null;
        isLeaving = CoversScreen = false;
    }

    /// <summary>
    /// Any key or mouse button went down since the last call. Windows may refuse to make the cabin the active window when it
    /// starts by itself, so this doesn't wait for the keys to be sent here.
    /// </summary>
    private static bool KeyIsPressed()
    {
        var pressed = false;
        for (var key = 1; key < 255; key++) pressed |= (Native.GetAsyncKeyState(key) & 0x8001) != 0;
        return pressed;
    }

    protected override void WndProc(ref Forms.Message m)
    {
        switch (m.Msg)
        {
            case 0x20 when !isLeaving:                  // WM_SETCURSOR
                Native.SetCursor(0);
                m.Result = 1;
                return;
            case 0x100 or 0x104 or 0x201 or 0x204:      // a key, or the left or right button, went down
                touched = true;
                return;
        }
        base.WndProc(ref m);
    }

    public override void Dispose()
    {
        End();
        base.Dispose();
    }
}
