using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Hearthfall;

internal enum Face { Regular, Medium, Semibold, Bold, Thin }

/// <summary>
/// The app's text: outlines of the open-source Inter typeface, spaced to take the same room as the Mac's system font.
/// The outlines come from scripts/bake-lettering.swift. Song titles in other scripts fall back to the system's fonts.
/// </summary>
internal static class Lettering
{
    private sealed record Glyph(double Advance, VectorPath Outline);

    private const double Units = 2048;
    private static readonly (Dictionary<char, Glyph> Glyphs, Dictionary<int, double> Kerning)[] faces = Load();

    /// <summary>
    /// Draws text the built-in outlines can't. Returns its coverage with the text's origin at (0, 0) in pixels, and its width.
    /// </summary>
    public static Func<string, Face, double, (Mask Coverage, double Width)>? Fallback;

    private static (Dictionary<char, Glyph>, Dictionary<int, double>)[] Load()
    {
        using var packed = typeof(Lettering).Assembly.GetManifestResourceStream("Inter.glyphs") ?? throw new InvalidOperationException("The lettering is missing.");
        using var data = new BinaryReader(new BufferedStream(new DeflateStream(packed, CompressionMode.Decompress), 65536));
        double Length() => data.ReadInt16() / Units;
        var loaded = new (Dictionary<char, Glyph>, Dictionary<int, double>)[data.ReadByte()];
        for (var f = 0; f < loaded.Length; f++)
        {
            var glyphs = new Dictionary<char, Glyph>();
            for (int i = data.ReadUInt16(); i > 0; i--)
            {
                var character = (char)data.ReadUInt16();
                var advance = Length();
                var outline = new VectorPath();
                for (int k = data.ReadUInt16(); k > 0; k--)
                {
                    switch (data.ReadByte())
                    {
                        case 0: outline.Move(Length(), Length()); break;
                        case 1: outline.Line(Length(), Length()); break;
                        case 2: double cx = Length(), cy = Length(); outline.Quad(Length(), Length(), cx, cy); break;
                        default: outline.Close(); break;
                    }
                }
                glyphs[character] = new(advance, outline);
            }
            var kerning = new Dictionary<int, double>();
            for (int i = data.ReadUInt16(); i > 0; i--)
            {
                int pair = data.ReadUInt16() << 16 | data.ReadUInt16();
                kerning[pair] = Length();
            }
            loaded[f] = (glyphs, kerning);
        }
        return loaded;
    }

    public static bool Covers(string text, Face face)
    {
        foreach (var c in text) if (!faces[(int)face].Glyphs.ContainsKey(c)) return false;
        return true;
    }

    // The Mac's font spaces letters wider as they get smaller. Fitted to the width of every label in its control panel.
    private static double Spacing(Face face, double size) => Math.Max(.0086 - .0062 * (size - 10), -.0205) + face switch
    {
        Face.Medium => .0062,
        Face.Semibold => .0113,
        Face.Bold => .0174,
        _ => 0,
    };

    private static double Advance(string text, int i, Face face, double spacing)
    {
        var (glyphs, kerning) = faces[(int)face];
        var c = text[i];
        var advance = glyphs[c].Advance + spacing;
        if (i + 1 < text.Length && kerning.TryGetValue(c << 16 | text[i + 1], out var kern)) advance += kern;
        return advance;
    }

    /// <summary>Width in the same unit as <paramref name="size"/>. Extra letter spacing is a share of the font size.</summary>
    public static double Width(string text, Face face, double size, double? spacing = null)
    {
        if (!Covers(text, face)) return Fallback?.Invoke(text, face, size).Width ?? 0;
        double width = 0, gap = spacing ?? Spacing(face, size);
        for (var i = 0; i < text.Length; i++) width += Advance(text, i, face, gap);
        return width * size;
    }

    /// <summary>The outline of a line of text starting at the origin, with y pointing down.</summary>
    public static VectorPath Outline(string text, Face face, double size, double? spacing = null)
    {
        var path = new VectorPath();
        double x = 0, gap = spacing ?? Spacing(face, size);
        for (var i = 0; i < text.Length; i++)
        {
            path.Add(faces[(int)face].Glyphs[text[i]].Outline, new(size, 0, 0, -size, x * size, 0));
            x += Advance(text, i, face, gap);
        }
        return path;
    }

    /// <summary>
    /// Rounded lettering, like <see cref="Outline"/>. The thin letters are fitted into the space of a heavier face, less the
    /// width and height of the pen that will go around them.
    /// </summary>
    public static VectorPath Rounded(string text, Face face, double size, double spacing, double wide, double tall)
    {
        var path = new VectorPath();
        double x = 0;
        for (var i = 0; i < text.Length; i++)
        {
            Box space = faces[(int)face].Glyphs[text[i]].Outline.Bounds, thin = faces[(int)Face.Thin].Glyphs[text[i]].Outline.Bounds;
            if (thin.Width > 0)
            {
                double sx = Math.Max(0, space.Width - wide) / thin.Width, sy = Math.Max(0, space.Height - tall) / thin.Height;
                double left = x + space.MidX - thin.MidX * sx, up = space.MidY - thin.MidY * sy;
                path.Add(faces[(int)Face.Thin].Glyphs[text[i]].Outline, new(sx * size, 0, 0, -sy * size, left * size, -up * size));
            }
            x += Advance(text, i, face, spacing);
        }
        return path;
    }

    /// <summary>Shortens text to fit, ending it with an ellipsis.</summary>
    public static string Fit(string text, Face face, double size, double width)
    {
        if (Width(text, face, size) <= width) return text;
        for (var n = text.Length - 1; n > 0; n--)
        {
            if (char.IsHighSurrogate(text[n - 1])) continue;
            var shorter = text[..n].TrimEnd() + "…";
            if (Width(shorter, face, size) <= width) return shorter;
        }
        return "…";
    }
}
