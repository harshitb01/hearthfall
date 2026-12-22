using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace Hearthfall;

internal enum Cap { Butt, Round }

/// <summary>Anti-aliased coverage for one shape, one byte per pixel.</summary>
internal sealed class Mask
{
    public int X, Y, Width, Height;
    /// <summary>True when part of the shape fell outside the surface and was left out.</summary>
    public bool Clipped;
    public byte[] Data = [];
    // Where the shape's origin was when this was drawn, so it can be moved instead of redrawn.
    internal double? OriginX, OriginY;
    internal int SurfaceWidth, SurfaceHeight;

    public bool IsEmpty => Width <= 0 || Height <= 0;

    internal void Forget()
    {
        Width = 0;
        OriginX = null;
    }

    /// <summary>Adds the coverage of a mask that lies inside this one.</summary>
    internal void Include(Mask inner)
    {
        for (var y = 0; y < inner.Height; y++)
            for (var x = 0; x < inner.Width; x++)
            {
                ref var to = ref Data[(y + inner.Y - Y) * Width + x + inner.X - X];
                to = Math.Max(to, inner.Data[y * inner.Width + x]);
            }
    }

    /// <summary>The combined coverage of several masks. May reuse one of them.</summary>
    internal static Mask Union(List<Mask> parts)
    {
        int left = int.MaxValue, top = int.MaxValue, right = 0, bottom = 0;
        foreach (var p in parts)
        {
            left = Math.Min(left, p.X);
            top = Math.Min(top, p.Y);
            right = Math.Max(right, p.X + p.Width);
            bottom = Math.Max(bottom, p.Y + p.Height);
        }
        var whole = parts.Find(p => p.X == left && p.Y == top && p.X + p.Width == right && p.Y + p.Height == bottom)
            ?? new Mask { X = left, Y = top, Width = right - left, Height = bottom - top, Data = new byte[(right - left) * (bottom - top)] };
        foreach (var p in parts) if (p != whole) whole.Include(p);
        return whole;
    }

    internal bool Reserve(double x0, double y0, double x1, double y1, int surfaceWidth, int surfaceHeight)
    {
        SurfaceWidth = surfaceWidth;
        SurfaceHeight = surfaceHeight;
        double left = Math.Floor(x0), top = Math.Floor(y0), right = Math.Ceiling(x1), bottom = Math.Ceiling(y1);
        X = (int)Math.Clamp(left, 0, surfaceWidth);
        Y = (int)Math.Clamp(top, 0, surfaceHeight);
        Width = (int)Math.Clamp(right, 0, surfaceWidth) - X;
        Height = (int)Math.Clamp(bottom, 0, surfaceHeight) - Y;
        Clipped = left < 0 || top < 0 || right > surfaceWidth || bottom > surfaceHeight;
        if (IsEmpty) { Width = Height = 0; return false; }
        var size = Width * Height;
        if (Data.Length < size) Data = new byte[size + size / 4];
        return true;
    }
}

/// <summary>Turns paths into coverage masks. Scene fills follow SpriteKit's even-odd rule; textures use non-zero winding.</summary>
internal static class Raster
{
    [ThreadStatic] private static float[]? scratch;

    private static Span<float> Scratch(int size)
    {
        if (scratch is null || scratch.Length < size) scratch = new float[size + size / 2];
        var span = scratch.AsSpan(0, size);
        span.Clear();
        return span;
    }

    /// <summary>
    /// The edge softness SpriteKit gives a stroked line, measured from its own output: opacity is full out to
    /// <c>One</c> points from the centre line and falls evenly to nothing at <c>Zero</c>.
    /// </summary>
    public static (double Zero, double One) StrokeFalloff(double width, double glow) =>
        ((width < 1.74 ? Math.Clamp(.1 + .75 * width, .75, 1.3) : width / 2 + .408) + glow, Math.Max(.1, width / 2 - .792));

    public static void Fill(Mask mask, FlatPath path, in Affine toPixels, int surfaceWidth, int surfaceHeight, bool nonZero = false)
    {
        var b = path.X.Count == 0 ? default : toPixels.Bounds(path.Bounds);
        if (path.X.Count == 0 || !mask.Reserve(b.X, b.Y, b.MaxX, b.MaxY, surfaceWidth, surfaceHeight)) { mask.Width = mask.Height = 0; return; }
        int width = mask.Width, height = mask.Height, stride = width + 2;
        var cover = Scratch(stride * height);
        double ox = toPixels.X - mask.X, oy = toPixels.Y - mask.Y;
        for (var s = 0; s < path.Closed.Count; s++)
        {
            int from = path.Starts[s], to = path.Starts[s + 1];
            if (to - from < 2) continue;
            var (px, py) = Map(path, to - 1, toPixels, ox, oy);
            for (var i = from; i < to; i++)
            {
                var (x, y) = Map(path, i, toPixels, ox, oy);
                Edge(cover, stride, width, height, px, py, x, y);
                (px, py) = (x, y);
            }
        }
        var data = mask.Data;
        for (var y = 0; y < height; y++)
        {
            var row = cover.Slice(y * stride, width);
            var o = y * width;
            float sum = 0;
            for (var x = 0; x < row.Length; x++)
            {
                sum += row[x];
                var a = MathF.Abs(sum);
                if (a > 1) a = nonZero ? 1 : Fold(a);
                data[o + x] = (byte)(a * 255 + .5f);
            }
        }
    }

    // An odd number of overlapping layers is inside the shape, an even number is outside.
    private static float Fold(float a)
    {
        a -= 2 * MathF.Floor(a * .5f);
        return a > 1 ? 2 - a : a;
    }

    private static (float X, float Y) Map(FlatPath path, int i, in Affine t, double ox, double oy)
    {
        double x = path.X[i], y = path.Y[i];
        return ((float)(t.A * x + t.C * y + ox), (float)(t.B * x + t.D * y + oy));
    }

    // Adds one edge's signed area to the running coverage of each row it crosses.
    private static void Edge(Span<float> cover, int stride, int width, int height, float x0, float y0, float x1, float y1)
    {
        if (y0 == y1) return;
        float direction = 1;
        if (y0 > y1) { (x0, x1, y0, y1) = (x1, x0, y1, y0); direction = -1; }
        if (y1 <= 0 || y0 >= height) return;
        float slope = (x1 - x0) / (y1 - y0), x = x0;
        if (y0 < 0) { x -= y0 * slope; y0 = 0; }
        var last = Math.Min(height, (int)MathF.Ceiling(y1));
        for (var row = (int)y0; row < last; row++)
        {
            var step = MathF.Min(row + 1, y1) - MathF.Max(row, y0);
            var next = x + slope * step;
            var d = step * direction;
            float a = Math.Clamp(MathF.Min(x, next), 0, width), b = Math.Clamp(MathF.Max(x, next), 0, width);
            var line = cover.Slice(row * stride, stride);
            int first = (int)a, end = (int)MathF.Ceiling(b);
            if (end <= first + 1)
            {
                var middle = (a + b) * .5f - first;
                line[first] += d - d * middle;
                line[first + 1] += d * middle;
            }
            else
            {
                float s = 1 / (b - a), af = a - first, bf = b - end + 1;
                float head = .5f * s * (1 - af) * (1 - af), tail = .5f * s * bf * bf;
                line[first] += d * head;
                if (end == first + 2) line[first + 1] += d * (1 - head - tail);
                else
                {
                    var second = s * (1.5f - af);
                    line[first + 1] += d * (second - head);
                    for (var i = first + 2; i < end - 1; i++) line[i] += d * s;
                    line[end - 1] += d * (1 - (second + (end - first - 3) * s) - tail);
                }
                line[end] += d * tail;
            }
            x = next;
        }
    }

    /// <summary>
    /// Coverage falls from full at <paramref name="one"/> pixels from the centre line to nothing at <paramref name="zero"/>.
    /// An oval pen is <paramref name="oval"/> times as wide as it is tall, and the distances are its width.
    /// </summary>
    public static void Stroke(Mask mask, FlatPath path, in Affine toPixels, double zero, double one, Cap cap, int surfaceWidth, int surfaceHeight, double oval = 1)
    {
        if (path.X.Count == 0) { mask.Width = mask.Height = 0; return; }
        // Never let an edge get sharper than one pixel, or small shapes shimmer as they move.
        if (zero - one < 1) { var middle = (zero + one) / 2; zero = middle + .5; one = middle - .5; }
        var b = toPixels.Bounds(path.Bounds);
        if (!mask.Reserve(b.X - zero, b.Y - zero / oval, b.MaxX + zero, b.MaxY + zero / oval, surfaceWidth, surfaceHeight)) return;
        mask.Data.AsSpan(0, mask.Width * mask.Height).Clear();
        double ox = toPixels.X - mask.X, oy = toPixels.Y - mask.Y;
        float reach = (float)zero, gain = (float)(1 / (zero - one)), rise = (float)oval;
        for (var s = 0; s < path.Closed.Count; s++)
        {
            int from = path.Starts[s], to = path.Starts[s + 1], count = to - from;
            var closed = path.Closed[s] && count > 1;
            var segments = closed ? count : count - 1;
            var butt = cap == Cap.Butt && !closed;
            var (ax, ay) = Map(path, from, toPixels, ox, oy);
            for (var i = 0; i < segments; i++)
            {
                var (bx, by) = Map(path, i + 1 < count ? from + i + 1 : from, toPixels, ox, oy);
                Segment(mask, ax, ay * rise, bx, by * rise, reach, gain, rise, butt && i == 0, butt && i == segments - 1);
                (ax, ay) = (bx, by);
            }
        }
    }

    // Heights are stretched by "rise", which makes an oval pen round.
    private static void Segment(Mask mask, float ax, float ay, float bx, float by, float reach, float gain, float rise, bool cutStart, bool cutEnd)
    {
        float dx = bx - ax, dy = by - ay, length = MathF.Sqrt(dx * dx + dy * dy);
        if (length < 1e-4f) { if (cutStart || cutEnd) return; dx = 1; dy = 0; } else { dx /= length; dy /= length; }
        int top = Math.Max(0, (int)MathF.Floor((MathF.Min(ay, by) - reach) / rise)), bottom = Math.Min(mask.Height - 1, (int)MathF.Ceiling((MathF.Max(ay, by) + reach) / rise));
        float left = MathF.Min(ax, bx) - reach, right = MathF.Max(ax, bx) + reach;
        var slanted = MathF.Abs(dy) > .02f;
        for (var y = top; y <= bottom; y++)
        {
            var py = (y + .5f) * rise - ay;
            float from = left, to = right;
            if (slanted)
            {
                // Only the pixels within reach of the infinite line can be covered.
                float p = (dx * py - reach) / dy, q = (dx * py + reach) / dy;
                from = MathF.Max(from, ax + MathF.Min(p, q)); to = MathF.Min(to, ax + MathF.Max(p, q));
            }
            int x0 = Math.Max(0, (int)MathF.Floor(from)), x1 = Math.Min(mask.Width - 1, (int)MathF.Ceiling(to));
            var o = y * mask.Width;
            if (!cutStart && !cutEnd) x0 = Span4(mask.Data, o, x0, x1, mask.Width, .5f - ax, py, dx, dy, length, reach, gain);
            for (var x = x0; x <= x1; x++)
            {
                var px = x + .5f - ax;
                float along = px * dx + py * dy, distance = MathF.Abs(dx * py - dy * px), edge = 1;
                if (along < 0)
                {
                    if (cutStart) { edge = along + .5f; if (edge <= 0) continue; }
                    else distance = MathF.Sqrt(px * px + py * py);
                }
                else if (along > length)
                {
                    if (cutEnd) { edge = length - along + .5f; if (edge <= 0) continue; }
                    else { float qx = px - dx * length, qy = py - dy * length; distance = MathF.Sqrt(qx * qx + qy * qy); }
                }
                else
                {
                    if (cutStart && along < .5f) edge = along + .5f;
                    if (cutEnd && length - along < .5f) edge = MathF.Min(edge, length - along + .5f);
                }
                var v = (reach - distance) * gain;
                if (v <= 0) continue;
                var level = (byte)((v >= 1 ? 1 : v) * edge * 255 + .5f);
                if (level > mask.Data[o + x]) mask.Data[o + x] = level;
            }
        }
    }

    /// <summary>Works out a line's coverage four pixels at a time and returns the first pixel it did not reach.</summary>
    private static int Span4(byte[] data, int offset, int x, int last, int width, float shift, float py, float dx, float dy, float length, float reach, float gain)
    {
        if (!Vector128.IsHardwareAccelerated) return x;
        Vector128<float> px = Vector128.Create(x + shift) + Vector128.Create(0f, 1, 2, 3), none = Vector128<float>.Zero;
        for (; x <= last && x + 4 <= width; x += 4, px += Vector128.Create(4f))
        {
            // The nearest point of the segment to each pixel.
            var along = Vector128.Min(Vector128.Max(px * dx + Vector128.Create(py * dy), none), Vector128.Create(length));
            Vector128<float> ex = px - along * dx, ey = Vector128.Create(py) - along * dy;
            var v = (Vector128.Create(reach) - Vector128.Sqrt(ex * ex + ey * ey)) * gain;
            var level = Vector128.ConvertToInt32(Vector128.Min(Vector128.Max(v, none), Vector128<float>.One) * 255 + Vector128.Create(.5f));
            var words = Vector128.Narrow(level, level).AsUInt16();
            var bytes = Vector128.Narrow(words, words);
            ref var to = ref data[offset + x];
            var under = Vector128.CreateScalar(Unsafe.ReadUnaligned<uint>(ref to)).AsByte();
            Unsafe.WriteUnaligned(ref to, Vector128.Max(under, bytes).AsUInt32().ToScalar());
        }
        return x;
    }
}
