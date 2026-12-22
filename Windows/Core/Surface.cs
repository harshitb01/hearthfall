using System;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace Hearthfall;

/// <summary>A premultiplied 32-bit image, top row first. The memory can belong to a Windows bitmap.</summary>
internal sealed unsafe class Surface : IDisposable
{
    public readonly int Width, Height;
    public readonly uint* Pixels;
    private bool owned;

    public Surface(int width, int height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        Pixels = (uint*)NativeMemory.AllocZeroed((nuint)Width * (nuint)Height, 4);
        owned = true;
    }

    public Surface(int width, int height, nint memory)
    {
        Width = width;
        Height = height;
        Pixels = (uint*)memory;
    }

    public Span<uint> Row(int y) => new(Pixels + (long)y * Width, Width);
    public void Clear() => new Span<uint>(Pixels, Width * Height).Clear();

    public void Dispose()
    {
        if (owned) NativeMemory.Free(Pixels);
        owned = false;
    }

    private static Vector128<ushort> Scale255(Vector128<ushort> v)
    {
        v += Vector128.Create((ushort)128);
        return (v + (v >>> 8)) >>> 8;
    }

    private static Vector128<ushort> Alphas(Vector128<ushort> v) =>
        Vector128.Shuffle(v, Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7));

    private static uint Blend(uint under, uint over, bool add)
    {
        if (over == 0) return under;
        uint rb, ag;
        if (add)
        {
            rb = (under & 0xFF00FF) + (over & 0xFF00FF);
            ag = (under >> 8 & 0xFF00FF) + (over >> 8 & 0xFF00FF);
            // Saturate each channel that carried into its neighbour.
            rb |= 0x1000100 - (rb >> 8 & 0x10001);
            ag |= 0x1000100 - (ag >> 8 & 0x10001);
            return rb & 0xFF00FF | (ag & 0xFF00FF) << 8;
        }
        var keep = 255 - (over >> 24);
        rb = (under & 0xFF00FF) * keep + 0x800080;
        ag = (under >> 8 & 0xFF00FF) * keep + 0x800080;
        rb = rb + (rb >> 8 & 0xFF00FF) >> 8 & 0xFF00FF;
        ag = ag + (ag >> 8 & 0xFF00FF) & 0xFF00FF00;
        return over + (rb | ag);
    }

    internal static uint Over(uint under, uint over, bool add = false) => Blend(under, over, add);

    /// <summary>Multiplies all four channels by k/255.</summary>
    internal static uint Fade(uint colour, uint k)
    {
        if (k >= 255) return colour;
        uint rb = (colour & 0xFF00FF) * k + 0x800080, ag = (colour >> 8 & 0xFF00FF) * k + 0x800080;
        rb = rb + (rb >> 8 & 0xFF00FF) >> 8 & 0xFF00FF;
        ag = ag + (ag >> 8 & 0xFF00FF) & 0xFF00FF00;
        return rb | ag;
    }

    private static uint Tint(uint pixel, uint r, uint g, uint b)
    {
        static uint Times(uint x, uint y) { x = x * y + 128; return x + (x >> 8) >> 8; }
        return pixel & 0xFF000000 | Times(pixel >> 16 & 255, r) << 16 | Times(pixel >> 8 & 255, g) << 8 | Times(pixel & 255, b);
    }

    /// <summary>Paints a colour through a run of coverage bytes.</summary>
    private static void Cover(uint* to, byte* mask, int count, uint colour, bool add)
    {
        var opaque = colour >> 24 == 255 && !add;
        if (Vector128.IsHardwareAccelerated && count >= 4)
        {
            var c = Vector128.WidenLower(Vector128.Create(colour).AsByte());
            var full = Vector128.Create((ushort)255);
            var spread = Vector128.Create((byte)0, 0, 0, 0, 1, 1, 1, 1, 2, 2, 2, 2, 3, 3, 3, 3);
            for (; count >= 4; count -= 4, to += 4, mask += 4)
            {
                var four = *(uint*)mask;
                if (four == 0) continue;
                if (four == uint.MaxValue && opaque) { Vector128.Create(colour).Store(to); continue; }
                var (m0, m1) = Vector128.Widen(Vector128.Shuffle(Vector128.CreateScalar(four).AsByte(), spread));
                Vector128<ushort> s0 = Scale255(c * m0), s1 = Scale255(c * m1);
                var (d0, d1) = Vector128.Widen(Vector128.Load(to).AsByte());
                if (add)
                {
                    d0 = Vector128.Min(d0 + s0, full);
                    d1 = Vector128.Min(d1 + s1, full);
                }
                else
                {
                    d0 = s0 + Scale255(d0 * (full - Alphas(s0)));
                    d1 = s1 + Scale255(d1 * (full - Alphas(s1)));
                }
                Vector128.Narrow(d0, d1).AsUInt32().Store(to);
            }
        }
        for (; count > 0; count--, to++, mask++)
        {
            if (*mask != 0) *to = Blend(*to, Fade(colour, *mask), add);
        }
    }

    /// <summary>Lays a run of premultiplied pixels over another.</summary>
    private static void Merge(uint* to, uint* from, int count, uint fade, bool add)
    {
        if (Vector128.IsHardwareAccelerated && !add)
        {
            Vector128<ushort> full = Vector128.Create((ushort)255), f = Vector128.Create((ushort)fade);
            for (; count >= 4; count -= 4, to += 4, from += 4)
            {
                var source = Vector128.Load(from);
                if (source == Vector128<uint>.Zero) continue;
                var (s0, s1) = Vector128.Widen(source.AsByte());
                if (fade != 255) { s0 = Scale255(s0 * f); s1 = Scale255(s1 * f); }
                var (d0, d1) = Vector128.Widen(Vector128.Load(to).AsByte());
                d0 = s0 + Scale255(d0 * (full - Alphas(s0)));
                d1 = s1 + Scale255(d1 * (full - Alphas(s1)));
                Vector128.Narrow(d0, d1).AsUInt32().Store(to);
            }
        }
        for (; count > 0; count--, from++, to++)
            if (*from != 0) *to = Blend(*to, Fade(*from, fade), add);
    }

    /// <summary>Keeps only what a mask covers, when this surface's corner is at x, y.</summary>
    public void Trim(Mask mask, int x, int y)
    {
        for (var row = 0; row < Height; row++)
        {
            var line = Row(row);
            var inside = row + y >= mask.Y && row + y < mask.Y + mask.Height;
            for (var i = 0; i < Width; i++)
            {
                var column = i + x - mask.X;
                line[i] = inside && (uint)column < (uint)mask.Width ? Fade(line[i], mask.Data[(row + y - mask.Y) * mask.Width + column]) : 0;
            }
        }
    }

    /// <summary>Lays another surface over this one with its corner at x, y.</summary>
    public void Lay(Surface image, int x, int y, double opacity)
    {
        int x0 = Math.Max(0, x), x1 = Math.Min(Width, x + image.Width);
        for (var row = Math.Max(0, y); row < Math.Min(Height, y + image.Height) && x0 < x1; row++)
            Merge(Pixels + (long)row * Width + x0, image.Pixels + (long)(row - y) * image.Width + x0 - x, x1 - x0, (uint)(Math.Clamp(opacity, 0, 1) * 255 + .5), false);
    }

    /// <summary>Lays part of a row of an equally large surface over this one.</summary>
    public void LayRow(Surface image, int y, int x0, int x1) => Merge(Pixels + (long)y * Width + x0, image.Pixels + (long)y * Width + x0, x1 - x0, 255, false);

    /// <summary>Paints a colour through a mask, limited to rows from top up to bottom.</summary>
    public void Paint(Mask mask, uint colour, bool add, int top, int bottom)
    {
        if (colour == 0 || mask.IsEmpty) return;
        int y0 = Math.Max(top, mask.Y), y1 = Math.Min(bottom, mask.Y + mask.Height);
        fixed (byte* data = mask.Data)
            for (var y = y0; y < y1; y++)
                Cover(Pixels + (long)y * Width + mask.X, data + (y - mask.Y) * mask.Width, mask.Width, colour, add);
    }

    /// <summary>Paints a vertical colour ramp through a mask. The ramp runs from pixel row <paramref name="first"/> to <paramref name="last"/>.</summary>
    public void PaintRamp(Mask mask, uint[] ramp, double first, double last, double opacity, int top, int bottom)
    {
        if (mask.IsEmpty) return;
        int y0 = Math.Max(top, mask.Y), y1 = Math.Min(bottom, mask.Y + mask.Height);
        var fade = (uint)(Math.Clamp(opacity, 0, 1) * 255);
        fixed (byte* data = mask.Data)
            for (var y = y0; y < y1; y++)
            {
                var t = (y + .5 - first) / (last - first);
                var colour = Fade(ramp[Math.Clamp((int)(t * ramp.Length), 0, ramp.Length - 1)], fade);
                Cover(Pixels + (long)y * Width + mask.X, data + (y - mask.Y) * mask.Width, mask.Width, colour, false);
            }
    }

    private static uint Texel(uint* source, int w, int h, int x, int y) =>
        source[Math.Clamp(y, 0, h - 1) * w + Math.Clamp(x, 0, w - 1)];

    private static uint Lerp(uint a, uint b, uint t)
    {
        var rb = (a & 0xFF00FF) * (256 - t) + (b & 0xFF00FF) * t >> 8 & 0xFF00FF;
        var ag = (a >> 8 & 0xFF00FF) * (256 - t) + (b >> 8 & 0xFF00FF) * t & 0xFF00FF00;
        return rb | ag;
    }

    /// <summary>
    /// Draws a texture with smooth sampling. <paramref name="toPixels"/> maps the unit square (v pointing down) to pixels.
    /// </summary>
    public void Draw(Texture texture, in Affine toPixels, Ink tint, double opacity, bool add, int top, int bottom)
    {
        var fade = (uint)(Math.Clamp(opacity, 0, 1) * 255);
        if (fade == 0) return;
        double across = Math.Sqrt(toPixels.A * toPixels.A + toPixels.B * toPixels.B), down = Math.Sqrt(toPixels.C * toPixels.C + toPixels.D * toPixels.D);
        if (across < .01 || down < .01) return;
        var level = texture.Level(across, down);
        var bounds = toPixels.Bounds(new(0, 0, 1, 1));
        int y0 = Math.Max(top, (int)Math.Floor(bounds.Y - .5)), y1 = Math.Min(bottom, (int)Math.Ceiling(bounds.MaxY + .5));
        int x0 = Math.Max(0, (int)Math.Floor(bounds.X - .5)), x1 = Math.Min(Width, (int)Math.Ceiling(bounds.MaxX + .5));
        if (x0 >= x1 || y0 >= y1) return;
        var inverse = toPixels.Inverse();
        int w = level.Width, h = level.Height;
        double ux = inverse.A * w, uy = inverse.C * w, vx = inverse.B * h, vy = inverse.D * h;
        bool tinted = tint.R < .999 || tint.G < .999 || tint.B < .999;
        uint tr = (uint)(tint.R * 255), tg = (uint)(tint.G * 255), tb = (uint)(tint.B * 255);
        fixed (uint* source = level.Pixels)
        {
            for (var y = y0; y < y1; y++)
            {
                double u0 = (inverse.A * .5 + inverse.C * (y + .5) + inverse.X) * w - .5, v0 = (inverse.B * .5 + inverse.D * (y + .5) + inverse.Y) * h - .5;
                // Cover the pixels whose centres are inside the image, as a GPU does, so tiles meet without seams.
                double from = x0, to = x1;
                Narrow(u0, ux, w, ref from, ref to);
                Narrow(v0, vx, h, ref from, ref to);
                int a = Math.Max(x0, (int)Math.Ceiling(from - 1e-6)), b = Math.Min(x1, (int)Math.Ceiling(to - 1e-6));
                if (a >= b) continue;
                long u = (long)((u0 + ux * a) * 65536), v = (long)((v0 + vx * a) * 65536), du = (long)(ux * 65536), dv = (long)(vx * 65536);
                var pixel = Pixels + (long)y * Width + a;
                for (var x = a; x < b; x++, pixel++, u += du, v += dv)
                {
                    int iu = (int)(u >> 16), iv = (int)(v >> 16);
                    uint fu = (uint)(u >> 8 & 255), fv = (uint)(v >> 8 & 255), sample;
                    if ((uint)iu < (uint)(w - 1) && (uint)iv < (uint)(h - 1))
                    {
                        var p = source + iv * w + iu;
                        if ((p[0] | p[1] | p[w] | p[w + 1]) == 0) continue;
                        sample = Lerp(Lerp(p[0], p[1], fu), Lerp(p[w], p[w + 1], fu), fv);
                    }
                    else
                    {
                        sample = Lerp(Lerp(Texel(source, w, h, iu, iv), Texel(source, w, h, iu + 1, iv), fu),
                                      Lerp(Texel(source, w, h, iu, iv + 1), Texel(source, w, h, iu + 1, iv + 1), fu), fv);
                    }
                    if (sample == 0) continue;
                    if (tinted) sample = Tint(sample, tr, tg, tb);
                    *pixel = Blend(*pixel, Fade(sample, fade), add);
                }
            }
        }

        static void Narrow(double origin, double step, int size, ref double from, ref double to)
        {
            if (Math.Abs(step) < 1e-9) { if (origin < -.5 || origin >= size - .5) to = from - 1; return; }
            double a = (-.5 - origin) / step, b = (size - .5 - origin) / step;
            from = Math.Max(from, Math.Min(a, b));
            to = Math.Min(to, Math.Max(a, b));
        }
    }

    /// <summary>Copies an image that already has the right pixel size, with its top left corner at x, y.</summary>
    public void Stamp(Texture image, int x, int y, double opacity, bool add, int top, int bottom)
    {
        var fade = (uint)(Math.Clamp(opacity, 0, 1) * 255);
        if (fade == 0) return;
        int y0 = Math.Max(Math.Max(0, top), y), y1 = Math.Min(Math.Min(Height, bottom), y + image.Height);
        int x0 = Math.Max(0, x), x1 = Math.Min(Width, x + image.Width);
        if (x0 >= x1) return;
        fixed (uint* source = image.Pixels)
            for (var row = y0; row < y1; row++)
            {
                var from = source + (row - y) * image.Width + (x0 - x);
                var to = Pixels + (long)row * Width + x0;
                if (image.IsOpaque && fade == 255 && !add) { new Span<uint>(from, x1 - x0).CopyTo(new Span<uint>(to, x1 - x0)); continue; }
                Merge(to, from, x1 - x0, fade, add);
            }
    }
}
