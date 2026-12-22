using System;
using System.Collections.Generic;
using System.IO;

namespace Hearthfall;

internal sealed record Track(string Title, string Subtitle, string? Path);

/// <summary>Plays one sound file at a time. The Windows app supplies it.</summary>
internal interface ISoundPlayer
{
    /// <summary>Opens a file and plays it from the start.</summary>
    bool Start(string path);
    void Resume();
    void Pause();
    double Volume { set; }
    Action? Finished { set; }
    Action? Failed { set; }
}

/// <summary>The built-in holiday recordings followed by the user's own songs.</summary>
internal sealed class Jukebox
{
    public const string Credits =
        "The five built-in holiday recordings are by Kevin MacLeod (incompetech.com) under CC BY 4.0. The MP3 tags and embedded artwork were removed. Use + Add to play music from your PC.\n\n" +
        "Hearthfall builds on SnowTale by Shi Yike and the SnowTale Contributors under the MIT License. The license is included with the app. Its lettering uses the Inter typeface under the SIL Open Font License.";

    private static readonly (string File, string Title)[] builtIn =
    [
        ("We Wish You", "We Wish You a Merry Christmas"),
        ("Jingle Bells", "Jingle Bells"),
        ("Deck the Halls B", "Deck the Halls"),
        ("Silent Night", "Silent Night"),
        ("Dance Of The Sugar Plum Fairies", "Dance of the Sugar Plum Fairies"),
    ];

    private readonly ISoundPlayer player;
    private readonly List<Track> tracks = [];
    private readonly List<string> added = [];
    private string? open;
    private double volume = .68;

    public Jukebox(string directory, IEnumerable<string> songs, ISoundPlayer player)
    {
        this.player = player;
        player.Volume = volume;
        player.Finished = () => { if (IsPlaying) { open = null; Next(); } };
        player.Failed = () => { open = null; IsPlaying = false; };
        foreach (var (file, title) in builtIn)
        {
            var path = Path.Combine(directory, file + ".mp3");
            if (File.Exists(path)) tracks.Add(new(title, "Kevin MacLeod", path));
        }
        if (tracks.Count == 0) tracks.Add(new("Music files not found", "Use + Add to choose a song", null));
        foreach (var song in songs)
        {
            // Remember songs on a drive that isn't there right now.
            if (File.Exists(song)) Append(song); else added.Add(song);
        }
    }

    public IReadOnlyList<Track> Tracks => tracks;
    /// <summary>The user's own songs, to open again next time.</summary>
    public IReadOnlyList<string> Added => added;
    public int Index { get; private set; }
    public Track Current => tracks[Index];
    public bool IsPlaying { get; private set; }
    public bool Shuffle;

    public double Volume
    {
        get => volume;
        set => player.Volume = volume = Math.Clamp(value, 0, 1);
    }

    private bool Append(string path)
    {
        if (tracks.Exists(t => string.Equals(t.Path, path, StringComparison.OrdinalIgnoreCase))) return false;
        tracks.Add(new(Path.GetFileNameWithoutExtension(path), "Local Music", path));
        added.Add(path);
        return true;
    }

    public void Toggle()
    {
        if (IsPlaying) Pause(); else PlayCurrent();
    }

    public void Play(int index)
    {
        if (index < 0 || index >= tracks.Count) return;
        Index = index;
        PlayCurrent();
    }

    public void Pause()
    {
        IsPlaying = false;
        player.Pause();
    }

    public void Next()
    {
        var next = Shuffle && tracks.Count > 1 ? Rng.Int(0, tracks.Count - 1) : Index + 1;
        if (next == Index) next++;
        Index = next % tracks.Count;
        if (IsPlaying) PlayCurrent();
    }

    public void Previous()
    {
        Index = (Index + tracks.Count - 1) % tracks.Count;
        if (IsPlaying) PlayCurrent();
    }

    /// <summary>Adds songs and plays the first new one.</summary>
    public void Add(IEnumerable<string> paths)
    {
        var first = tracks.Count;
        foreach (var path in paths) Append(path);
        if (tracks.Count > first) Play(first);
    }

    private void PlayCurrent()
    {
        var path = Current.Path;
        if (path is null) { IsPlaying = false; return; }
        if (path == open && !IsPlaying)
        {
            player.Resume();
            IsPlaying = true;
            return;
        }
        IsPlaying = player.Start(path);
        open = IsPlaying ? path : null;
    }
}
