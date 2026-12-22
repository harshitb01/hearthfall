using System;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

/// <summary>Connects the snow, the lights, the control panel, the cabin, the music and the tray icon.</summary>
internal sealed class App : Forms.ApplicationContext, IPanelHost
{
    private readonly SynchronizationContext thread = new Forms.WindowsFormsSynchronizationContext();
    private readonly Desktop desktop = new();
    private readonly SongPlayer player = new();
    private readonly BellPlayer bells = new();
    private readonly Playback playback;
    private readonly FramePump pump;
    private readonly SnowWindow snow;
    private readonly LightsWindow lights;
    private readonly PanelWindow panel;
    private readonly CabinWindow cabin = new();
    private readonly Tray tray;
    private readonly DisplayWatch display;
    private readonly Forms.Timer idleTimer = new() { Interval = 5000 }, fullscreenTimer = new() { Interval = 200 };
    private ScreenSpace screen;
    private Native.Rect freeArea;
    private double effectsTime, lastFrame, upkeepAt;
    private bool wasRunning, showsOverFullscreen, displayIsOff, isLocked, isAsking;

    public SnowScene Scene { get; }
    public Jukebox Music { get; }
    public bool IsPaused => playback.IsPaused;
    public bool IsHiddenForFullscreen => playback.IsHiddenForFullscreen;
    public bool OpensAtLogin { get; private set; }

    public App()
    {
        Lettering.Fallback = SystemText.Draw;
        var isFirstRun = !File.Exists(Preferences.DefaultPath);
        var saved = Preferences.Load(Preferences.DefaultPath);
        saved.Apply();
        showsOverFullscreen = Cfg.ShowOverFullscreen;

        (screen, freeArea) = Desktop.MainScreen();
        Scene = new(screen.Size, saved.Weather)
        {
            ReadDesktop = () => desktop.Read(screen),
            ReadPointer = () => Pointer,
            PointerIsPressed = () => Native.MouseIsPressed,
            RingBells = bells.RingBells,
            PlayArrival = bells.PlayArrival,
            DoubleClickSeconds = Forms.SystemInformation.DoubleClickTime / 1000.0,
        };
        Scene.Frost.IsEnabled = saved.Frost;
        Music = new(Path.Combine(AppContext.BaseDirectory, "Music"), (saved.Songs ?? []).Where(IsOnThisPc), player) { Volume = saved.Volume };
        playback = new(Scene);

        snow = new(Scene) { Clicked = () => panel!.ClosePanel() };
        lights = new(Scene);
        panel = new(this) { PanelClosed = OnPanelClosed };
        tray = new(this, panel, () => OpenPanel(true));
        pump = new(Frame);
        display = new(isOn => { displayIsOff = !isOn; Refresh(); });
        Scene.PointerIsOverPanel = () => panel.IsOpen && panel.Bounds.Contains(Forms.Cursor.Position);
        Scene.FullscreenChanged = NoteFullscreen;
        desktop.Switched = Scene.NoteDesktopSwitch;

        idleTimer.Tick += (_, _) => CheckIdle();
        idleTimer.Start();
        fullscreenTimer.Tick += (_, _) => { if (!desktop.HasFullscreenApp(screen)) NoteFullscreen(false); };
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.SessionEnding += OnSessionEnding;

        Fit();
        Refresh();
        // The icon may be tucked away in the taskbar's overflow menu, so show the controls once.
        if (isFirstRun) Later(() => OpenPanel(false));
    }

    private Pt Pointer
    {
        get
        {
            var p = Desktop.Pointer;
            return screen.ToScene(p.X, p.Y);
        }
    }

    /// <summary>Does something once the current click or key has been dealt with.</summary>
    private void Later(Action action) => thread.Post(_ => action(), null);

    // ---- Frames ----

    private void Frame(double time)
    {
        if (time >= upkeepAt)
        {
            upkeepAt = time + .1;
            Upkeep();
        }
        if (Cfg.ShowOverFullscreen != showsOverFullscreen)
        {
            showsOverFullscreen = Cfg.ShowOverFullscreen;
            NoteFullscreen(Scene.HasFullscreenApp);
        }

        // The effects' own time stands still while they are paused.
        if (playback.IsRunning)
        {
            if (wasRunning) effectsTime += Math.Min(time - lastFrame, .25);
            Scene.MusicIsPlaying = Music.IsPlaying;
            Scene.Tick(effectsTime);
        }
        wasRunning = playback.IsRunning;
        lastFrame = time;
        if (playback.IsRunning && !cabin.CoversScreen) DrawEffects();
        panel.Frame(time);
        if (!cabin.IsActive) return;
        cabin.Frame(time, Song);
        if (!cabin.IsActive) Refresh();
    }

    private void DrawEffects()
    {
        snow.Draw(Pointer);
        if (!snow.IsVisible)
        {
            Desktop.KeepBehindTaskbar(snow.Handle);
            snow.Show();
        }
        if (!Cfg.GarlandsEnabled) { lights.Hide(); return; }
        Scene.GarlandStage.Tick(effectsTime);
        lights.Draw();
        if (lights.IsVisible) return;
        Desktop.KeepOnDesktop(lights.Handle);
        lights.Show();
    }

    /// <summary>Follows changes to the screen and the order of windows.</summary>
    private void Upkeep()
    {
        var (current, free) = Desktop.MainScreen();
        var hasMoved = current != screen || free.Top != freeArea.Top;
        freeArea = free;
        if (hasMoved)
        {
            screen = current;
            Fit();
        }
        if (snow.IsVisible) Desktop.KeepBehindTaskbar(snow.Handle);
        if (lights.IsVisible) Desktop.KeepOnDesktop(lights.Handle);
    }

    private void Fit()
    {
        cabin.End();
        panel.ClosePanel();
        snow.Cancel();
        snow.Screen = screen;
        snow.Fit(new(screen.X, screen.Y, screen.Width, screen.Height));
        Scene.TopInset = Math.Max(0, freeArea.Top - screen.Y) / screen.Scale;
        if (Scene.Size != screen.Size) Scene.Resize(screen.Size); else Scene.RebuildGarlands();
        Scene.NoteDesktopSwitch();
        lights.Cover(screen);
        pump.RefreshRate = Native.RefreshRate;
        tray.Fit(screen.Scale);
    }

    /// <summary>Shows or hides everything to match whether the effects are paused.</summary>
    private void Refresh()
    {
        playback.IsSuspended = displayIsOff || isLocked;
        if (!playback.IsRunning) wasRunning = false;
        if (!playback.IsShowing)
        {
            snow.Cancel();
            snow.Hide();
            lights.Hide();
        }
        fullscreenTimer.Enabled = playback.IsHiddenForFullscreen && !playback.IsSuspended;
        tray.Show(playback.IsRunning, playback.IsPaused);
        pump.IsRunning = !playback.IsSuspended && (playback.IsShowing || panel.IsOpen || cabin.IsActive);
    }

    private void NoteFullscreen(bool isFullscreen)
    {
        playback.NoteFullscreen(isFullscreen);
        Refresh();
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        isLocked = e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect
            || isLocked && e.Reason is not (SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect);
        Refresh();
    }

    // ---- The control panel ----

    /// <summary>Opens the panel at the pointer, which is on the tray icon, or in the corner.</summary>
    private void OpenPanel(bool atPointer)
    {
        cabin.End();
        Upkeep();
        OpensAtLogin = LoginItem.IsOn;
        panel.OpenAt(screen, freeArea, atPointer ? Desktop.Pointer : null, pump.Now);
        Refresh();
    }

    /// <summary>Someone started the app again. Called from another thread.</summary>
    public void OpenAgain() => Later(() => OpenPanel(false));

    private void OnPanelClosed()
    {
        Save();
        Later(Refresh);
    }

    private void Save() => Preferences.Current(Scene, Music).Save(Preferences.DefaultPath);
    private void OnSessionEnding(object? sender, SessionEndingEventArgs e) => Save();

    public void TogglePause()
    {
        playback.TogglePause();
        Refresh();
    }

    public void ToggleOpensAtLogin()
    {
        try { LoginItem.IsOn = !LoginItem.IsOn; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            panel.ClosePanel();
            Later(() => Tell("Hearthfall couldn't change this setting", e.Message));
        }
        OpensAtLogin = LoginItem.IsOn;
    }

    public void Quit()
    {
        panel.ClosePanel();
        ExitThread();
    }

    // ---- Dialogs ----

    private Forms.TaskDialogButton? Ask(Forms.TaskDialogPage page)
    {
        if (isAsking) return null;
        isAsking = true;
        page.Caption = "Hearthfall";
        page.AllowCancel = true;
        try { return Forms.TaskDialog.ShowDialog(page); }
        finally { isAsking = false; }
    }

    private void Tell(string heading, string text) => Ask(new() { Heading = heading, Text = text, Buttons = { Forms.TaskDialogButton.OK } });

    public void ShowPrivacy()
    {
        panel.ClosePanel();
        Later(() =>
        {
            var windows = new Forms.TaskDialogVerificationCheckBox("Use window positions for snow", Cfg.UseWindowPositions);
            var apply = new Forms.TaskDialogButton("Apply");
            var answer = Ask(new()
            {
                Heading = "Hearthfall Privacy",
                Text = "Hearthfall never connects to the network. It uses pointer position for effects and keeps activity counts in memory. "
                    + "Your settings are saved on this PC. Music access is limited to files you select.",
                Verification = windows,
                Buttons = { apply, Forms.TaskDialogButton.Cancel },
                DefaultButton = apply,
            });
            if (answer != apply) return;
            Cfg.UseWindowPositions = windows.Checked;
            if (!windows.Checked)
            {
                NoteFullscreen(false);
                Scene.NoteDesktopSwitch();
            }
            Save();
        });
    }

    public void ShowCredits()
    {
        panel.ClosePanel();
        Later(() => Tell("Music and Open Source Credits", Jukebox.Credits));
    }

    public void ChooseMusic()
    {
        panel.ClosePanel();
        Later(() =>
        {
            if (isAsking) return;
            using var picker = new Forms.OpenFileDialog
            {
                Title = "Choose Songs (MP3, M4A, or WAV)", Multiselect = true, CheckFileExists = true,
                Filter = "Songs|*.mp3;*.m4a;*.wav;*.aac;*.flac;*.wma;*.aif;*.aiff|All files|*.*",
            };
            isAsking = true;
            Forms.DialogResult answer;
            try { answer = picker.ShowDialog(); }
            finally { isAsking = false; }
            if (answer != Forms.DialogResult.OK) return;
            var songs = picker.FileNames.Where(IsOnThisPc).ToArray();
            Music.Add(songs);
            Save();
            if (songs.Length < picker.FileNames.Length)
                Tell("Some songs were left out", "Hearthfall doesn't use the network, so it only plays songs that are stored on this PC.");
        });
    }

    /// <summary>Playing a file from a network drive would use the network.</summary>
    private static bool IsOnThisPc(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || Path.GetPathRoot(path) is not { Length: > 0 } root) return false;
        try { return new DriveInfo(root).DriveType != DriveType.Network; }
        catch (Exception e) when (e is ArgumentException or IOException) { return false; }
    }

    // ---- The cabin ----

    private string? Song => Music.IsPlaying ? Music.Current.Title : null;

    public void StartCabinScene()
    {
        panel.ClosePanel();
        Later(() =>
        {
            Upkeep();
            cabin.Start(screen, Song, () => pump.Now);
            Refresh();
        });
    }

    private void CheckIdle()
    {
        tray.Fit(screen.Scale);
        pump.RefreshRate = Native.RefreshRate;
        if (Cfg.ScreensaverIdleSeconds > 0 && !cabin.IsActive && !playback.IsSuspended && Native.IdleSeconds >= Cfg.ScreensaverIdleSeconds) StartCabinScene();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.SessionSwitch -= OnSessionSwitch;
            SystemEvents.SessionEnding -= OnSessionEnding;
            Save();
            tray.Dispose();
            pump.Dispose();
            display.Dispose();
            idleTimer.Dispose();
            fullscreenTimer.Dispose();
            cabin.Dispose();
            panel.Dispose();
            snow.Dispose();
            lights.Dispose();
            player.Dispose();
        }
        base.Dispose(disposing);
    }
}
