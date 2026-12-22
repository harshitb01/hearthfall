using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

/// <summary>The snowflake in the notification area. Clicking it opens and closes the control panel; a right click or a double click opens a menu.</summary>
internal sealed class Tray : IDisposable
{
    private readonly PanelWindow panel;
    private readonly Forms.NotifyIcon icon = new() { Text = "Hearthfall" };
    private readonly Forms.ContextMenuStrip menu = new();
    private readonly Forms.Timer turning = new() { Interval = (int)(TrayArt.FrameSeconds * 1000) };
    private Drawing.Icon[] pictures = [];
    private int picture, size;
    private bool isDark, isDimmed, opensMenu, closesPanel;
    private long lastPress = long.MinValue / 2;

    public Tray(IPanelHost host, PanelWindow panel, Action open)
    {
        this.panel = panel;
        var pause = new Forms.ToolStripMenuItem("", null, (_, _) => host.TogglePause());
        // The keyboard can only reach the icon's menu, so the panel is in there too.
        var controls = new Forms.ToolStripMenuItem("Open Hearthfall", null, (_, _) => open());
        controls.Font = new(controls.Font, Drawing.FontStyle.Bold);
        menu.Items.AddRange([controls, pause, new Forms.ToolStripMenuItem("Privacy Settings", null, (_, _) => host.ShowPrivacy()),
            new Forms.ToolStripSeparator(), new Forms.ToolStripMenuItem("Quit Hearthfall", null, (_, _) => host.Quit())]);
        menu.Opening += (_, _) =>
        {
            pause.Text = host.IsPaused ? "Resume Snow" : "Pause Snow";
            pause.Image?.Dispose();
            pause.Image = Picture(host.IsPaused ? Symbol.Play : Symbol.Pause, menu.ImageScalingSize.Width, Drawing.SystemColors.MenuText);
        };
        icon.ContextMenuStrip = menu;
        icon.MouseDown += (_, e) =>
        {
            var again = e.Clicks > 1 || Environment.TickCount64 - lastPress < Math.Max(480, Forms.SystemInformation.DoubleClickTime);
            opensMenu = e.Button == Forms.MouseButtons.Left && again;
            lastPress = e.Button == Forms.MouseButtons.Left && !again ? Environment.TickCount64 : long.MinValue / 2;
            // Pressing the icon takes the focus from the panel, which may have closed it a moment ago.
            closesPanel = panel.IsOpen || panel.ClosedJustNow;
        };
        icon.MouseUp += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            if (opensMenu || closesPanel) panel.ClosePanel();
            if (opensMenu) OpenMenu();
            else if (!closesPanel) open();
        };
        turning.Tick += (_, _) => Turn();
    }

    /// <summary>The menu, opened by a double click. The app has to be in front for it to close again on a click elsewhere.</summary>
    private void OpenMenu()
    {
        Native.SetForegroundWindow(panel.Handle);
        menu.Show(Forms.Cursor.Position, Forms.ToolStripDropDownDirection.AboveLeft);
    }

    /// <summary>Matches the icon to the taskbar's colour and the screen's scale.</summary>
    public void Fit(double scale)
    {
        int pixels = (int)Math.Round(16 * scale);
        using var theme = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        var dark = theme?.GetValue("SystemUsesLightTheme") is 1;
        if (pixels == size && dark == isDark && pictures.Length > 0) return;
        (size, isDark) = (pixels, dark);
        Draw();
    }

    private void Draw()
    {
        var old = pictures;
        pictures = [.. Enumerable.Range(0, TrayArt.Frames).Select(frame => new Drawing.Icon(new MemoryStream(TrayArt.Flake(size, frame, isDark, isDimmed))))];
        icon.Icon = pictures[picture];
        icon.Visible = true;
        foreach (var unused in old) unused.Dispose();
    }

    /// <summary>The snowflake turns while it snows and is dimmed while paused.</summary>
    public void Show(bool turns, bool dimmed)
    {
        turning.Enabled = turns;
        if (dimmed == isDimmed) return;
        isDimmed = dimmed;
        if (size > 0) Draw();
    }

    private void Turn()
    {
        // Half as often in Low Power mode.
        var step = Cfg.SaveBattery ? 2 : 1;
        turning.Interval = (int)(TrayArt.FrameSeconds * step * 1000);
        picture = (picture + step) % pictures.Length;
        icon.Icon = pictures[picture];
    }

    private static unsafe Drawing.Bitmap Picture(Symbol symbol, int size, Drawing.Color colour)
    {
        using var image = new Surface(size, size);
        // Symbols are drawn on a baseline, like letters.
        var (scale, middle) = symbol == Symbol.Pause ? (size * .0125, 31.5) : (size * .0105, 41);
        Symbols.Draw(new(image, Affine.Identity), symbol, size / 2.0 - middle * scale, size / 2.0 + 34.5 * scale, scale, Ink.Rgb(colour.R / 255.0, colour.G / 255.0, colour.B / 255.0));
        using var view = new Drawing.Bitmap(size, size, size * 4, Drawing.Imaging.PixelFormat.Format32bppPArgb, (nint)image.Pixels);
        return new(view);
    }

    public void Dispose()
    {
        icon.Visible = false;
        icon.Dispose();
        turning.Dispose();
        menu.Dispose();
        foreach (var used in pictures) used.Dispose();
    }
}
