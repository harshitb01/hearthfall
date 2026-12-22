using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace Hearthfall.Windows;

/// <summary>Plays songs with the media player that comes with Windows. It is only loaded for the first song.</summary>
internal sealed class SongPlayer : ISoundPlayer, IDisposable
{
    private MediaPlayer? player;
    private double volume;

    public Action? Finished { private get; set; }
    public Action? Failed { private get; set; }

    public double Volume
    {
        set
        {
            volume = value;
            if (player is not null) player.Volume = value;
        }
    }

    public bool Start(string path)
    {
        try
        {
            if (player is null)
            {
                player = new() { Volume = volume };
                player.MediaEnded += (_, _) => Finished?.Invoke();
                player.MediaFailed += (_, _) => Failed?.Invoke();
            }
            player.Open(new Uri(path));
            player.Play();
            return true;
        }
        // Some editions of Windows are sold without the media player.
        catch (Exception e) when (e is InvalidWmpVersionException or COMException or UriFormatException) { return false; }
    }

    public void Resume() => player?.Play();
    public void Pause() => player?.Pause();
    public void Dispose() => player?.Close();
}

/// <summary>Plays the sleigh bells and Santa's chime. A new sound cuts the last one short, as on the Mac.</summary>
internal sealed class BellPlayer
{
    private readonly Lazy<SoundPlayer> bells = new(() => Load(Chimes.Bells())), arrival = new(() => Load(Chimes.Arrival()));

    private static SoundPlayer Load(short[] samples) => new(new MemoryStream(Chimes.Wave(samples)));
    public void RingBells() => bells.Value.Play();
    public void PlayArrival() => arrival.Value.Play();
}
