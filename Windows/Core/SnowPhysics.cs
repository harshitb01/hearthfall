using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearthfall;

internal readonly record struct SnowLayer(
    (double Low, double High) Size, (double Low, double High) VisualScale, (double Low, double High) Speed,
    (double Low, double High) Alpha, (double Low, double High) Sway, double Wind, double Z)
{
    public static readonly SnowLayer[] All =
    [
        new((1.7, 3.0), (.75, 1.04), (22, 37), (.46, .82), (4, 12), .50, 1),
        new((3.0, 5.2), (.76, 1.28), (38, 63), (.68, 1.00), (9, 19), .85, 2),
        new((6.0, 9.0), (1.15, 1.90), (57, 86), (.27, .55), (14, 31), 1.25, 7),
    ];
}

internal static class SnowTextures
{
    public static Texture Flake(bool soft = false) => Texture.Make(64, 64, c =>
    {
        double[] at = soft ? [0, .13, .50, 1] : [0, .61, .85, 1];
        c.Radial(new(new(at[0], Ink.Cal(1, 1, 1)), new(at[1], Ink.Cal(.98, .99, 1, .84)),
                     new(at[2], Ink.Cal(.87, .93, 1, .20)), new(at[3], Ink.Cal(.82, .90, 1, 0))), new(32, 32), 32);
    });

    public static Texture Clump() => Texture.Make(48, 40, c =>
    {
        c.Clip(new VectorPath().Move(2, 13)
            .Quad(10, 26, 0, 23).Quad(23, 35, 12, 39).Quad(32, 30, 31, 38).Quad(45, 20, 46, 33)
            .Quad(37, 8, 49, 12).Quad(16, 7, 27, 1).Quad(2, 13, 5, 3).Close());
        c.Linear(Gradient.Evenly(Ink.Cal(.84, .88, .92), Ink.Cal(.98, .99, 1)), new(28, 3), new(19, 35), true, true);
    });

    /// <summary>The ball itself, lit from the top left. This part never rotates.</summary>
    public static Texture Snowball() => Texture.Make(128, 128, c =>
    {
        c.Clip(VectorPath.Ellipse(new(1, 1, 126, 126)));
        c.Radial(new(new(0, Ink.Cal(1, 1, 1)), new(.55, Ink.Cal(.94, .96, 1)), new(1, Ink.Cal(.68, .75, .88))),
                 new(128 * .38, 128 * .64), 0, new(64, 64), 128 * .55, after: true);
    });

    /// <summary>Grey-blue specks over the ball. This layer turns, which makes rolling visible.</summary>
    public static Texture Specks() => Texture.Make(128, 128, c =>
    {
        c.Clip(VectorPath.Ellipse(new(6, 6, 116, 116)));
        for (var i = 0; i < 82; i++)
        {
            var d = Rng.Range(1.5, 6);
            var colour = Ink.Cal(.60, .72, .84, Rng.Range(.18, .53));
            double x = Rng.Range(6, 114), y = Rng.Range(6, 114);
            c.FillEllipse(new(x, y, d, d), colour);
        }
    });

    public static Texture Glow() => Texture.Make(48, 48, c =>
        c.Radial(new(new(0, Ink.White), new(.24, Ink.Gray(1, .72)), new(.56, Ink.Gray(1, .18)), new(1, Ink.Gray(1, 0))), new(24, 24), 24));

    /// <summary>Snow is blue-grey at its base and white by four fifths of its height.</summary>
    public static readonly uint[] DriftRamp = MakeDriftRamp();

    private static uint[] MakeDriftRamp()
    {
        var gradient = new Gradient(new Stop(0, Ink.Cal(.66, .77, .88)), new Stop(.35, Ink.Cal(.84, .91, .96)), new Stop(.80, Ink.Cal(.98, .99, 1)));
        return Enumerable.Range(0, 256).Select(i => gradient.At(i / 255.0)).ToArray();
    }
}

internal sealed class Snowball : IProp
{
    public Node Node { get; } = new();
    public readonly SpriteNode Body, Specks;
    public double X, Y, R = Cfg.BallStartRadius;
    /// <summary>The surface it rests on; null while falling, dragged or stacked.</summary>
    public Pile? Pile;
    /// <summary>The ball it is stacked on, when part of a snowman.</summary>
    public Snowball? Below;
    public bool Falling, Dragging;
    public Vec Vel;
    /// <summary>Roll momentum carried onto a lower surface after landing.</summary>
    public double SlideVx;
    /// <summary>Projectiles burst when they land; balls that roll off an edge land intact.</summary>
    public bool BurstOnLand;
    public bool ThrownByPlayer;
    public double DropStartY;
    public bool MarkedForRemoval;
    public Node? Decor;
    public SnowScene.Buddy? Shooter;

    public Snowball(Texture body, Texture specks)
    {
        Body = new(body);
        Specks = new(specks) { ZPosition = .1, ZRotation = Rng.Range(0, 6.28) };
        Node.ZPosition = 6.5;
        Node.AddChild(Body);
        Node.AddChild(Specks);
    }

    public void Layout()
    {
        Node.Position = new(X, Y);
        Body.Size = Specks.Size = new(R * 2, R * 2);
    }

    public void Drop(Vec vel, bool keepStack = false, bool burst = false, bool thrownByPlayer = false)
    {
        Falling = true;
        Dragging = false;
        Pile = null;
        if (!keepStack) Below = null;
        SlideVx = 0;
        BurstOnLand = burst;
        ThrownByPlayer = thrownByPlayer;
        DropStartY = Y;
        MarkedForRemoval = false;
        Node.IsHidden = false;
        Vel = vel;
    }
}

internal sealed class Flake(Texture texture)
{
    public readonly SpriteNode Node = new(texture);
    public Vec Vel;
    public double Size = 4, SwayAmp, SwayFreq = 1, Phase, WindFactor = 1, Spin, SnowLoad;
    public int Rebounds;
    /// <summary>Falls in front of windows and only lands on the taskbar or ground.</summary>
    public bool InFront;
    /// <summary>A clump sliding off a surface, pulled down by gravity.</summary>
    public bool IsClump;
    public nint IgnoreId = -1;
    public double IgnoreUntil;
    public bool CanSettle;
    public double SettleBelowY = double.MaxValue;
    public bool DiscardOnLanding;
    public bool NearCamera;
    public double BaseAlpha = 1, BaseVisualSize = 8;
}

/// <summary>A snow drift: a height map drawn as a smooth white mound.</summary>
internal sealed class Pile
{
    private readonly Node root = new() { ZPosition = 5 };
    private readonly ShapeNode body = new(), shade = new(), powder = new(), grain = new();
    private double minX, topY, nextShed;
    private Vec velocity;

    public double Width { get; private set; }
    public double MaxH;
    public double[] H;
    /// <summary>Greatest height per column, tapering at both ends so the drift looks rounded.</summary>
    public double[] Caps;
    /// <summary>Columns hidden behind a window in front.</summary>
    public bool[] Occ;
    /// <summary>Lets ground snow grow into rolling mounds when nothing clears it.</summary>
    public bool AllowMoundGrowth;
    public bool Dirty;

    public Pile(double minX, double topY, double width, double maxH, Node parent)
    {
        this.minX = minX;
        this.topY = topY;
        Width = width;
        MaxH = maxH;
        var n = Columns(width);
        H = new double[n];
        Occ = new bool[n];
        Caps = MakeCaps(n, maxH);
        foreach (var node in new[] { shade, body, powder, grain })
        {
            node.Stroke = Ink.Clear;
            node.LineWidth = 0;
            root.AddChild(node);
        }
        root.Position = new(minX, topY);
        shade.Fill = Ink.Cal(.15, .27, .42, .38);
        shade.Y = -.85;
        shade.ZPosition = -.05;
        body.Fill = Ink.White;
        body.FillRamp = SnowTextures.DriftRamp;
        powder.Fill = Ink.Cal(.98, .99, 1, .48);
        powder.ZPosition = .05;
        grain.Fill = Ink.Cal(.55, .69, .83, .22);
        grain.ZPosition = .07;
        parent.AddChild(root);
    }

    public double MinX { get => minX; set { minX = value; root.X = value; } }
    public double TopY { get => topY; set { topY = value; root.Y = value; } }
    public int Count => H.Length;
    public double Total => H.Sum();

    private static int Columns(double width) => Math.Max(1, (int)Math.Ceiling(width / Cfg.ColW));

    private static double[] MakeCaps(int n, double maxH)
    {
        var caps = new double[n];
        for (var i = 0; i < n; i++)
        {
            var edge = Math.Min(i + .5, n - i - .5) * Cfg.ColW;
            caps[i] = maxH * Math.Sqrt(Math.Min(1, edge / (maxH * 2.2)));
        }
        return caps;
    }

    public void UpdateMaxH(double value)
    {
        if (Math.Abs(value - MaxH) <= .2) return;
        MaxH = value;
        Caps = MakeCaps(Count, MaxH);
        for (var i = 0; i < Count; i++)
        {
            if (H[i] <= Caps[i]) continue;
            H[i] = Caps[i];
            Dirty = true;
        }
    }

    public int? Col(double x)
    {
        var local = x - minX;
        return local >= 0 && local < Width ? (int)(local / Cfg.ColW) : null;
    }

    private double LocalX(int c)
    {
        var left = c * Cfg.ColW;
        return (left + Math.Min(left + Cfg.ColW, Width)) * .5;
    }

    public double ColX(int c) => minX + LocalX(c);
    public double Surface(int c) => topY + H[c];

    public void Resize(double newMinX, double newWidth)
    {
        double oldMinX = minX, oldWidth = Width;
        var oldSnow = H;
        MinX = newMinX;
        Width = newWidth;
        var n = Columns(newWidth);
        Caps = MakeCaps(n, MaxH);
        Occ = new bool[n];
        H = new double[n];
        for (var c = 0; c < n; c++)
        {
            var x = ColX(c) - oldMinX;
            H[c] = x >= 0 && x < oldWidth ? Math.Min(Caps[c], oldSnow[(int)(x / Cfg.ColW)]) : 0;
        }
        Dirty = true;
    }

    /// <summary>Decides whether a moving surface throws snow, and how much of it.</summary>
    public (Vec Fling, double Fraction)? Shake(Vec current, double time, bool enabled)
    {
        double kickX = velocity.X - current.X, kickY = velocity.Y - current.Y;
        velocity = current;
        var stress = Math.Max(Math.Max(Math.Abs(kickX) * .7, Math.Max(0, kickY) * .65), Math.Abs(current.X) * .24);
        if (!enabled || stress <= 130 || time < nextShed) return null;
        nextShed = time + .13;
        return (new(current.X * .65 + kickX, current.Y * .45 + Math.Max(0, kickY) * .8), Math.Min(.84, .17 + (stress - 130) / 485));
    }

    public void Add(int c, double amount)
    {
        for (var o = -3; o <= 3; o++)
        {
            var i = c + o;
            if (i < 0 || i >= Count || Occ[i]) continue;
            var w = (4 - Math.Abs(o)) / 16.0;
            var next = H[i] + amount * w;
            if (AllowMoundGrowth && next >= Caps[i] * .94)
            {
                // Uncleared ground keeps rising into uneven mounds, up to 2.3 times the usual depth.
                var wave = .72 + .28 * Math.Sin(i * .045);
                var ceiling = MaxH * (1.75 + .55 * wave);
                var edge = Math.Min(i + .5, Count - i - .5) * Cfg.ColW;
                var cap = ceiling * Math.Sqrt(Math.Min(1, edge / (ceiling * 1.8)));
                if (Caps[i] < cap) Caps[i] = Math.Min(cap, Caps[i] + amount * w * .35);
            }
            H[i] = Math.Min(Caps[i], next);
        }
        Dirty = true;
    }

    /// <summary>Lets steep slopes slump. Snow only moves between columns; none is lost.</summary>
    public bool Relax()
    {
        var moved = false;
        for (var i = 0; i < Count - 1; i++)
        {
            if (Occ[i] || Occ[i + 1]) continue;
            var d = H[i] - H[i + 1];
            int high = d > 0 ? i : i + 1, low = d > 0 ? i + 1 : i;
            var transfer = Math.Min((Math.Abs(d) - 1.25) * .32, Caps[low] - H[low]);
            if (transfer <= .015) continue;
            H[high] -= transfer;
            H[low] += transfer;
            moved = true;
        }
        return moved;
    }

    public void Clear()
    {
        Array.Clear(H);
        Dirty = true;
    }

    public void Redraw()
    {
        if (!Dirty) return;
        Dirty = Relax();
        VectorPath profile = new(), crest = new(), flecks = new();
        double Lower(int i) => H[i] * (.48 + .08 * Math.Sin(i * .26));
        for (var c = 0; c < Count; c++)
        {
            if (Occ[c] || H[c] <= .2) continue;
            var first = c;
            while (c + 1 < Count && !Occ[c + 1] && H[c + 1] > .2) c++;
            var last = c;
            Pt start = new(first * Cfg.ColW, 0), end = new(Math.Min(Width, (last + 1) * Cfg.ColW), 0);
            profile.Move(start);
            crest.Move(start);
            for (var i = first; i <= last; i++)
            {
                Pt point = new(LocalX(i), H[i]);
                var mid = i < last ? new((point.X + LocalX(i + 1)) * .5, (point.Y + H[i + 1]) * .5) : end;
                profile.Quad(mid, point);
                crest.Quad(mid, point);
                if (H[i] <= 2.5) continue;
                double seed = i * 37 % 29 / 29.0, d = .35 + seed * .45;
                flecks.AddEllipse(new(point.X + seed - .75, H[i] * (.19 + seed * .58), d, d * .8));
            }
            profile.Close();
            for (var i = last; i >= first; i--)
            {
                Pt point = new(LocalX(i), Lower(i));
                var mid = i > first ? new((point.X + LocalX(i - 1)) * .5, (point.Y + Lower(i - 1)) * .5) : start;
                crest.Quad(mid, point);
            }
            crest.Close();
        }
        shade.Path = body.Path = profile.IsEmpty ? null : profile;
        powder.Path = crest.IsEmpty ? null : crest;
        grain.Path = flecks.IsEmpty ? null : flecks;
    }

    public void Remove() => root.RemoveFromParent();
}
