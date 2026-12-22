using System;
using System.Collections.Generic;

namespace Hearthfall;

/// <summary>
/// A path of lines and Bézier curves. Curve methods take the end point first and the control points after it,
/// the same order as the Mac drawing code this was ported from.
/// </summary>
internal sealed class VectorPath
{
    private enum Verb : byte { Move, Line, Quad, Cubic, Close }

    private readonly List<Verb> verbs = [];
    private readonly List<Pt> points = [];
    private readonly Dictionary<int, FlatPath> flattened = [];
    private Pt start, current;
    private Box? bounds;

    public bool IsEmpty => verbs.Count == 0;
    public Pt CurrentPoint => current;

    public static VectorPath Rect(Box r) { var p = new VectorPath(); p.AddRect(r); return p; }
    public static VectorPath Ellipse(Box r) { var p = new VectorPath(); p.AddEllipse(r); return p; }
    public static VectorPath Circle(double radius) => Ellipse(new(-radius, -radius, radius * 2, radius * 2));
    public static VectorPath Rounded(Box r, double radius) { var p = new VectorPath(); p.AddRoundedRect(r, radius); return p; }

    /// <summary>Reads the absolute M, L, H, V, Q, C and Z commands of an SVG path.</summary>
    public static VectorPath Parse(string svg)
    {
        var path = new VectorPath();
        var at = 0;
        double Next()
        {
            while (svg[at] is ' ' or ',') at++;
            var from = at;
            if (svg[at] == '-') at++;
            while (at < svg.Length && (char.IsAsciiDigit(svg[at]) || svg[at] == '.')) at++;
            return double.Parse(svg.AsSpan(from, at - from), System.Globalization.CultureInfo.InvariantCulture);
        }
        var command = ' ';
        while (true)
        {
            while (at < svg.Length && svg[at] is ' ' or ',') at++;
            if (at == svg.Length) return path;
            if (char.IsAsciiLetter(svg[at])) command = svg[at++];
            switch (command)
            {
                case 'M': path.Move(Next(), Next()); command = 'L'; break;
                case 'L': path.Line(Next(), Next()); break;
                case 'H': path.Line(Next(), path.current.Y); break;
                case 'V': path.Line(path.current.X, Next()); break;
                case 'Q': { double cx = Next(), cy = Next(); path.Quad(Next(), Next(), cx, cy); break; }
                case 'C': { double ax = Next(), ay = Next(), bx = Next(), by = Next(); path.Cubic(Next(), Next(), ax, ay, bx, by); break; }
                case 'Z': path.Close(); break;
                default: throw new FormatException($"Unknown path command '{command}'.");
            }
        }
    }

    private void Add(Verb verb) { verbs.Add(verb); flattened.Clear(); bounds = null; }

    public VectorPath Move(double x, double y)
    {
        Add(Verb.Move);
        points.Add(start = current = new(x, y));
        return this;
    }

    public VectorPath Line(double x, double y)
    {
        Add(Verb.Line);
        points.Add(current = new(x, y));
        return this;
    }

    public VectorPath Quad(double x, double y, double cx, double cy)
    {
        Add(Verb.Quad);
        points.Add(new(cx, cy));
        points.Add(current = new(x, y));
        return this;
    }

    public VectorPath Cubic(double x, double y, double c1x, double c1y, double c2x, double c2y)
    {
        Add(Verb.Cubic);
        points.Add(new(c1x, c1y));
        points.Add(new(c2x, c2y));
        points.Add(current = new(x, y));
        return this;
    }

    public VectorPath Move(Pt p) => Move(p.X, p.Y);
    public VectorPath Line(Pt p) => Line(p.X, p.Y);
    public VectorPath Quad(Pt to, Pt control) => Quad(to.X, to.Y, control.X, control.Y);
    public VectorPath Cubic(Pt to, Pt c1, Pt c2) => Cubic(to.X, to.Y, c1.X, c1.Y, c2.X, c2.Y);

    public VectorPath Close()
    {
        if (verbs.Count > 0 && verbs[^1] != Verb.Close) { Add(Verb.Close); current = start; }
        return this;
    }

    public VectorPath Lines(params ReadOnlySpan<Pt> through)
    {
        for (var i = 0; i < through.Length; i++) { if (i == 0) Move(through[i]); else Line(through[i]); }
        return this;
    }

    public VectorPath AddRect(Box r) => Move(r.X, r.Y).Line(r.MaxX, r.Y).Line(r.MaxX, r.MaxY).Line(r.X, r.MaxY).Close();

    private const double Kappa = .5522847498;

    public VectorPath AddEllipse(Box r)
    {
        double cx = r.MidX, cy = r.MidY, rx = r.Width / 2, ry = r.Height / 2, kx = rx * Kappa, ky = ry * Kappa;
        return Move(cx + rx, cy)
            .Cubic(cx, cy + ry, cx + rx, cy + ky, cx + kx, cy + ry)
            .Cubic(cx - rx, cy, cx - kx, cy + ry, cx - rx, cy + ky)
            .Cubic(cx, cy - ry, cx - rx, cy - ky, cx - kx, cy - ry)
            .Cubic(cx + rx, cy, cx + kx, cy - ry, cx + rx, cy - ky)
            .Close();
    }

    public VectorPath AddRoundedRect(Box r, double radius)
    {
        var c = Math.Min(radius, Math.Min(r.Width, r.Height) / 2);
        if (c <= 0) return AddRect(r);
        double k = c * (1 - Kappa), x0 = r.X, y0 = r.Y, x1 = r.MaxX, y1 = r.MaxY;
        return Move(x0 + c, y0).Line(x1 - c, y0)
            .Cubic(x1, y0 + c, x1 - k, y0, x1, y0 + k).Line(x1, y1 - c)
            .Cubic(x1 - c, y1, x1, y1 - k, x1 - k, y1).Line(x0 + c, y1)
            .Cubic(x0, y1 - c, x0 + k, y1, x0, y1 - k).Line(x0, y0 + c)
            .Cubic(x0 + c, y0, x0, y0 + k, x0 + k, y0).Close();
    }

    /// <summary>Angles are in radians; <paramref name="clockwise"/> is judged with y pointing up.</summary>
    public VectorPath Arc(double cx, double cy, double radius, double from, double to, bool clockwise = false)
    {
        var sweep = to - from;
        const double full = Math.PI * 2;
        if (clockwise) { while (sweep > 0) sweep -= full; if (sweep < -full) sweep = -full; }
        else { while (sweep < 0) sweep += full; if (sweep > full) sweep = full; }
        var steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(sweep) / (Math.PI / 2) - 1e-9));
        double step = sweep / steps, k = 4 / 3.0 * Math.Tan(step / 4), a = from;
        var (s0, c0) = Math.SinCos(a);
        Pt first = new(cx + radius * c0, cy + radius * s0);
        if (verbs.Count == 0 || verbs[^1] == Verb.Close) Move(first); else Line(first);
        for (var i = 0; i < steps; i++)
        {
            var (s1, c1) = Math.SinCos(a += step);
            Cubic(cx + radius * c1, cy + radius * s1,
                  cx + radius * (c0 - k * s0), cy + radius * (s0 + k * c0),
                  cx + radius * (c1 + k * s1), cy + radius * (s1 - k * c1));
            (s0, c0) = (s1, c1);
        }
        return this;
    }

    public VectorPath Add(VectorPath other, Affine? transform = null)
    {
        var t = transform ?? Affine.Identity;
        var i = 0;
        foreach (var verb in other.verbs)
        {
            switch (verb)
            {
                case Verb.Move: Move(t.Apply(other.points[i++])); break;
                case Verb.Line: Line(t.Apply(other.points[i++])); break;
                case Verb.Quad: Quad(t.Apply(other.points[i + 1]), t.Apply(other.points[i])); i += 2; break;
                case Verb.Cubic: Cubic(t.Apply(other.points[i + 2]), t.Apply(other.points[i]), t.Apply(other.points[i + 1])); i += 3; break;
                default: Close(); break;
            }
        }
        return this;
    }

    /// <summary>The box around the drawn outline (not its control points).</summary>
    public Box Bounds => bounds ??= Flatten(4).Bounds;

    /// <summary>Turns curves into short lines, fine enough to be drawn at the given scale.</summary>
    public FlatPath Flatten(double scale)
    {
        // Scales within the same half-octave share a result.
        var level = Math.Clamp((int)Math.Ceiling(Math.Log2(Math.Max(scale, .05)) * 2), -8, 14);
        if (flattened.TryGetValue(level, out var cached)) return cached;
        var tolerance = .12 / Math.Pow(2, level / 2.0);
        var flat = new FlatPath();
        var i = 0;
        Pt at = default, first = default;
        foreach (var verb in verbs)
        {
            switch (verb)
            {
                case Verb.Move: flat.Begin(first = at = points[i++]); break;
                case Verb.Line: flat.Add(at = points[i++]); break;
                case Verb.Quad:
                {
                    Pt c = points[i], e = points[i + 1];
                    i += 2;
                    var bend = (at - c * 2 + e).Length;
                    var n = Math.Clamp((int)Math.Ceiling(Math.Sqrt(bend / (4 * tolerance))), 1, 200);
                    for (var k = 1; k <= n; k++)
                    {
                        double t = (double)k / n, u = 1 - t;
                        flat.Add(at * (u * u) + c * (2 * u * t) + e * (t * t));
                    }
                    at = e;
                    break;
                }
                case Verb.Cubic:
                {
                    Pt c1 = points[i], c2 = points[i + 1], e = points[i + 2];
                    i += 3;
                    var bend = Math.Max((at - c1 * 2 + c2).Length, (c1 - c2 * 2 + e).Length);
                    var n = Math.Clamp((int)Math.Ceiling(Math.Sqrt(bend * .75 / tolerance)), 1, 200);
                    for (var k = 1; k <= n; k++)
                    {
                        double t = (double)k / n, u = 1 - t;
                        flat.Add(at * (u * u * u) + c1 * (3 * u * u * t) + c2 * (3 * u * t * t) + e * (t * t * t));
                    }
                    at = e;
                    break;
                }
                default: flat.Close(); at = first; break;
            }
        }
        flat.Finish();
        return flattened[level] = flat;
    }

    /// <summary>The point a fraction of the way along the path's length.</summary>
    public Pt PointAt(double fraction)
    {
        var flat = Flatten(4);
        if (flat.X.Count == 0) return Pt.Zero;
        double total = 0;
        flat.ForEachSegment((x0, y0, x1, y1) => total += Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)));
        double remaining = Math.Clamp(fraction, 0, 1) * total;
        Pt result = new(flat.X[0], flat.Y[0]);
        var found = false;
        flat.ForEachSegment((x0, y0, x1, y1) =>
        {
            if (found) return;
            var length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
            var t = length > 0 ? Math.Min(1, remaining / length) : 1;
            result = new(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t);
            if (remaining <= length) found = true;
            remaining -= length;
        });
        return result;
    }
}

/// <summary>A path reduced to straight lines, grouped into subpaths.</summary>
internal sealed class FlatPath
{
    public readonly List<double> X = [], Y = [];
    /// <summary>Index of each subpath's first point, plus one past the end.</summary>
    public readonly List<int> Starts = [];
    public readonly List<bool> Closed = [];
    public Box Bounds { get; private set; }

    public void Begin(Pt p) { Starts.Add(X.Count); Closed.Add(false); X.Add(p.X); Y.Add(p.Y); }

    public void Add(Pt p)
    {
        if (Starts.Count == 0 || Closed[^1]) Begin(X.Count > 0 ? new(X[Starts[^1]], Y[Starts[^1]]) : p);
        X.Add(p.X); Y.Add(p.Y);
    }

    public void Close() { if (Closed.Count > 0) Closed[^1] = true; }

    public void Finish()
    {
        Starts.Add(X.Count);
        if (X.Count == 0) return;
        double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
        for (var i = 0; i < X.Count; i++)
        {
            x0 = Math.Min(x0, X[i]); x1 = Math.Max(x1, X[i]);
            y0 = Math.Min(y0, Y[i]); y1 = Math.Max(y1, Y[i]);
        }
        Bounds = new(x0, y0, x1 - x0, y1 - y0);
    }

    public void ForEachSegment(Action<double, double, double, double> visit)
    {
        for (var s = 0; s < Closed.Count; s++)
        {
            int from = Starts[s], to = Starts[s + 1];
            for (var i = from + 1; i < to; i++) visit(X[i - 1], Y[i - 1], X[i], Y[i]);
            if (Closed[s] && to - from > 1) visit(X[to - 1], Y[to - 1], X[from], Y[from]);
        }
    }
}
