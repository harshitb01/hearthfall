using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearthfall.Windows;

/// <summary>Draws text with the fonts of Windows, for song titles in scripts that the built-in lettering doesn't have.</summary>
internal static class SystemText
{
    private static readonly Dictionary<(string, Face, double), (Mask, double)> drawn = [];

    /// <summary>The text's coverage around its origin on the baseline, and its width. The size is in pixels.</summary>
    public static (Mask Coverage, double Width) Draw(string text, Face face, double size)
    {
        if (drawn.TryGetValue((text, face, size), out var known)) return known;
        var weight = face switch
        {
            Face.Bold => FontWeights.Bold,
            Face.Semibold => FontWeights.SemiBold,
            Face.Medium => FontWeights.Medium,
            Face.Thin => FontWeights.Light,
            _ => FontWeights.Normal,
        };
        var words = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal), size, Brushes.Black, 1);
        // Letters can reach past the line's own box.
        var room = (int)Math.Ceiling(size / 2) + 1;
        int width = (int)Math.Ceiling(words.WidthIncludingTrailingWhitespace) + room * 2, height = (int)Math.Ceiling(words.Height) + room * 2;
        var baseline = (int)Math.Round(words.Baseline);

        var visual = new DrawingVisual();
        using (var canvas = visual.RenderOpen()) canvas.DrawText(words, new(room, room + baseline - words.Baseline));
        var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new uint[width * height];
        picture.CopyPixels(pixels, width * 4, 0);

        var mask = new Mask { X = -room, Y = -room - baseline, Width = width, Height = height, Data = new byte[width * height] };
        for (var i = 0; i < pixels.Length; i++) mask.Data[i] = (byte)(pixels[i] >> 24);
        if (drawn.Count > 300) drawn.Clear();
        return drawn[(text, face, size)] = (mask, words.WidthIncludingTrailingWhitespace);
    }
}
