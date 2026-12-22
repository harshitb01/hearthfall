using System;
using System.Linq;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

/// <summary>The window of the control panel. The panel draws itself; this passes on the mouse and keyboard and describes it to screen readers.</summary>
internal sealed class PanelWindow : Forms.Form
{
    private const int ShadowRoom = 48;
    private readonly Panel panel;
    private readonly LayeredWindow shadow = new("Hearthfall Shadow", Native.Topmost | Native.NoActivate | Native.Transparent);
    private readonly Forms.ToolTip tip = new();
    private WindowImage? image;
    private double scale = 1, now, tipSince;
    private long closedAt = long.MinValue / 2;
    private string? tipText;
    private bool tipIsShown, wasPressed;

    public PanelWindow(IPanelHost host)
    {
        panel = new(host);
        Text = "Hearthfall Controls";
        FormBorderStyle = Forms.FormBorderStyle.None;
        StartPosition = Forms.FormStartPosition.Manual;
        AutoScaleMode = Forms.AutoScaleMode.None;
        ImeMode = Forms.ImeMode.Disable;
        ShowInTaskbar = false;
        TopMost = true;
    }

    public bool IsOpen { get; private set; }
    /// <summary>It closed so recently that the click on the tray icon was probably the reason.</summary>
    public bool ClosedJustNow => Environment.TickCount64 - closedAt < 400;
    public Action? PanelClosed;

    protected override Forms.CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= Native.Layered | Native.ToolWindow;
            return p;
        }
    }

    /// <summary>Opens the panel above the tray icon, or in the corner of the screen next to it.</summary>
    public void OpenAt(ScreenSpace screen, Native.Rect free, Pt? icon, double time)
    {
        if (!IsOpen)
        {
            var place = screen.PlacePanel(free.Left, free.Top, free.Right, free.Bottom, icon);
            scale = place.Scale;
            Bounds = new(place.X, place.Y, place.Width, place.Height);
            if (image is null || image.Surface.Width != place.Width || image.Surface.Height != place.Height)
            {
                image?.Dispose();
                image = new(place.Width, place.Height);
                DrawShadow(place.Width, place.Height);
            }
            var room = (int)(ShadowRoom * scale);
            shadow.Fit(new(place.X - room, place.Y - room, place.Width + room * 2, place.Height + room * 2));
            shadow.Present();
            IsOpen = wasPressed = true;
            tipText = null;
            panel.Open(time);
            Draw(time);
            Show();
            Native.SetWindowPos(shadow.Handle, Handle, 0, 0, 0, 0, Native.NoSize | Native.NoMove | Native.KeepInactive | Native.NoOwnerOrder);
            shadow.Show();
        }
        Activate();
        Native.SetForegroundWindow(Handle);
    }

    public void ClosePanel()
    {
        if (!IsOpen) return;
        IsOpen = false;
        closedAt = Environment.TickCount64;
        HideTip();
        shadow.Hide();
        Hide();
        PanelClosed?.Invoke();
    }

    /// <summary>The Mac's window shadow.</summary>
    private void DrawShadow(int width, int height)
    {
        var room = (int)(ShadowRoom * scale);
        shadow.Fit(new(0, 0, width + room * 2, height + room * 2));
        shadow.Surface.Clear();
        var canvas = new Canvas(shadow.Surface, new(scale, 0, 0, scale, room, room));
        var shape = VectorPath.Rounded(new(0, 0, Panel.Width, Panel.Height), 17);
        canvas.Shadow(shape, Ink.Black.WithAlpha(.42), 0, 10, 26);
        canvas.Shadow(shape, Ink.Black.WithAlpha(.30), 0, 0, 2);
    }

    /// <summary>Called on every frame.</summary>
    public void Frame(double time)
    {
        now = time;
        panel.Tick(time);
        if (!IsOpen) return;
        Draw(time);
        UpdateTip();

        // A click anywhere else closes the panel, even one that leaves the active window as it is.
        var pressed = Native.MouseIsPressed;
        if (pressed && !wasPressed && !Bounds.Contains(Forms.Cursor.Position)) ClosePanel();
        wasPressed = pressed;
    }

    private void Draw(double time)
    {
        now = time;
        panel.Render(image!.Surface, scale);
        image.Show(Handle, Left, Top);
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        ClosePanel();
    }

    protected override void OnFormClosing(Forms.FormClosingEventArgs e)
    {
        // Alt+F4 only closes the panel.
        if (e.CloseReason == Forms.CloseReason.UserClosing)
        {
            e.Cancel = true;
            ClosePanel();
        }
        base.OnFormClosing(e);
    }

    protected override void OnPaint(Forms.PaintEventArgs e) { }
    protected override void OnPaintBackground(Forms.PaintEventArgs e) { }

    // The panel is always on the main screen and sizes itself.
    protected override void OnDpiChanged(Forms.DpiChangedEventArgs e) => e.Cancel = true;

    // ---- Mouse ----

    private Pt At(Drawing.Point p) => new(p.X / scale, p.Y / scale);

    protected override void OnMouseMove(Forms.MouseEventArgs e)
    {
        base.OnMouseMove(e);
        panel.PointerMoved(At(e.Location));
    }

    protected override void OnMouseDown(Forms.MouseEventArgs e)
    {
        base.OnMouseDown(e);
        HideTip();
        if (e.Button == Forms.MouseButtons.Left) panel.PointerDown(At(e.Location));
    }

    protected override void OnMouseUp(Forms.MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == Forms.MouseButtons.Left) panel.PointerUp(At(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        panel.PointerLeft();
    }

    private void UpdateTip()
    {
        var at = PointToClient(Forms.Cursor.Position);
        var text = ClientRectangle.Contains(at) && !Native.MouseIsPressed ? panel.TipAt(At(at)) : null;
        if (text != tipText)
        {
            HideTip();
            (tipText, tipSince) = (text, now);
        }
        if (text is null || tipIsShown || now - tipSince < .8) return;
        tipIsShown = true;
        tip.Show(text, this, at.X, at.Y + (int)(22 * scale), 8000);
    }

    private void HideTip()
    {
        if (tipIsShown) tip.Hide(this);
        (tipIsShown, tipSince) = (false, now);
    }

    // ---- Keyboard ----

    protected override bool ProcessCmdKey(ref Forms.Message m, Forms.Keys keys)
    {
        PanelKey? key = keys switch
        {
            Forms.Keys.Tab => PanelKey.Next,
            Forms.Keys.Tab | Forms.Keys.Shift => PanelKey.Previous,
            Forms.Keys.Space or Forms.Keys.Enter => PanelKey.Activate,
            Forms.Keys.Up => PanelKey.Up,
            Forms.Keys.Down => PanelKey.Down,
            Forms.Keys.Left => PanelKey.Left,
            Forms.Keys.Right => PanelKey.Right,
            Forms.Keys.Escape => PanelKey.Cancel,
            _ => null,
        };
        if (key is not { } pressed) return base.ProcessCmdKey(ref m, keys);
        // A held key repeats. That is right for sliders but not for buttons.
        if (pressed == PanelKey.Activate && (m.LParam >> 30 & 1) != 0) return true;
        var focus = panel.Focus;
        if (!panel.Press(pressed)) ClosePanel();
        else if (panel.Focus is { } next)
            AccessibilityNotifyClients(next == focus ? Forms.AccessibleEvents.ValueChange : Forms.AccessibleEvents.Focus, IndexOf(next));
        return true;
    }

    // ---- Screen readers ----

    private int IndexOf(Control control) => panel.Controls.TakeWhile(c => c != control).Count();

    protected override Forms.AccessibleObject CreateAccessibilityInstance() => new Description(this);

    private sealed class Description(PanelWindow window) : ControlAccessibleObject(window)
    {
        public override Forms.AccessibleRole Role => Forms.AccessibleRole.Dialog;
        public override string? Name { get => window.Text; set { } }
        public override int GetChildCount() => window.panel.Controls.Count;
        public override Forms.AccessibleObject? GetChild(int index) =>
            index >= 0 && index < window.panel.Controls.Count ? new Part(window, this, window.panel.Controls[index]) : null;
        public override Forms.AccessibleObject? GetFocused() => window.panel.Focus is { } focus ? new Part(window, this, focus) : this;

        public override Forms.AccessibleObject? HitTest(int x, int y)
        {
            var at = window.At(window.PointToClient(new(x, y)));
            var hit = window.panel.Controls.FirstOrDefault(c => c.Frame.Contains(at));
            return hit is not null ? new Part(window, this, hit) : window.Bounds.Contains(x, y) ? this : null;
        }
    }

    /// <summary>One control of the panel, as a screen reader sees it.</summary>
    private sealed class Part(PanelWindow window, Forms.AccessibleObject panel, Control control) : Forms.AccessibleObject
    {
        public override Forms.AccessibleObject Parent => panel;
        public override string? Name { get => control.Name; set { } }
        public override string? Value { get => control.Value; set { } }
        public override string? Help => control.Tip;

        public override Forms.AccessibleRole Role => control.Role switch
        {
            Hearthfall.Role.Toggle => Forms.AccessibleRole.CheckButton,
            Hearthfall.Role.Choice => Forms.AccessibleRole.RadioButton,
            Hearthfall.Role.Slider => Forms.AccessibleRole.Slider,
            Hearthfall.Role.Stepper => Forms.AccessibleRole.SpinButton,
            Hearthfall.Role.Menu => Forms.AccessibleRole.ComboBox,
            _ => Forms.AccessibleRole.PushButton,
        };

        public override Forms.AccessibleStates State =>
            Forms.AccessibleStates.Focusable | (control == window.panel.Focus ? Forms.AccessibleStates.Focused : 0)
            | (control.IsLit ? Forms.AccessibleStates.Checked : 0) | (control.Frame.Width > 0 ? 0 : Forms.AccessibleStates.Invisible);

        public override Drawing.Rectangle Bounds
        {
            get
            {
                Box f = control.Frame;
                var k = window.scale;
                return window.RectangleToScreen(new((int)(f.X * k), (int)(f.Y * k), (int)(f.Width * k), (int)(f.Height * k)));
            }
        }

        public override string? DefaultAction => control.Role is Hearthfall.Role.Slider or Hearthfall.Role.Stepper ? null : "Press";
        public override void DoDefaultAction() => control.Activate();

        public override Forms.AccessibleObject? Navigate(Forms.AccessibleNavigation direction) => direction switch
        {
            Forms.AccessibleNavigation.Next => panel.GetChild(window.IndexOf(control) + 1),
            Forms.AccessibleNavigation.Previous => panel.GetChild(window.IndexOf(control) - 1),
            _ => null,
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tip.Dispose();
            shadow.Dispose();
            image?.Dispose();
            panel.Dispose();
        }
        base.Dispose(disposing);
    }
}
