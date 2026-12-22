using System;
using System.IO;

namespace Hearthfall;

/// <summary>The tray icon: the Mac's menu bar snowflake, which turns once every 6.5 seconds.</summary>
internal static class TrayArt
{
    /// <summary>Pictures for a sixth of a turn. After that the snowflake looks the same again.</summary>
    public const int Frames = 12;
    public const double FrameSeconds = 6.5 / 6 / Frames;

    /// <summary>One picture as an icon file.</summary>
    public static byte[] Flake(int size, int frame, bool dark, bool dimmed)
    {
        using var image = new Surface(size, size);
        var canvas = new Canvas(image, Affine.Scaling(size / 16.0, size / 16.0));
        canvas.Translate(8, 8);
        canvas.Rotate(frame * Math.PI / 3 / Frames);
        const double scale = 1.38;
        Symbols.Draw(canvas, Symbol.Flake, 0, -.2 * scale, scale, Ink.Black);

        int maskRow = (size + 31) / 32 * 4, length = 40 + size * size * 4 + maskRow * size;
        using var file = new MemoryStream(22 + length);
        using var data = new BinaryWriter(file);
        void Shorts(params ReadOnlySpan<short> values) { foreach (var v in values) data.Write(v); }
        void Ints(params ReadOnlySpan<int> values) { foreach (var v in values) data.Write(v); }

        Shorts(0, 1, 1);                    // an icon file with one image
        data.Write((byte)size);
        data.Write((byte)size);
        Shorts(0, 1, 32);
        Ints(length, 22);
        Ints(40, size, size * 2);           // a bitmap with a mask under it, bottom row first
        Shorts(1, 32);
        Ints(0, size * size * 4, 0, 0, 0, 0);
        for (var y = size - 1; y >= 0; y--)
            foreach (var pixel in image.Row(y)) data.Write((uint)Math.Round((pixel >> 24) * (dimmed ? .42 : 1)) << 24 | (dark ? 0 : 0xFFFFFFu));
        data.Write(new byte[maskRow * size]); // the mask stays empty because the colours have their own transparency
        return file.ToArray();
    }
}
