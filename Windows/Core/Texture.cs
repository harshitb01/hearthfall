using System;
using System.Collections.Generic;

namespace Hearthfall;

/// <summary>A premultiplied image with smaller copies for drawing it at reduced size.</summary>
internal sealed class Texture
{
    public readonly int Width, Height;
    public readonly uint[] Pixels;
    /// <summary>Size in points.</summary>
    public readonly Sz Size;
    public readonly bool IsOpaque;
    private Texture? half;
    private Texture? fitted;

    public Texture(int width, int height, uint[] pixels, Sz size)
    {
        Width = width;
        Height = height;
        Pixels = pixels;
        Size = size;
        IsOpaque = true;
        foreach (var p in pixels) if (p >> 24 != 255) { IsOpaque = false; break; }
    }

    /// <summary>Draws a texture in y-up points, at twice the resolution of a standard screen.</summary>
    public static Texture Make(double width, double height, Action<Canvas> draw, double scale = 2)
    {
        using var surface = new Surface((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale));
        draw(new Canvas(surface, new(scale, 0, 0, -scale, 0, height * scale)));
        return From(surface, new(width, height));
    }

    public static Texture From(Surface surface, Sz size)
    {
        var pixels = new uint[surface.Width * surface.Height];
        for (var y = 0; y < surface.Height; y++) surface.Row(y).CopyTo(pixels.AsSpan(y * surface.Width));
        return new(surface.Width, surface.Height, pixels, size);
    }

    /// <summary>The smallest copy that still has at least one texel per pixel.</summary>
    internal Texture Level(double pixelsAcross, double pixelsDown)
    {
        var level = this;
        while (level.Width > 2 && level.Height > 2 && level.Width >= pixelsAcross * 2 && level.Height >= pixelsDown * 2)
        {
            if (level.half is null) lock (level.Pixels) level.half ??= level.Halved();
            level = level.half;
        }
        return level;
    }

    private Texture Halved()
    {
        int w = Math.Max(1, Width / 2), h = Math.Max(1, Height / 2);
        var small = new uint[w * h];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                int i = y * 2 * Width + x * 2;
                uint a = Pixels[i], b = Pixels[i + 1], c = Pixels[i + Width], d = Pixels[i + Width + 1];
                uint rb = (a & 0xFF00FF) + (b & 0xFF00FF) + (c & 0xFF00FF) + (d & 0xFF00FF) + 0x20002;
                uint ag = (a >> 8 & 0xFF00FF) + (b >> 8 & 0xFF00FF) + (c >> 8 & 0xFF00FF) + (d >> 8 & 0xFF00FF) + 0x20002;
                small[y * w + x] = rb >> 2 & 0xFF00FF | (ag >> 2 & 0xFF00FF) << 8;
            }
        return new(w, h, small, Size);
    }

    /// <summary>A copy resampled to an exact pixel size, kept until another size is asked for.</summary>
    internal Texture Fitted(int width, int height)
    {
        if (width == Width && height == Height) return this;
        lock (Pixels)
        {
            if (fitted is not null && fitted.Width == width && fitted.Height == height) return fitted;
            using var surface = new Surface(width, height);
            surface.Draw(this, new(width, 0, 0, height, 0, 0), Ink.White, 1, false, 0, height);
            return fitted = From(surface, Size);
        }
    }

    /// <summary>This square image turned anticlockwise by a number of quarter turns.</summary>
    public Texture Turned(int quarters)
    {
        if (Width != Height || quarters % 4 == 0) return this;
        var turned = new uint[Pixels.Length];
        var n = Width;
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                turned[y * n + x] = (quarters % 4) switch
                {
                    1 => Pixels[x * n + n - 1 - y],
                    2 => Pixels[(n - 1 - y) * n + n - 1 - x],
                    _ => Pixels[(n - 1 - x) * n + y],
                };
        return new(n, n, turned, Size);
    }
}

internal readonly record struct Stop(double At, Ink Colour);

/// <summary>A colour ramp, interpolated the way Core Graphics does: colour and alpha separately.</summary>
internal sealed class Gradient
{
    private const int Steps = 512;
    private readonly uint[] ramp = new uint[Steps + 1];

    public Gradient(params Stop[] stops)
    {
        for (int i = 0, k = 0; i <= Steps; i++)
        {
            var t = (double)i / Steps;
            while (k < stops.Length - 2 && t > stops[k + 1].At) k++;
            var (from, to) = (stops[k], stops[Math.Min(k + 1, stops.Length - 1)]);
            var span = to.At - from.At;
            ramp[i] = Ink.Mix(from.Colour, to.Colour, span <= 0 ? t >= to.At ? 1 : 0 : Math.Clamp((t - from.At) / span, 0, 1)).Premultiplied();
        }
    }

    /// <summary>Colours at equal distances.</summary>
    public static Gradient Evenly(params Ink[] colours)
    {
        var stops = new Stop[colours.Length];
        for (var i = 0; i < stops.Length; i++) stops[i] = new(stops.Length == 1 ? 0 : (double)i / (stops.Length - 1), colours[i]);
        return new(stops);
    }

    public uint At(double t) => ramp[(int)(Math.Clamp(t, 0, 1) * Steps + .5)];
}

/// <summary>A soft shadow. <paramref name="Blur"/> is the Core Graphics blur radius.</summary>
internal readonly record struct Shade(Ink Colour, double Dx, double Dy, double Blur);

/// <summary>A drawing context in the style of Core Graphics, used for textures, the backdrop and the control panel.</summary>
internal sealed class Canvas
{
    private readonly Surface surface;
    private readonly Stack<(Affine, Mask?, double)> saved = [];
    private readonly Mask scratch = new();
    private Affine transform;
    private Mask? clip;
    private double opacity = 1;

    public Canvas(Surface surface, Affine toPixels)
    {
        this.surface = surface;
        transform = toPixels;
    }

    public Surface Surface => surface;
    public Affine ToPixels => transform;
    /// <summary>Pixels per point.</summary>
    public double Scale => transform.Scale;

    public void Save() => saved.Push((transform, clip, opacity));
    public void Restore() => (transform, clip, opacity) = saved.Pop();
    public void Concat(in Affine t) => transform = t.Then(transform);
    public void Translate(double x, double y) => Concat(Affine.Translation(x, y));
    public void Rotate(double radians) => Concat(Affine.Rotation(radians));
    public void Zoom(double x, double y) => Concat(Affine.Scaling(x, y));
    public void Fade(double by) => opacity *= by;

    public void Clip(VectorPath path)
    {
        var mask = new Mask();
        Raster.Fill(mask, path.Flatten(Scale), transform, surface.Width, surface.Height, true);
        if (clip is not null) Intersect(mask, clip);
        clip = mask;
    }

    public void Clip(Box box) => Clip(VectorPath.Rect(box));

    private static void Intersect(Mask mask, Mask with)
    {
        for (var y = 0; y < mask.Height; y++)
            for (var x = 0; x < mask.Width; x++)
            {
                int cx = x + mask.X - with.X, cy = y + mask.Y - with.Y;
                var level = (uint)cx < (uint)with.Width && (uint)cy < (uint)with.Height ? with.Data[cy * with.Width + cx] : 0;
                ref var m = ref mask.Data[y * mask.Width + x];
                m = (byte)(m * level / 255);
            }
    }

    private void Paint(Mask mask, Ink colour, bool add)
    {
        if (mask.IsEmpty) return;
        if (clip is not null) Intersect(mask, clip);
        surface.Paint(mask, colour.Premultiplied(opacity), add, 0, surface.Height);
    }

    public void Fill(VectorPath path, Ink colour, bool add = false)
    {
        Raster.Fill(scratch, path.Flatten(Scale), transform, surface.Width, surface.Height, true);
        Paint(scratch, colour, add);
    }

    public void Fill(Box box, Ink colour) => Fill(VectorPath.Rect(box), colour);
    public void FillEllipse(Box box, Ink colour) => Fill(VectorPath.Ellipse(box), colour);
    public void FillRounded(Box box, double radius, Ink colour) => Fill(VectorPath.Rounded(box, radius), colour);

    public void Stroke(VectorPath path, Ink colour, double width, Cap cap = Cap.Butt, bool add = false)
    {
        var half = width * Scale / 2;
        Raster.Stroke(scratch, path.Flatten(Scale), transform, half + .5, half - .5, cap, surface.Width, surface.Height);
        Paint(scratch, colour, add);
    }

    /// <summary>
    /// Text with its baseline starting at x, y. The baseline is moved to a whole pixel to keep small text crisp.
    /// The pen goes around the letters and gives them the extra weight macOS adds to its text.
    /// </summary>
    public void Text(string text, double x, double y, Face face, double size, Ink colour, double? spacing = null, double pen = .3, Shade? shadow = null)
    {
        if (Lettering.Covers(text, face))
        {
            var at = transform.Apply(x, y);
            Pen([(Lettering.Outline(text, face, size, spacing), pen, pen)], transform with { X = at.X, Y = Math.Round(at.Y) }, true, colour, shadow);
            return;
        }
        if (Lettering.Fallback?.Invoke(text, face, size * Scale).Coverage is not { IsEmpty: false } mask) return;
        var origin = transform.Apply(x, y);
        var body = new Mask { X = mask.X + (int)Math.Round(origin.X), Y = mask.Y + (int)Math.Round(origin.Y), Width = mask.Width, Height = mask.Height, Data = mask.Data };
        if (shadow is { } s) Cast(body, s);
        Paint(Crop(body), colour, false);
    }

    /// <summary>Paints lines as one shape, each drawn with an oval pen of its own width and height.</summary>
    public void Pen(ReadOnlySpan<(VectorPath Path, double Wide, double Tall)> lines, Ink colour, bool filled = false, Shade? shadow = null) =>
        Pen(lines, transform, filled, colour, shadow);

    private void Pen(ReadOnlySpan<(VectorPath Path, double Wide, double Tall)> lines, in Affine placed, bool filled, Ink colour, Shade? shadow)
    {
        var parts = new List<Mask>();
        foreach (var (path, wide, tall) in lines)
        {
            var flat = path.Flatten(Scale);
            var half = wide * Scale / 2;
            if (wide > 0) Raster.Stroke(Part(), flat, placed, half + .5, half - .5, Cap.Round, surface.Width, surface.Height, wide / tall);
            if (filled) Raster.Fill(Part(), flat, placed, surface.Width, surface.Height, true);
        }
        parts.RemoveAll(p => p.IsEmpty);
        if (parts.Count == 0) return;
        var body = Mask.Union(parts);
        if (shadow is { } s) Cast(body, s);
        Paint(body, colour, false);

        Mask Part() { parts.Add(new()); return parts[^1]; }
    }

    /// <summary>A soft shadow of a filled shape. <paramref name="blur"/> is the Core Graphics blur radius.</summary>
    public void Shadow(VectorPath path, Ink colour, double dx, double dy, double blur)
    {
        var spread = (int)Math.Ceiling(blur * Scale * 1.5) + 1;
        var shape = new Mask();
        var moved = Affine.Translation(dx, dy).Then(transform);
        // Rasterise into a larger space so shapes near the edge keep their full shadow.
        var shifted = moved with { X = moved.X + spread, Y = moved.Y + spread };
        Raster.Fill(shape, path.Flatten(Scale), shifted, surface.Width + spread * 2, surface.Height + spread * 2, true);
        shape.X -= spread;
        shape.Y -= spread;
        Cast(shape, new(colour, 0, 0, blur));
    }

    // Paints a mask's shadow, moved by whole pixels.
    private void Cast(Mask shape, in Shade shadow)
    {
        if (shape.IsEmpty) return;
        var spread = (int)Math.Ceiling(shadow.Blur * Scale * 1.5) + 1;
        var (dx, dy) = ((int)Math.Round(shadow.Dx * Scale), (int)Math.Round(shadow.Dy * Scale));
        var grown = new Mask { X = shape.X + dx - spread, Y = shape.Y + dy - spread, Width = shape.Width + spread * 2, Height = shape.Height + spread * 2 };
        grown.Data = new byte[grown.Width * grown.Height];
        for (var y = 0; y < shape.Height; y++)
            Array.Copy(shape.Data, y * shape.Width, grown.Data, (y + spread) * grown.Width + spread, shape.Width);
        Blur(grown, shadow.Blur * Scale / 2);
        Paint(Crop(grown), shadow.Colour, false);
    }

    private Mask Crop(Mask mask)
    {
        int x0 = Math.Max(0, mask.X), y0 = Math.Max(0, mask.Y), x1 = Math.Min(surface.Width, mask.X + mask.Width), y1 = Math.Min(surface.Height, mask.Y + mask.Height);
        var cut = new Mask { X = x0, Y = y0, Width = Math.Max(0, x1 - x0), Height = Math.Max(0, y1 - y0) };
        if (cut.IsEmpty) return cut;
        cut.Data = new byte[cut.Width * cut.Height];
        for (var y = 0; y < cut.Height; y++)
            Array.Copy(mask.Data, (y + y0 - mask.Y) * mask.Width + x0 - mask.X, cut.Data, y * cut.Width, cut.Width);
        return cut;
    }

    /// <summary>Three box blurs, which together are very close to a Gaussian with this standard deviation in pixels.</summary>
    internal static void Blur(Mask mask, double sigma)
    {
        if (sigma < .3) return;
        var radius = Math.Max(1, (int)Math.Round((Math.Sqrt(4 * sigma * sigma + 1) - 1) / 2));
        var line = new byte[Math.Max(mask.Width, mask.Height)];
        for (var pass = 0; pass < 3; pass++)
        {
            for (var y = 0; y < mask.Height; y++) Run(mask.Data, y * mask.Width, 1, mask.Width);
            for (var x = 0; x < mask.Width; x++) Run(mask.Data, x, mask.Width, mask.Height);
        }

        void Run(byte[] data, int origin, int step, int count)
        {
            int sum = 0, size = radius * 2 + 1;
            for (var i = 0; i < count; i++) line[i] = data[origin + i * step];
            for (var i = 0; i < Math.Min(radius, count); i++) sum += line[i];
            for (var i = 0; i < count; i++)
            {
                if (i + radius < count) sum += line[i + radius];
                if (i - radius - 1 >= 0) sum -= line[i - radius - 1];
                data[origin + i * step] = (byte)((sum + size / 2) / size);
            }
        }
    }

    private delegate double Position(double x, double y);

    // Evaluates a gradient at every pixel of a mask (or the whole clip).
    private unsafe void Shade(Mask? area, Gradient gradient, Position position, bool before, bool after, bool add)
    {
        int x0 = 0, y0 = 0, x1 = surface.Width, y1 = surface.Height;
        if (area is not null) { x0 = area.X; y0 = area.Y; x1 = area.X + area.Width; y1 = area.Y + area.Height; }
        if (clip is not null)
        {
            x0 = Math.Max(x0, clip.X); y0 = Math.Max(y0, clip.Y);
            x1 = Math.Min(x1, clip.X + clip.Width); y1 = Math.Min(y1, clip.Y + clip.Height);
        }
        if (x0 >= x1) return;
        var inverse = transform.Inverse();
        var fade = (uint)(Math.Clamp(opacity, 0, 1) * 255);
        System.Threading.Tasks.Parallel.For(y0, y1, y =>
        {
            var row = surface.Row(y);
            for (var x = x0; x < x1; x++)
            {
                var level = fade;
                if (area is not null) level = level * area.Data[(y - area.Y) * area.Width + x - area.X] / 255;
                if (clip is not null) level = level * clip.Data[(y - clip.Y) * clip.Width + x - clip.X] / 255;
                if (level == 0) continue;
                var p = inverse.Apply(x + .5, y + .5);
                var t = position(p.X, p.Y);
                if (double.IsNaN(t) || t < 0 && !before || t > 1 && !after) continue;
                row[x] = Surface.Over(row[x], Surface.Fade(gradient.At(t), level), add);
            }
        });
    }

    private static Position Along(Pt from, Pt to)
    {
        double dx = to.X - from.X, dy = to.Y - from.Y, k = 1 / Math.Max(1e-9, dx * dx + dy * dy);
        return (x, y) => ((x - from.X) * dx + (y - from.Y) * dy) * k;
    }

    // The larger solution for the circle that passes through a point, as Core Graphics defines radial gradients.
    private static Position Between(Pt from, double r0, Pt to, double r1)
    {
        double cx = to.X - from.X, cy = to.Y - from.Y, dr = r1 - r0, a = cx * cx + cy * cy - dr * dr;
        return (x, y) =>
        {
            double px = x - from.X, py = y - from.Y, b = px * cx + py * cy + r0 * dr, c = px * px + py * py - r0 * r0;
            if (Math.Abs(a) < 1e-9) return Math.Abs(b) < 1e-12 ? double.NaN : c / (2 * b);
            var root = b * b - a * c;
            if (root < 0) return double.NaN;
            root = Math.Sqrt(root);
            double high = Math.Max((b + root) / a, (b - root) / a), low = Math.Min((b + root) / a, (b - root) / a);
            return r0 + high * dr >= 0 ? high : r0 + low * dr >= 0 ? low : double.NaN;
        };
    }

    /// <summary>Paints the current clip with a linear gradient.</summary>
    public void Linear(Gradient gradient, Pt from, Pt to, bool before = false, bool after = false, bool add = false) =>
        Shade(null, gradient, Along(from, to), before, after, add);

    public void Radial(Gradient gradient, Pt from, double r0, Pt to, double r1, bool before = false, bool after = false, bool add = false) =>
        Shade(null, gradient, Between(from, r0, to, r1), before, after, add);

    public void Radial(Gradient gradient, Pt centre, double radius, bool add = false) =>
        Shade(null, gradient, Between(centre, 0, centre, radius), false, false, add);

    public void FillLinear(VectorPath path, Gradient gradient, Pt from, Pt to)
    {
        var mask = new Mask();
        Raster.Fill(mask, path.Flatten(Scale), transform, surface.Width, surface.Height, true);
        if (!mask.IsEmpty) Shade(mask, gradient, Along(from, to), true, true, false);
    }

    public void FillRadial(VectorPath path, Gradient gradient, Pt centre, double radius)
    {
        var mask = new Mask();
        Raster.Fill(mask, path.Flatten(Scale), transform, surface.Width, surface.Height, true);
        if (!mask.IsEmpty) Shade(mask, gradient, Between(centre, 0, centre, radius), true, true, false);
    }

    /// <summary>Draws a group and then lays it down as one, so overlapping parts fade together.</summary>
    public void Layer(Box area, double alpha, Action<Canvas> draw)
    {
        if (alpha >= 1) { draw(this); return; }
        var box = transform.Bounds(area);
        int x = (int)Math.Floor(box.X), y = (int)Math.Floor(box.Y);
        using var layer = new Surface((int)Math.Ceiling(box.MaxX) - x, (int)Math.Ceiling(box.MaxY) - y);
        draw(new(layer, transform with { X = transform.X - x, Y = transform.Y - y }));
        if (clip is not null) layer.Trim(clip, x, y);
        surface.Lay(layer, x, y, alpha * opacity);
    }

    /// <summary>Draws an image into a box, the right way up whichever way y points.</summary>
    public void Image(Texture image, Box box, double alpha = 1, Ink? tint = null, bool add = false)
    {
        var place = (transform.D > 0 ? new Affine(box.Width, 0, 0, box.Height, box.X, box.Y) : new(box.Width, 0, 0, -box.Height, box.X, box.MaxY)).Then(transform);
        surface.Draw(image, place, tint ?? Ink.White, alpha * opacity, add, 0, surface.Height);
    }
}
