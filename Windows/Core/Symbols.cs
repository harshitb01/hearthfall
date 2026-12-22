using System;
using System.Collections.Generic;

namespace Hearthfall;

internal enum Symbol
{
    // Set in a line of text.
    Pause, Play, Cross, Previous, Next, Power, Timer, Notes,
    // Centred on a slider's thumb, a switch or a menu.
    Flake, Cluster, Wind, Peaks, Gauge, Sparkle, Note, Chevrons, Check,
}

/// <summary>One-colour symbols. Those used in text are designed on a 100-unit em with the baseline at 0; the others in points around their centre.</summary>
internal static class Symbols
{
    /// <summary>A shape to fill, or to stroke when it has a width. A rounded shape is filled and then stroked to soften its corners.</summary>
    private readonly record struct Part(VectorPath Path, double Width = 0, bool Rounded = false, Cap Cap = Cap.Round);

    private static readonly Dictionary<Symbol, Part[]> parts = [];

    /// <summary>The room a symbol takes in text, as a share of the font size.</summary>
    public static double Advance(Symbol symbol) => symbol switch
    {
        Symbol.Pause => .63,
        Symbol.Play => .817,
        Symbol.Cross => .761,
        Symbol.Previous or Symbol.Next => 1.003,
        Symbol.Power => .946,
        Symbol.Timer => .781,
        _ => .924,
    };

    public static void DrawInText(Canvas canvas, Symbol symbol, double x, double baseline, double fontSize, Ink colour)
    {
        var at = canvas.ToPixels.Apply(x, baseline);
        Draw(canvas, symbol, x, baseline + (Math.Round(at.Y) - at.Y) / canvas.Scale, fontSize / 100, colour);
    }

    public static void Draw(Canvas canvas, Symbol symbol, double x, double y, double scale, Ink colour)
    {
        if (!parts.TryGetValue(symbol, out var drawing)) parts[symbol] = drawing = Design(symbol);
        canvas.Save();
        canvas.Translate(x, y);
        canvas.Zoom(scale, scale);
        // A see-through symbol fades as a whole. Otherwise its lines would show through each other.
        var opaque = colour with { A = 1 };
        canvas.Layer(Reach(drawing), colour.A, layer =>
        {
            foreach (var (path, width, rounded, cap) in drawing)
            {
                if (width == 0 || rounded) layer.Fill(path, opaque);
                if (width > 0) layer.Stroke(path, opaque, width, cap);
            }
        });
        canvas.Restore();
    }

    private static Box Reach(Part[] drawing)
    {
        var box = drawing[0].Path.Bounds;
        foreach (var part in drawing) box = box.Union(part.Path.Bounds.Inset(-part.Width, -part.Width));
        return box;
    }

    private static Part Fill(string svg) => new(VectorPath.Parse(svg));
    private static Part Soft(string svg, double width) => new(VectorPath.Parse(svg), width, true);
    private static Part Line(string svg, double width, Cap cap = Cap.Round) => new(VectorPath.Parse(svg), width, false, cap);
    private static Part Disc(double x, double y, double rx, double ry) => new(VectorPath.Ellipse(new(x - rx, y - ry, rx * 2, ry * 2)));

    /// <summary>The same parts resized and moved to where the Mac's symbol sits.</summary>
    private static Part[] Placed(double width, double height, double x, double y, params Part[] parts) =>
        Array.ConvertAll(parts, part => part with { Path = new VectorPath().Add(part.Path, new Affine(width, 0, 0, height, x, y)) });

    private static Part Star(double x, double y, double reach)
    {
        var pinch = reach * .09;
        var path = new VectorPath().Move(x, y - reach);
        foreach (var (dx, dy) in new[] { (1, -1), (1, 1), (-1, 1), (-1, -1) })
        {
            var (endX, endY) = dx * dy < 0 ? (x + dx * reach, y) : (x, y + dy * reach);
            path.Quad(endX, endY, x + dx * pinch, y + dy * pinch);
        }
        return new(path.Close(), .3, true);
    }

    private static Part[] Design(Symbol symbol)
    {
        switch (symbol)
        {
            case Symbol.Pause: return [Fill("M6.8 -58.5 H26.3 V-9.6 H6.8 Z M36.8 -58.5 H56.3 V-9.6 H36.8 Z")];
            case Symbol.Play: return [Soft("M14 -61 L68 -35.5 L14 -10 Z", 9)];
            case Symbol.Cross: return [Line("M13 -60 L63 -10 M63 -60 L13 -10", 24, Cap.Butt)];
            case Symbol.Previous: return [Fill("M7.7 -58.3 H17 V-9 H7.7 Z"), Soft("M53 -56.5 V-10.5 L20 -33.6 Z M90.5 -56.5 V-10.5 L57.5 -33.6 Z", 3)];
            case Symbol.Next: return [Fill("M92.3 -58.3 H83 V-9 H92.3 Z"), Soft("M47 -56.5 V-10.5 L80 -33.6 Z M9.5 -56.5 V-10.5 L42.5 -33.6 Z", 3)];
            case Symbol.Power:
                return [new(new VectorPath().Arc(46.9, -35.6, 35.5, -Math.PI / 2 + .62, Math.PI * 1.5 - .62), 9), Line("M46.9 -73 V-38", 9)];
            case Symbol.Timer:
                return [new(VectorPath.Ellipse(new(8.8, -62.5, 60, 60)), 6), Line("M38.8 -32.5 V-51 M61.5 -61 L66 -56.5", 6), Fill("M31 -73.5 H46.6 V-67 H31 Z"),
                    Line("M38.8 -11.5 V-9 M15.4 -32.5 H17.6 M60 -32.5 H62.2 M22 -49.3 L23.5 -47.8 M55.6 -49.3 L54.1 -47.8 M22 -15.7 L23.5 -17.2 M55.6 -15.7 L54.1 -17.2", 4)];
            case Symbol.Notes:
                var head = new VectorPath().Add(VectorPath.Ellipse(new(-12.6, -9, 25.2, 18)), Affine.Rotation(-.35));
                return [Fill("M25.8 -66 L79.4 -79 V-64 L30 -52 V-5 H25.8 Z M75.2 -72 H79.4 V-18 H75.2 Z"),
                    new(new VectorPath().Add(head, Affine.Translation(17.5, -2))), new(new VectorPath().Add(head, Affine.Translation(66.9, -15)))];
            case Symbol.Flake:
                // The arms narrow towards the middle, and the twigs run parallel to the neighbouring arms.
                VectorPath arms = new(), tapers = new(), twigs = new();
                for (var i = 0; i < 6; i++)
                {
                    var turn = Affine.Rotation(i * Math.PI / 3);
                    arms.Add(VectorPath.Parse("M0 -2.32 V-4.86"), turn);
                    tapers.Add(VectorPath.Parse("M-.275 0 L-.4535 -2.32 H.4535 L.275 0 Z"), turn);
                    twigs.Add(VectorPath.Parse("M-1.435 -3.98 L0 -3.15 L1.435 -3.98"), turn);
                }
                return Placed(1, 1, 0, .2, new(tapers), new(arms, .907), new(twigs, .779));
            case Symbol.Cluster:
                return Placed(1, 1, -.45, .8, Disc(0, 0, 1.63, 1.63), Disc(-3.6, 0, 1.63, 1.63), Disc(3.6, 0, 1.63, 1.63),
                    Disc(-1.8, -3.15, 1.63, 1.63), Disc(1.8, -3.15, 1.63, 1.63), Disc(-1.8, 3.15, 1.63, 1.63), Disc(1.8, 3.15, 1.63, 1.63));
            case Symbol.Wind:
                return Placed(.95, 1, 0, .1, Line("M-5 -1.85 Q-2.6 -2.6 0 -2.15 C1.5 -2.1 1.5 -4.15 0 -4.15 C-.55 -4.15 -.95 -3.8 -1 -3.45", .7),
                    Line("M-5 .2 Q-2.7 -.45 -.3 .1 Q1.9 .65 3.4 .65 C5.5 .65 5.6 -2.4 3.55 -2.4 C2.7 -2.4 2.1 -1.85 2.05 -1.2", .7),
                    Line("M-5 2.15 Q-2.4 1.35 -.3 1.75 C1.7 2.2 1.6 4.2 0 4.2 C-.7 4.2 -1.1 3.7 -1.1 3.25", .7));
            case Symbol.Peaks:
                // Gaps separate the two mountains and set off their snow caps.
                return Placed(1, .87, -.4, .45, Soft("M-3.75 .5 L-2.6 -1.3 L-1.55 .35 L-2.1 .75 L-2.75 .35 L-3.3 .75 Z", .4), Soft("M-5.4 2.95 L-4.15 1.25 L-3.3 1.6 L-2.75 1.2 L-2.2 1.55 L-3 2.95 Z", .5),
                    Soft("M-.05 -.55 L1.6 -2.75 L3.25 -.55 L2.45 -.1 L1.6 -.6 L.75 -.1 Z", .4), Soft("M-2.05 2.95 L-.45 .2 L.75 .8 L1.6 .3 L2.45 .8 L3.65 .2 L5.35 2.95 Z", .5));
            case Symbol.Gauge:
                return Placed(1, 1, -.35, .15, new(VectorPath.Circle(4.75), 1.1), Disc(-2.05, 2.05, .52, .52), Disc(-2.9, 0, .52, .52), Disc(-2.05, -2.05, .52, .52),
                    Disc(0, -2.9, .52, .52), Disc(2.9, 0, .52, .52), Disc(2.05, 2.05, .52, .52), Soft("M-.65 -.3 L2.1 -2.05 L.35 .75 Z", .5), Disc(-.2, .25, .85, .85));
            case Symbol.Sparkle: return [Star(.55, 1.9, 3.7), Star(-2.6, -1.4, 1.7), Star(-.4, -4, 1)];
            case Symbol.Note:
                return Placed(.94, .96, -.15, .35, Disc(-1.8, 4.05, 2.05, 1.35), Fill("M-.6 -4.55 H.35 V4.05 H-.6 Z"), Soft("M-.45 -4.45 L3.6 -5.2 V-3.05 L-.45 -2.2 Z", .3));
            case Symbol.Chevrons: return [Line("M-2.3 -1.75 L0 -4 L2.3 -1.75 M-2.3 1.75 L0 4 L2.3 1.75", 1.25)];
            default: return [Line("M-3.4 .3 L-1.1 3 L3.4 -3.4", 1.5)];
        }
    }
}
