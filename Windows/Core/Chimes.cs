using System;
using System.IO;

namespace Hearthfall;

/// <summary>Synthesises the sleigh bells and Santa's arrival chime as 16-bit mono samples.</summary>
internal static class Chimes
{
    public const int SampleRate = 44100;

    /// <summary>Samples as a sound file.</summary>
    public static byte[] Wave(short[] samples)
    {
        using var file = new MemoryStream(44 + samples.Length * 2);
        using var data = new BinaryWriter(file);
        data.Write("RIFF"u8);
        data.Write(36 + samples.Length * 2);
        data.Write("WAVEfmt "u8);
        data.Write(16);
        data.Write((short)1);                // PCM
        data.Write((short)1);                // mono
        data.Write(SampleRate);
        data.Write(SampleRate * 2);          // bytes per second
        data.Write((short)2);                // bytes per sample
        data.Write((short)16);
        data.Write("data"u8);
        data.Write(samples.Length * 2);
        foreach (var sample in samples) data.Write(sample);
        return file.ToArray();
    }

    private static short Sample(double value) => (short)(Math.Clamp(value, -1, 1) * short.MaxValue);

    public static short[] Bells()
    {
        var samples = new short[(int)(SampleRate * 2.1)];
        ReadOnlySpan<(double Start, double Length)> notes = [(0, .24), (.30, .24), (.60, .36), (1.08, .24), (1.38, .24), (1.68, .36)];
        for (var i = 0; i < samples.Length; i++)
        {
            double time = (double)i / SampleRate, value = 0;
            foreach (var (start, length) in notes)
            {
                var age = time - start;
                if (age < 0 || age >= length) continue;
                var phase = 2 * Math.PI * 659.25 * age;
                value += .11 * Math.Min(1, age / .008) * Math.Exp(-7 * age / length)
                    * (Math.Sin(phase) + .38 * Math.Sin(phase * 2.03) + .18 * Math.Sin(phase * 3.91));
            }
            samples[i] = Sample(value);
        }
        return samples;
    }

    public static short[] Arrival()
    {
        var samples = new short[(int)(SampleRate * 2.4)];
        ReadOnlySpan<(double Start, double Length, double Pitch)> notes =
        [
            (0, .45, 523.25), (.14, .45, 659.25), (.28, .50, 783.99), (.42, .65, 1046.50), (.62, .85, 1318.51),
            (.95, .35, 783.99), (1.12, .40, 1046.50), (1.30, .85, 1567.98),
        ];
        for (var i = 0; i < samples.Length; i++)
        {
            double time = (double)i / SampleRate, value = 0;
            foreach (var (start, length, pitch) in notes)
            {
                var age = time - start;
                if (age < 0 || age >= length) continue;
                var phase = 2 * Math.PI * pitch * age;
                value += .10 * Math.Min(1, age / .006) * Math.Exp(-5.2 * age / length)
                    * (Math.Sin(phase) + .36 * Math.Sin(phase * 2.01) + .16 * Math.Sin(phase * 3.96));
            }
            // A fine silver shimmer over the melody.
            var envelope = Math.Exp(-1.2 * time) * (.5 + .5 * Math.Sin(2 * Math.PI * 7.5 * time));
            var shimmer = Math.Sin(2 * Math.PI * 2637 * time) * .018 + Math.Sin(2 * Math.PI * 3136 * time) * .014;
            samples[i] = Sample(Math.Clamp(value + shimmer * envelope, -.85, .85));
        }
        return samples;
    }
}
