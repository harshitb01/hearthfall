namespace Hearthfall;

/// <summary>Whether the effects are on the desktop. The user can pause them, and they can step aside for full-screen apps.</summary>
internal sealed class Playback(SnowScene scene)
{
    /// <summary>The user pressed Pause.</summary>
    public bool IsPaused { get; private set; }
    public bool IsHiddenForFullscreen { get; private set; }
    /// <summary>Nobody can see the desktop: the display is off or the session is locked.</summary>
    public bool IsSuspended;

    public bool IsShowing => !IsPaused && !IsHiddenForFullscreen;
    public bool IsRunning => IsShowing && !IsSuspended;

    public void TogglePause()
    {
        IsPaused = !IsPaused;
        // Resuming by hand shows the snow even over a full-screen app.
        if (!IsPaused) IsHiddenForFullscreen = false;
        scene.SnowfallEnabled = !IsPaused;
        scene.ClearAll();
    }

    /// <summary>A full-screen app appeared or went away, or the setting for them changed.</summary>
    public void NoteFullscreen(bool isFullscreen)
    {
        if (!isFullscreen || Cfg.ShowOverFullscreen) IsHiddenForFullscreen = false;
        else if (!IsPaused) IsHiddenForFullscreen = true;
    }
}
