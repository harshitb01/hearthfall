using System;
using System.Collections.Generic;

namespace Hearthfall;

// The scene uses the Mac app's coordinate system: device-independent points with y pointing up.

internal readonly record struct Pt(double X, double Y)
{
    public static readonly Pt Zero = default;
    public static Pt operator +(Pt a, Pt b) => new(a.X + b.X, a.Y + b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X - b.X, a.Y - b.Y);
    public static Pt operator *(Pt a, double k) => new(a.X * k, a.Y * k);
    public double Length => Math.Sqrt(X * X + Y * Y);
}

internal readonly record struct Vec(double X, double Y)
{
    public static readonly Vec Zero = default;
}

internal readonly record struct Sz(double Width, double Height);

internal readonly record struct Box(double X, double Y, double Width, double Height)
{
    public static readonly Box Zero = default;
    public double MinX => X;
    public double MidX => X + Width / 2;
    public double MaxX => X + Width;
    public double MinY => Y;
    public double MidY => Y + Height / 2;
    public double MaxY => Y + Height;
    public Pt Center => new(MidX, MidY);
    public bool Contains(Pt p) => p.X >= X && p.X < MaxX && p.Y >= Y && p.Y < MaxY;
    public bool Intersects(Box b) => X < b.MaxX && b.X < MaxX && Y < b.MaxY && b.Y < MaxY;
    public Box Inset(double dx, double dy) => new(X + dx, Y + dy, Width - dx * 2, Height - dy * 2);

    public Box Union(Box b)
    {
        double x = Math.Min(X, b.X), y = Math.Min(Y, b.Y);
        return new(x, y, Math.Max(MaxX, b.MaxX) - x, Math.Max(MaxY, b.MaxY) - y);
    }

    public Box Intersection(Box b)
    {
        double x = Math.Max(X, b.X), y = Math.Max(Y, b.Y);
        return new(x, y, Math.Max(0, Math.Min(MaxX, b.MaxX) - x), Math.Max(0, Math.Min(MaxY, b.MaxY) - y));
    }

    /// <summary>A rectangle of this size centred on the origin.</summary>
    public static Box Centered(double width, double height) => new(-width / 2, -height / 2, width, height);
}

/// <summary>x' = A·x + C·y + X, y' = B·x + D·y + Y.</summary>
internal readonly record struct Affine(double A, double B, double C, double D, double X, double Y)
{
    public static readonly Affine Identity = new(1, 0, 0, 1, 0, 0);
    public static Affine Translation(double x, double y) => new(1, 0, 0, 1, x, y);
    public static Affine Scaling(double x, double y) => new(x, 0, 0, y, 0, 0);

    public static Affine Rotation(double radians)
    {
        var (s, c) = Math.SinCos(radians);
        return new(c, s, -s, c, 0, 0);
    }

    /// <summary>Applies this transform first, then <paramref name="next"/>.</summary>
    public Affine Then(in Affine next) => new(
        A * next.A + B * next.C, A * next.B + B * next.D,
        C * next.A + D * next.C, C * next.B + D * next.D,
        X * next.A + Y * next.C + next.X, X * next.B + Y * next.D + next.Y);

    public Pt Apply(Pt p) => new(A * p.X + C * p.Y + X, B * p.X + D * p.Y + Y);
    public Pt Apply(double x, double y) => new(A * x + C * y + X, B * x + D * y + Y);
    public double Determinant => A * D - B * C;
    /// <summary>The average linear scale, used to turn local widths into pixels.</summary>
    public double Scale => Math.Sqrt(Math.Abs(Determinant));

    public Affine Inverse()
    {
        var k = Determinant;
        if (Math.Abs(k) < 1e-12) return Identity;
        k = 1 / k;
        return new(D * k, -B * k, -C * k, A * k, (C * Y - D * X) * k, (B * X - A * Y) * k);
    }

    public Box Bounds(Box b)
    {
        Pt p = Apply(b.X, b.Y), q = Apply(b.MaxX, b.Y), r = Apply(b.X, b.MaxY), s = Apply(b.MaxX, b.MaxY);
        double x0 = Math.Min(Math.Min(p.X, q.X), Math.Min(r.X, s.X)), x1 = Math.Max(Math.Max(p.X, q.X), Math.Max(r.X, s.X));
        double y0 = Math.Min(Math.Min(p.Y, q.Y), Math.Min(r.Y, s.Y)), y1 = Math.Max(Math.Max(p.Y, q.Y), Math.Max(r.Y, s.Y));
        return new(x0, y0, x1 - x0, y1 - y0);
    }
}

/// <summary>An sRGB colour with straight alpha.</summary>
internal readonly record struct Ink(double R, double G, double B, double A)
{
    public static readonly Ink Clear = new(0, 0, 0, 0);
    public static readonly Ink White = new(1, 1, 1, 1);
    public static readonly Ink Black = new(0, 0, 0, 1);
    public static readonly Ink SystemRed = new(255 / 255.0, 66 / 255.0, 69 / 255.0, 1);
    public static readonly Ink SystemGreen = new(48 / 255.0, 209 / 255.0, 88 / 255.0, 1);
    public static readonly Ink Orange = new(1, .5, 0, 1);
    public static readonly Ink LightGray = new(2 / 3.0, 2 / 3.0, 2 / 3.0, 1);

    public static Ink Rgb(double r, double g, double b, double a = 1) => new(r, g, b, a);
    public static Ink Gray(double w, double a = 1) => new(w, w, w, a);

    // Most of the Mac art is specified in macOS "calibrated" RGB: gamma 1.8 with Generic RGB primaries.
    // These coefficients reproduce AppKit's conversion to sRGB to within 0.1/255 on average.
    public static Ink Cal(double r, double g, double b, double a = 1)
    {
        r = Math.Pow(r, 1.8); g = Math.Pow(g, 1.8); b = Math.Pow(b, 1.8);
        return new(Encode(1.025223 * r - .026551 * g + .001343 * b),
                   Encode(.019445 * r + .947973 * g + .032634 * b),
                   Encode(-.001753 * r - .001415 * g + 1.003181 * b), a);
    }

    public static Ink CalGray(double w, double a = 1)
    {
        var v = Encode(Math.Pow(w, 1.8));
        return new(v, v, v, a);
    }

    private static double Encode(double v)
    {
        v = Math.Clamp(v, 0, 1);
        return v <= .0031308 ? 12.92 * v : 1.055 * Math.Pow(v, 1 / 2.4) - .055;
    }

    public Ink WithAlpha(double a) => this with { A = a };
    public bool IsClear => A <= 0;

    public static Ink Mix(Ink a, Ink b, double t) => new(
        a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t);

    /// <summary>Premultiplied 0xAARRGGBB, the layout of a Windows 32-bit bitmap.</summary>
    public uint Premultiplied(double opacity = 1)
    {
        double a = Math.Clamp(A * opacity, 0, 1), k = a * 255;
        return (uint)(a * 255) << 24 | (uint)(Math.Clamp(R, 0, 1) * k) << 16
             | (uint)(Math.Clamp(G, 0, 1) * k) << 8 | (uint)(Math.Clamp(B, 0, 1) * k);
    }
}

/// <summary>Random numbers for the scene. Tests seed it so runs can be repeated.</summary>
internal static class Rng
{
    private static ulong state = (ulong)Environment.TickCount64 * 0x9E3779B97F4A7C15UL ^ (ulong)Environment.ProcessId;

    public static void Seed(ulong seed) => state = seed;

    private static ulong Next()
    {
        var z = state += 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public static double Unit() => (Next() >> 11) * (1.0 / (1UL << 53));
    public static double Range(double low, double high) => low + (high - low) * Unit();
    public static double Range((double Low, double High) r) => Range(r.Low, r.High);
    /// <summary>Both ends included.</summary>
    public static int Int(int low, int high) => low + (int)(Next() % (ulong)(high - low + 1));
    public static bool Flip() => (Next() & 1) == 1;
    public static T Pick<T>(IReadOnlyList<T> items) => items[(int)(Next() % (ulong)items.Count)];

    public static T[] Shuffled<T>(IEnumerable<T> source)
    {
        var list = new List<T>(source).ToArray();
        for (var i = list.Length - 1; i > 0; i--)
        {
            var j = Int(0, i);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }
}
