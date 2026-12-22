using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hearthfall;

/// <summary>The winter cabin that fills the screen when the PC is idle: a night landscape, drifting snow, a sleigh and a clock.</summary>
internal sealed class Cabin : Stage, IDisposable
{
    /// <summary>The size the landscape is designed at. It is scaled to cover the screen.</summary>
    private static readonly Sz landscape = new(1440, 900);

    private sealed class Flake(SpriteNode node, double fall, double drift, double phase, double spin)
    {
        public readonly SpriteNode Node = node;
        public readonly double Fall = fall, Drift = drift, Phase = phase, Spin = spin;
    }

    private readonly List<Flake> flakes = [];
    private readonly List<(SpriteNode Node, double Alpha, double Speed, double Phase)> lamps = [];
    private readonly List<(SpriteNode Node, double X, double Rise, double Phase)> motes = [];
    private readonly Node scenery = new();
    private readonly SpriteNode fire;
    private readonly Texture soft, crystal;
    private double age, last = double.NaN, nextSleigh = 1.6, direction = 1, sparkle;
    private Node? sleigh;

    public Cabin(Sz size) : base(size)
    {
        soft = Texture.Make(64, 64, c => c.Radial(new Gradient(new(0, Ink.White), new(.36, Ink.White.WithAlpha(.44)), new(1, Ink.White.WithAlpha(0))), new Pt(32, 32), 32));
        crystal = Texture.Make(48, 48, c =>
        {
            var ice = Ink.Cal(1, .98, .94, .92);
            c.Translate(24, 24);
            for (var i = 0; i < 6; i++)
            {
                c.Save();
                c.Rotate(i * Math.PI / 3);
                c.Stroke(new VectorPath().Move(0, 0).Line(0, 18), ice, 1.8, Cap.Round);
                c.Stroke(new VectorPath().Move(0, 10).Line(-5.5, 14.5).Move(0, 10).Line(5.5, 14.5), ice, 1.3, Cap.Round);
                c.Restore();
            }
        });

        // Only its scale is used: the landscape is drawn into the backdrop rather than as part of the scene.
        AddChild(scenery);
        scenery.Run(Motion.Forever(Motion.Sequence(Motion.ScaleTo(1.045, 28), Motion.ScaleTo(1, 28))));

        double w = size.Width, h = size.Height;
        fire = Glow(w * .16, h * .18, Ink.Cal(1, .48, .14), .24, w * .65, h * .31, 4);
        (double X, double Y, double Size, double Alpha)[] spots =
        [
            (.622, .326, 46, .20), (.720, .326, 56, .23), (.598, .255, 50, .12), (.742, .262, 55, .14), (.184, .190, 52, .10), (.890, .154, 62, .11),
        ];
        for (var i = 0; i < spots.Length; i++)
        {
            var s = spots[i];
            lamps.Add((Glow(s.Size, s.Size, i % 3 == 0 ? Ink.Cal(1, .90, .56) : Ink.Cal(1, .78, .36), s.Alpha, w * s.X, h * s.Y, 5), s.Alpha, 1.3 + i % 4 * .4, i * 1.1));
        }

        for (var i = 0; i < 24; i++)
        {
            double side = Rng.Range(4.5, 11), alpha = Rng.Range(.16, .40), x = Rng.Range(w * .05, w * .95), y = Rng.Range(h * .08, h * .88);
            var mote = Glow(side, side, i % 2 == 0 ? Ink.Cal(1, .90, .58) : Ink.Cal(1, .76, .38), alpha, x, y, 12);
            motes.Add((mote, x, Rng.Range(6, 15), Rng.Range(0, 6.28)));
        }
        for (var i = 0; i < 64; i++)
        {
            var layer = i % 3;
            var side = layer == 0 ? Rng.Range(2.5, 4.5) : layer == 1 ? Rng.Range(5, 8) : Rng.Range(10, 16);
            var alpha = layer == 0 ? Rng.Range(.18, .36) : layer == 1 ? Rng.Range(.28, .52) : Rng.Range(.10, .20);
            var flake = new SpriteNode(soft, new(side, side)) { Alpha = alpha, Position = new(Rng.Range(0, w), Rng.Range(0, h)), ZPosition = 15 + layer };
            AddChild(flake);
            flakes.Add(new(flake, Rng.Range(16, 44), Rng.Range(8, 20), Rng.Range(0, 6.28), 0));
        }
        for (var i = 0; i < 14; i++)
        {
            var side = Rng.Range(11, 18);
            var flake = new SpriteNode(crystal, new(side, side)) { Alpha = Rng.Range(.24, .46), Position = new(Rng.Range(0, w), Rng.Range(0, h)), ZPosition = 18 };
            AddChild(flake);
            flakes.Add(new(flake, Rng.Range(20, 34), Rng.Range(10, 22), Rng.Range(0, 6.28), Rng.Range(-.8, .8)));
        }
    }

    private SpriteNode Glow(double width, double height, Ink colour, double alpha, double x, double y, double z)
    {
        var glow = new SpriteNode(soft, new(width, height)) { Tint = colour, Additive = true, Alpha = alpha, Position = new(x, y), ZPosition = z };
        AddChild(glow);
        return glow;
    }

    protected override void Update(double time)
    {
        var dt = double.IsNaN(last) ? 0 : Math.Min(time - last, 1 / 20.0);
        last = time;
        age += dt;

        fire.Alpha = .20 + .10 * Math.Sin(age * 6.2) + .05 * Math.Cos(age * 10.4);
        foreach (var (node, alpha, speed, phase) in lamps) node.Alpha = alpha * (.55 + .52 * Math.Sin(age * speed + phase));
        foreach (var (node, x, rise, phase) in motes)
        {
            var y = node.Y + rise * dt;
            node.Position = new(x + Math.Sin(age * .75 + phase) * 18, y > Size.Height * .92 ? Size.Height * .08 : y);
        }
        foreach (var f in flakes)
        {
            double x = f.Node.X + (Math.Sin(age * .75 + f.Phase) * f.Drift + 6) * dt, y = f.Node.Y - f.Fall * dt;
            if (y < -22) { y = Size.Height + 22; x = Rng.Range(0, Size.Width); }
            if (x > Size.Width + 22) x = -22;
            f.Node.Position = new(x, y);
            f.Node.ZRotation += f.Spin * dt;
        }
        if (sleigh is not null) TrailSparks(sleigh, dt);
        else if ((nextSleigh -= dt) <= 0)
        {
            nextSleigh = Rng.Range(15, 22);
            SendSleigh();
        }
    }

    private void TrailSparks(Node from, double dt)
    {
        sparkle += dt;
        if (sparkle < .06) return;
        sparkle = 0;
        double side = Rng.Range(4, 8), x = from.X - (from.XScale > 0 ? 32 : -32) + Rng.Range(-8, 8), y = from.Y + Rng.Range(-6, 8);
        Glow(side, side, Ink.Cal(1, .88, .48), .80, x, y, 13.5).Run(Motion.Sequence(
            Motion.Group(Motion.MoveBy(Rng.Range(-18, 18), Rng.Range(-22, -6), 1.1), Motion.FadeOut(1.1), Motion.ScaleTo(.2, 1.1)), Motion.Remove()));
    }

    private void SendSleigh()
    {
        var heading = direction;
        direction = -direction;
        var root = new Node { ZPosition = 14, XScale = heading * .70, YScale = .70 };
        Ink gold = Ink.Cal(1, .92, .64, .85), dark = Ink.Cal(.18, .13, .08, .68);

        root.AddChild(new ShapeNode(new VectorPath().Move(-50, -5).Line(-6, -5).Quad(4, 2, 4, -5)) { Stroke = gold, LineWidth = 1.8, GlowWidth = 2 });
        root.AddChild(new ShapeNode(new VectorPath().Move(-46, -1).Quad(-40, 15, -48, 10).Line(-22, 10).Quad(-4, 13, -10, 6).Line(-8, -1).Close()) { Fill = dark, Stroke = gold, LineWidth = 1.5 });
        root.AddChild(new ShapeNode(VectorPath.Circle(5.5), gold) { Position = new(-17, 18), GlowWidth = 2 });

        var reins = new VectorPath().Move(-12, 13);
        for (var i = 0; i < 4; i++)
        {
            double x = 22 + i * 26, y = 4 + i % 2 * 4;
            reins.Line(x - 2, y + 4);
            var deer = new Node { Position = new(x, y) };
            var body = ShapeNode.Ellipse(16, 8);
            (body.Fill, body.Stroke, body.LineWidth) = (dark, gold, 1.4);
            deer.AddChild(body);
            deer.AddChild(new ShapeNode(new VectorPath().Move(5, 2).Line(10, 9).Line(14, 8).Move(9, 9).Line(7, 15).Move(-6, -3).Line(-11, -9).Move(5, -3).Line(11, -8))
                { Stroke = gold, LineWidth = 1.4, LineCap = Cap.Round });
            if (i == 3) deer.AddChild(new ShapeNode(VectorPath.Circle(2.5), Ink.Cal(1, .24, .24)) { Position = new(15, 8), GlowWidth = 5 });
            deer.Run(Motion.Forever(Motion.Sequence(Motion.MoveBy(0, 3, .32), Motion.MoveBy(0, -3, .32))));
            root.AddChild(deer);
        }
        root.AddChild(new ShapeNode(reins) { Stroke = Ink.Cal(1, .90, .56, .55), LineWidth = 1 });

        double from = heading > 0 ? -150 : Size.Width + 150, to = heading > 0 ? Size.Width + 150 : -150, height = Size.Height * Rng.Range(.58, .68);
        root.Position = new(from, height);
        AddChild(root);
        sleigh = root;
        root.Run(Motion.Sequence(Motion.Custom(11, (node, elapsed) =>
        {
            var p = elapsed / 11;
            node.Position = new(from + (to - from) * p, height + Math.Sin(p * Math.PI) * 44 + Math.Sin(p * Math.PI * 4) * 5);
        }), Motion.Run(() => sleigh = null), Motion.Remove()));
    }

    // ---- The landscape ----

    /// <summary>Draws the landscape in 1440 × 900 units, y-up.</summary>
    internal static void PaintLandscape(Canvas c)
    {
        static Ink Rgb(int rgb, double alpha = 1) => Ink.Rgb((rgb >> 16 & 255) / 255.0, (rgb >> 8 & 255) / 255.0, (rgb & 255) / 255.0, alpha);

        void Shape(int rgb, params double[] xy)
        {
            var path = new VectorPath().Move(xy[0], xy[1]);
            for (var i = 2; i < xy.Length; i += 2) path.Line(xy[i], xy[i + 1]);
            c.Fill(path.Close(), Rgb(rgb));
        }

        void Block(double x, double y, double width, double height, int rgb) => c.Fill(new Box(x, y, width, height), Rgb(rgb));
        void Light(double x, double y, double radius, int rgb) => c.Radial(Gradient.Evenly(Rgb(rgb, .56), Rgb(rgb, 0)), new Pt(x, y), radius);

        void Pine(double x, double y, double height, int rgb)
        {
            Block(x - height * .026, y, height * .052, height * .35, rgb);
            for (var tier = 0; tier < 3; tier++)
            {
                double low = y + height * (.14 + .225 * tier), half = height * (.25 - .049 * tier);
                Shape(rgb, x - half, low, x, low + height * .41, x + half, low);
            }
        }

        c.Linear(new Gradient(new(0, Rgb(0x55536e)), new(.51, Rgb(0x222b48)), new(1, Rgb(0x111827))), new(0, 0), new(0, 900), true, true);
        Light(288, 665, 112, 0xaabaea);
        c.FillEllipse(new(257, 634, 62, 62), Rgb(0xe7e5ee));
        for (var i = 0; i < 65; i++)
        {
            var bright = i % 9 == 0;
            var size = bright ? 2.7 : 1.25;
            c.FillEllipse(new((97 * i * i + 181 * i + 17) % 1440, 465 + (43 * i * i + 107 * i + 71) % 435, size, size), Rgb(bright ? 0xddddeb : 0x777e9d));
        }

        Shape(0x424761, 0, 258, 0, 442, 166, 539, 337, 436, 489, 560, 663, 420, 869, 524, 1029, 455, 1203, 620, 1440, 470, 1440, 258);
        Shape(0x676d88, 1073, 513, 1203, 620, 1340, 533, 1255, 546, 1202, 570, 1177, 547);
        Shape(0x2b394f, 0, 186, 0, 370, 246, 395, 494, 325, 828, 394, 1126, 365, 1440, 410, 1440, 186);
        Shape(0x4f627a, 0, 0, 0, 210, 260, 254, 465, 222, 655, 232, 993, 295, 1220, 275, 1440, 292, 1440, 0);
        Shape(0x37465e, 0, 0, 0, 157, 182, 181, 412, 106, 677, 124, 1018, 207, 1223, 179, 1440, 199, 1440, 0);
        for (var i = 0; i < 30; i++) Pine(i * 50, 240 + i * 13 % 48, 47 + i * 29 % 66, 0x283749);
        foreach (var (x, y, height) in new[] { (36, 102, 321), (132, 119, 242), (239, 151, 177), (1245, 170, 143), (1346, 103, 285), (1421, 63, 368) }) Pine(x, y, height, 0x162838);

        // The cabin, with warm light on the snow below its windows.
        Light(964, 221, 144, 0xd3864e);
        Block(853, 245, 240, 106, 0x553b3d);
        Block(1019, 343, 29, 87, 0x553d43);
        Block(1014, 421, 39, 10, 0x8991a5);
        for (var row = 0; row < 6; row++) Block(853, 248 + row * 16, 240, 3, 0x795445);
        Shape(0x2f3244, 822, 340, 922, 436, 998, 367, 1061, 367, 1123, 329, 927, 329);
        Shape(0xb4bdcc, 815, 343, 922, 448, 1002, 378, 1067, 378, 1132, 333, 1087, 341, 1057, 363, 992, 362, 921, 424, 835, 338);
        Block(945, 245, 33, 63, 0x342833);
        foreach (var x in new[] { 879, 1015 })
        {
            Light(x + 20, 294, 49, 0xe58a3c);
            Block(x - 4, 270, 48, 47, 0x342833);
            Block(x, 274, 40, 39, 0xefae61);
            Block(x + 18, 274, 4, 39, 0x7b4f41);
            Block(x, 291, 40, 4, 0x7b4f41);
        }
    }

    // ---- The clock ----

    /// <summary>What the clock says. A new value redraws it.</summary>
    internal readonly record struct Words(string Date, string Time, string Christmas, string Music)
    {
        public static Words For(DateTime now, string? song) =>
            new(now.ToString("dddd, MMM d", CultureInfo.CurrentCulture), now.ToString("HH:mm", CultureInfo.InvariantCulture), Countdown(now), song is null ? "" : "  " + song);

        internal static string Countdown(DateTime now)
        {
            if (now is { Month: 12, Day: 24 }) return "Merry Christmas Eve";
            if (now is { Month: 12, Day: 25 }) return "Merry Christmas";
            var days = (new DateTime(now is { Month: 12, Day: > 25 } ? now.Year + 1 : now.Year, 12, 25) - now.Date).Days;
            return $"{days} days until Christmas";
        }
    }

    // The clock's rounded digits. For each: its room, then the lines it is drawn with and the width and height of their pen,
    // in points with y up from the baseline.
    private static readonly Dictionary<char, (double Room, (VectorPath Path, double Wide, double Tall)[] Lines)> digits = new()
    {
        ['0'] = (90.5, [Line("M45.3 91.2 C62.8 91.2 74.8 75.5 74.8 48.65 C74.8 21.8 62.8 6.1 45.3 6.1 C27.8 6.1 16.2 21.8 16.2 48.65 C16.2 75.5 27.8 91.2 45.3 91.2 Z", 20.8, 16.5)]),
        ['1'] = (66.2, [Line("M41.2 8.8 V80", 20.5, 20.5), Line("M12 74.4 L35 90 C38.5 92.3 43.75 91.8 43.75 85.5 V70 M12 74.4 L39 90", 15.4, 15.4)]),
        ['2'] = (83.2, [Line("M16.9 74.4 C20 84.5 30 91.2 42 91.2 C56.5 91.2 66.4 83 66.4 71.2 C66.4 62 62 56 53 47.5 L16.6 10.5", 20, 16.5), Line("M15.2 8.25 H70.3", 16.5, 16.5)]),
        ['3'] = (87, [Line("M18.2 74.4 C21 84 30.5 91.2 43 91.2 C58 91.2 67.6 84 67.6 73.2", 20.5, 16.5), Line("M67.6 73.2 C67.6 60.5 58 52.7 46 52.7", 20.5, 11.5),
            Line("M46 48.7 C61 48.7 71 40.5 71 27.2", 20.5, 11.5), Line("M71 27.2 C71 14.5 60 6.1 43.5 6.1 C29.5 6.1 18.8 12.5 16.2 23.2", 20.5, 16.5), Line("M37 50.5 H46", 15, 15)]),
        ['4'] = (89.3, [Line("M63 8.3 V80", 19.5, 19.5), Line("M78.4 26 H15 C12.4 26 11 29 12.6 32 L48.5 89 C49.4 90.4 50.8 90.8 52 90.8 H57.5 C61.5 90.8 64.75 88 64.75 83.5 V70", 16, 16)]),
        ['5'] = (86.3, [Line("M68.4 89.2 H21.6 L18.8 47.7", 17.2, 16.5), Line("M20 46.2 C27 52.8 36 57 47 57.2", 14, 14.5), Line("M47 57.2 C61.5 57.2 71.7 46.8 71.7 31.5 C71.7 16.5 60.5 6.2 44.5 6.2 C31 6.2 21 12.3 17.7 22.8", 20.5, 15.5)]),
        ['6'] = (88.7, Six(new(1, 0, 0, 1, 0, 0))),
        ['7'] = (78.9, [Line("M11.7 89.2 H65", 16.5, 16.5), Line("M65.4 88 L25.2 7.8", 18.3, 18.3)]),
        ['8'] = (90, [Line("M19.45 71.5 C19.45 83.5 30.3 92 45.2 92 C60.1 92 70.95 83.5 70.95 71.5", 20.5, 15), Line("M19.45 71.5 C19.45 60.5 30.3 52.75 45.2 52.75 C60.1 52.75 70.95 60.5 70.95 71.5", 20.5, 11.5),
            Line("M16.45 28.5 C16.45 40.5 28.3 48.75 45.2 48.75 C62.1 48.75 73.95 40.5 73.95 28.5", 21.5, 11.5), Line("M16.45 28.5 C16.45 15 28.3 6 45.2 6 C62.1 6 73.95 15 73.95 28.5", 21.5, 16)]),
        ['9'] = (89, Six(new(-1, 0, 0, -1, 88.8, 97.3))),
        [':'] = (38.4, [Line("M19.2 72.2 H19.21 M19.2 24 H19.21", 22, 22)]),
    };

    // A nine is a six turned half around.
    private static (VectorPath, double, double)[] Six(Affine turn) =>
    [
        Line("M70.2 77.6 C66.3 86 57.5 91.2 46.5 91.2 C27 91.2 15.5 74.5 15.5 46 C15.5 19.5 26.5 6.2 45.3 6.2 C62.5 6.2 73.4 16.5 73.4 31.5 C73.4 46.5 62.5 57 47 57", 20.5, 16, turn),
        Line("M47 57 C36.5 57 28 50.3 22.5 41.5", 13, 15, turn),
    ];

    private static (VectorPath, double, double) Line(string path, double wide, double tall, Affine? turn = null) => (new VectorPath().Add(VectorPath.Parse(path), turn), wide, tall);

    // Letter spacing that gives the date and countdown the widths they have on the Mac.
    private const double DateGap = -.0143, PillGap = .0186;

    /// <summary>Draws the shaded top of the screen and the clock over it, in y-down points.</summary>
    internal static void PaintClock(Canvas c, Sz size, Words words)
    {
        double middle = size.Width / 2, shade = size.Height * .42;
        c.Save();
        c.Clip(new Box(0, 0, size.Width, shade));
        c.Linear(new Gradient(new(0, Ink.Cal(.02, .02, .03, .46)), new(.55, Ink.Cal(.02, .02, .03, .14)), new(1, Ink.Cal(.02, .02, .03, 0))), new(0, 0), new(0, shade));
        c.Restore();

        var shadow = new Shade(Ink.Black.WithAlpha(.48), 0, 5, 24);
        Rounded(words.Date, middle - Lettering.Width(words.Date, Face.Semibold, 25, DateGap) / 2, 96, Face.Semibold, 25, DateGap, .114, .086, Ink.CalGray(.99, .94), shadow);

        double width = 0;
        var time = new List<(VectorPath, double, double)>();
        for (var i = 0; i < words.Time.Length; i++)
        {
            foreach (var (path, wide, tall) in digits[words.Time[i]].Lines) time.Add((new VectorPath().Add(path, new(1, 0, 0, -1, width, 230)), wide, tall));
            // All digits stand a little closer than their own room, and a few pairs closer still.
            width += digits[words.Time[i]].Room - 4 - (i + 1 < words.Time.Length ? words.Time.Substring(i, 2) switch { "07" => 2.4, "24" => 1.7, "47" or "7:" => 1.4, _ => 0 } : 0);
        }
        c.Save();
        c.Translate(middle - width / 2, 0);
        c.Pen(time.ToArray(), Ink.CalGray(.99, .96), false, shadow);
        c.Restore();

        const double small = 13.5, tree = 19.66 + 3.6;
        var label = tree + Lettering.Width(words.Christmas, Face.Medium, small, PillGap);
        var pill = new Box(middle - Math.Ceiling(label + 4) / 2 - 16, 267, Math.Ceiling(label + 4) + 32, 28);
        c.FillRounded(pill, 14, Ink.Cal(.08, .06, .05, .48));
        c.Stroke(VectorPath.Rounded(pill.Inset(.5, .5), 13.5), Ink.Cal(1, .86, .54, .38), 1);
        Icons.Draw(c, Icon.Tree, middle - label / 2, 286, small);
        Rounded(words.Christmas, middle - label / 2 + tree, 286, Face.Medium, small, PillGap, .095, .08, Ink.Cal(1, .93, .74, .96), null);

        if (words.Music.Length > 0)
        {
            var song = Lettering.Fit(words.Music, Face.Medium, small, size.Width - 80);
            double notes = Symbols.Advance(Symbol.Notes) * small, left = middle - (notes + Lettering.Width(song, Face.Medium, small)) / 2;
            Symbols.DrawInText(c, Symbol.Notes, left, 316, small, Ink.Cal(.88, .96, 1, .90));
            c.Text(song, left + notes, 316, Face.Medium, small, Ink.Cal(.88, .96, 1, .90), shadow: shadow);
        }
        const string hint = "Move the mouse or click to return · Hearthfall";
        c.Text(hint, middle - Lettering.Width(hint, Face.Regular, 12) / 2, size.Height - 27, Face.Regular, 12, Ink.CalGray(1, .46));

        void Rounded(string text, double x, double baseline, Face face, double size, double gap, double wide, double tall, Ink colour, Shade? shade)
        {
            if (!Lettering.Covers(text, Face.Thin) || !Lettering.Covers(text, face)) { c.Text(text, x, baseline, face, size, colour, gap, shadow: shade); return; }
            var letters = Lettering.Rounded(text, face, size, gap, wide, tall);
            c.Pen([(new VectorPath().Add(letters, Affine.Translation(x, baseline)), wide * size, tall * size)], colour, true, shade);
        }
    }

    // ---- Drawing ----

    private readonly Renderer renderer = new();
    private Texture? art;
    private Surface? ground, clock;
    private Words shown;
    private double drawnScale;
    private int frame;

    /// <summary>Draws a frame. The surface covers the whole screen.</summary>
    public void Render(Surface to, double scale, Words words)
    {
        double cover = Math.Max(Size.Width, Size.Height * landscape.Width / landscape.Height) * scale;
        if (ground is null || ground.Width != to.Width || ground.Height != to.Height || drawnScale != scale)
        {
            Dispose();
            (ground, clock, drawnScale, shown) = (new(to.Width, to.Height), new(to.Width, to.Height), scale, default);
            art = Texture.Make(landscape.Width, landscape.Height, PaintLandscape, cover / landscape.Width);
            PaintGround(0, 1);
            renderer.Refresh(0, to.Height);
        }
        // The landscape grows by a few pixels a second at most, so redrawing a quarter of its rows per frame looks smooth.
        else PaintGround(frame % 4, 4);
        frame++;
        if (words != shown)
        {
            shown = words;
            clock!.Clear();
            PaintClock(new Canvas(clock, Affine.Scaling(scale, scale)), Size, words);
            renderer.Refresh(0, to.Height);
        }
        renderer.Render(this, to, scale, 0, ground, clock);

        void PaintGround(int first, int step)
        {
            const int strip = 32;
            double wide = cover * scenery.XScale, tall = wide * landscape.Height / landscape.Width;
            var place = new Affine(wide, 0, 0, tall, (to.Width - wide) / 2, (to.Height - tall) / 2);
            var strips = (to.Height + strip - 1) / strip;
            System.Threading.Tasks.Parallel.For(0, (strips - first + step - 1) / step, i =>
            {
                var top = (first + i * step) * strip;
                ground.Draw(art!, place, Ink.White, 1, false, top, Math.Min(to.Height, top + strip));
            });
            for (var i = first; i < strips; i += step) renderer.Refresh(i * strip, Math.Min(to.Height, (i + 1) * strip));
        }
    }

    public void Dispose()
    {
        ground?.Dispose();
        clock?.Dispose();
        (ground, clock, art) = (null, null, null);
    }
}
