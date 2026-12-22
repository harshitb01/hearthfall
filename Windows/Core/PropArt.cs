using System;

namespace Hearthfall;

/// <summary>The scene's hand-drawn props, built from the same shapes and measurements as the Mac app.</summary>
internal static class PropArt
{
    internal static VectorPath Oval(double width, double height) => VectorPath.Ellipse(Box.Centered(width, height));
    internal static VectorPath Dot(double radius) => VectorPath.Circle(radius);
    internal static VectorPath Bar(double width, double height, double corner = 0) => VectorPath.Rounded(Box.Centered(width, height), corner);

    internal static VectorPath Star(double cx, double cy, double outer, double inner)
    {
        var path = new VectorPath();
        for (var i = 0; i < 10; i++)
        {
            var angle = i * Math.PI / 5 - Math.PI / 2;
            var r = i % 2 == 0 ? outer : inner;
            Pt p = new(cx + Math.Cos(angle) * r, cy - Math.Sin(angle) * r);
            if (i == 0) path.Move(p); else path.Line(p);
        }
        return path.Close();
    }

    internal static ShapeNode Add(Node to, VectorPath path, Ink fill, double x = 0, double y = 0, double z = 0, double turn = 0)
    {
        var shape = new ShapeNode(path, fill) { Position = new(x, y), ZPosition = z, ZRotation = turn };
        to.AddChild(shape);
        return shape;
    }

    internal static ShapeNode AddLine(Node to, VectorPath path, Ink colour, double width, double z = 0, Cap cap = Cap.Round)
    {
        var line = new ShapeNode(path) { Stroke = colour, LineWidth = width, LineCap = cap, ZPosition = z };
        to.AddChild(line);
        return line;
    }

    private static Node AddGroup(Node to, double x, double y, double z)
    {
        var group = new Node { Position = new(x, y), ZPosition = z };
        to.AddChild(group);
        return group;
    }

    private static Motion Sway(double from, double to, double seconds) =>
        Motion.Forever(Motion.Sequence(Motion.RotateTo(from, seconds), Motion.RotateTo(to, seconds)));

    // ---- Christmas tree ----

    public static Node ChristmasTree(double scale, double phase, Texture glow)
    {
        var root = new Node();
        root.SetScale(scale);
        var gold = Ink.Rgb(.98, .80, .28);
        Add(root, Bar(11, 14, 2), Ink.Rgb(.44, .25, .13), 0, 7, .2);
        foreach (var (x, y, size, box) in new[] { (-15.0, 5.0, 11.0, Ink.Rgb(.86, .20, .24)), (14, 4.5, 10, Ink.Rgb(.14, .50, .28)) })
        {
            Add(root, Bar(size, size * .86, 1.5), box, x, y, 2.2);
            Add(root, Bar(2.2, size * .86), gold, x, y, 2.3);
        }

        // Three fluffy tiers, each with a dusting of snow along its lower edge.
        (double Bottom, double Top, double Half, Ink Colour)[] tiers =
            [(11, 38, 28, Ink.Rgb(.08, .36, .20)), (28, 56, 22, Ink.Rgb(.10, .44, .25)), (46, 72, 15, Ink.Rgb(.13, .52, .29))];
        for (var i = 0; i < tiers.Length; i++)
        {
            var (bottom, top, half, colour) = tiers[i];
            var middle = (bottom + top) * .5 - 2;
            var tier = Add(root, new VectorPath().Move(0, top)
                .Quad(half, bottom, half * .52, middle).Quad(0, bottom + 3.5, half * .45, bottom - 2)
                .Quad(-half, bottom, -half * .45, bottom - 2).Quad(0, top, -half * .52, middle).Close(), colour, z: i * .2 + .5);
            tier.Stroke = Ink.Rgb(.05, .22, .12, .55);
            tier.LineWidth = 1;
            AddLine(root, new VectorPath()
                .Move(-half * .82, bottom + 2.2).Quad(-half * .18, bottom + 6, -half * .45, bottom + 1.5)
                .Move(half * .20, bottom + 5.8).Quad(half * .80, bottom + 2, half * .50, bottom + 1.2), Ink.Gray(.96, .78), 2, i * .2 + .65);
        }

        var star = Add(root, Star(0, 76, 7.2, 3.2), Ink.Rgb(1, .84, .22), z: 2.5);
        star.Stroke = Ink.Rgb(1, .95, .65, .9);
        star.LineWidth = .8;
        star.Run(Motion.Sequence(Motion.Wait(phase), Motion.Forever(Motion.Sequence(Motion.ScaleTo(1.14, .9), Motion.ScaleTo(.94, .9)))));

        (double X, double Y, Ink Colour)[] bulbs =
        [
            (-12, 20, Ink.SystemRed), (6, 23, Ink.Rgb(1, .84, .24)), (16, 17, Ink.Rgb(1, .62, .20)),
            (-8, 37, Ink.Rgb(1, .84, .24)), (9, 41, Ink.SystemRed), (0, 56, Ink.Rgb(1, .92, .66)),
        ];
        for (var i = 0; i < bulbs.Length; i++)
        {
            var (x, y, colour) = bulbs[i];
            Add(root, Dot(2.3), colour, x, y, 2.4);
            var light = new SpriteNode(glow, new(11, 11)) { Tint = colour, Alpha = .72, Additive = true, Position = new(x, y), ZPosition = 2.35 };
            root.AddChild(light);
            var beat = .55 + i % 3 * .18;
            light.Run(Motion.Sequence(Motion.Wait(phase + i * .22), Motion.Forever(Motion.Sequence(Motion.FadeTo(.25, beat), Motion.FadeTo(.95, beat)))));
        }
        return root;
    }

    // ---- Snowplow ----

    /// <summary>Faces right. Styles: construction yellow, Christmas red, gingerbread, ice sleigh.</summary>
    public static (Node Plow, ShapeNode Wave) Snowplow(int style)
    {
        var n = new Node();
        var (body, trim, accent, beacon, glass, blade, edge) = style switch
        {
            1 => (Ink.Cal(.86, .16, .20), Ink.Cal(.96, .78, .24), Ink.Cal(.14, .54, .30), Ink.Cal(1, .86, .28), Ink.Cal(.72, .90, 1), Ink.Cal(.94, .80, .36), Ink.Cal(.72, .52, .14)),
            2 => (Ink.Cal(.74, .44, .22), Ink.Cal(.99, .97, .94), Ink.Cal(.90, .22, .28), Ink.Cal(1, .46, .62), Ink.Cal(.76, .92, .98), Ink.Cal(.98, .95, .92), Ink.Cal(.88, .22, .28)),
            3 => (Ink.Cal(.32, .72, .96), Ink.Cal(.86, .96, 1), Ink.Cal(.20, .48, .80), Ink.Cal(.68, .94, 1), Ink.Cal(.90, .98, 1), Ink.Cal(.82, .94, 1), Ink.Cal(.42, .72, .92)),
            _ => (Ink.Cal(.98, .76, .14), Ink.Cal(.85, .60, .08), Ink.Cal(.16, .18, .22), Ink.Cal(1, .45, .08), Ink.Cal(.66, .84, .98), Ink.Cal(.76, .80, .86), Ink.Cal(.52, .56, .62)),
        };
        Ink charcoal = Ink.Cal(.16, .18, .22), tire = Ink.Cal(.12, .13, .15), hub = Ink.Cal(.62, .66, .72);

        // Load in the truck bed: gifts on the Christmas truck, a mound of snow on the others.
        if (style == 1)
        {
            Add(n, Bar(11, 10, 1.5), Ink.Cal(.14, .60, .34), -24, 27, 1);
            Add(n, Bar(2.5, 10), trim, -24, 27, 1.5);
            Add(n, Bar(12, 12, 1.5), trim, -11, 28, 1);
            Add(n, Bar(2.5, 12), body, -11, 28, 1.5);
        }
        else Add(n, new VectorPath().Move(-32, 24).Quad(-4, 24, -18, 31).Close(), Ink.CalGray(.98), z: 1);

        Add(n, Bar(32, 16, 3.5), body, -18, 16, 2);
        switch (style)
        {
            case 1:
                Add(n, Bar(32, 3, 1.2), trim, -18, 16, 3);
                var wreath = AddLine(n, Dot(4.5), accent, 2.4, 3.5, Cap.Butt);
                wreath.Position = new(-18, 16);
                Add(n, Dot(1.3), body, -18, 20, 4);
                break;
            case 2:
                foreach (var x in new[] { -27, -19, -11 }) Add(n, Bar(3.5, 9, 1), accent, x, 13, 3, -.38);
                Add(n, Bar(32, 3, 1.5), trim, -18, 23, 3);
                foreach (var x in new[] { -26, -18, -10 }) Add(n, Dot(1.8), x == -18 ? Ink.SystemGreen : accent, x, 20, 3.5);
                break;
            case 3:
                Add(n, Bar(32, 3.5, 1.5), trim, -18, 16, 3);
                foreach (var x in new[] { -25, -18, -11 }) Add(n, Dot(1.6), Ink.White, x, 16, 3.5);
                break;
            default:
                foreach (var x in new[] { -27, -19, -11 }) Add(n, Bar(3.5, 9, 1), accent, x, 13, 3, -.38);
                break;
        }

        // Cab
        Add(n, Bar(24, 22, 4.5), body, 11, 19, 2);
        Add(n, Bar(23, 3.5, 1.7), trim, 11, 29.2, 3);
        Add(n, Bar(12, 10, 2), glass, 15, 22, 3);

        // Roof beacon
        var flash = Add(n, Dot(6.5), beacon.WithAlpha(.38), 12, 33.5, 4);
        Add(n, Bar(5.5, 4.2, 1.5), beacon, 12, 32.5, 5);
        flash.Run(Motion.Forever(Motion.Sequence(Motion.FadeTo(.95, .26), Motion.FadeTo(.16, .26))));

        if (style == 3)
        {
            AddLine(n, new VectorPath().Move(-35, 2).Line(24, 2).Quad(31, 8, 30, 2), trim, 3.2, 4);
            foreach (var x in new[] { -20, 14 }) Add(n, Bar(3, 6, 1), trim, x, 5, 3);
        }
        else
        {
            Add(n, Bar(60, 5, 2), charcoal, -4, 7, 3);
            foreach (var x in new[] { -20, 14 })
            {
                var wheel = AddGroup(n, x, 5.5, 4);
                Add(wheel, Dot(5.5), tire);
                Add(wheel, Dot(2.3), hub, z: 1);
                Add(wheel, Bar(3.5, 1), tire, z: 2);
                wheel.Run(Motion.Forever(Motion.RotateBy(-Math.PI * 2, .45 / Math.Max(.5, Cfg.PlowSpeedScale))));
            }
        }

        // Arm and curved blade
        Add(n, Bar(14, 3.5, 1.5), edge, 28, 6, 2);
        var shovel = Add(n, new VectorPath().Move(32, 18).Quad(39, .5, 34, 7).Line(35, .5).Quad(29, 17, 31, 7).Close(), blade, z: 4);
        shovel.Stroke = edge;
        shovel.LineWidth = .8;

        // The snow pushed ahead of the blade. Its path changes as the plow drives.
        var wave = new ShapeNode { Fill = Ink.CalGray(.99, .97), Stroke = Ink.Cal(.78, .85, .96, .7), LineWidth = .6, ZPosition = 5 };
        n.AddChild(wave);
        n.Run(Motion.Forever(Motion.Sequence(Motion.MoveBy(0, .8, .09), Motion.MoveBy(0, -.8, .09))));
        return (n, wave);
    }

    // ---- Reindeer and Santa ----

    /// <summary>Faces right.</summary>
    public static Node Sleigh(bool withSanta)
    {
        var n = new Node();
        var rig = AddGroup(n, 0, 0, 0);
        Ink brown = Ink.Rgb(.48, .27, .13), darkBrown = Ink.Rgb(.34, .18, .09), midBrown = Ink.Rgb(.41, .22, .11), antler = Ink.Rgb(.24, .12, .06);
        Ink belly = Ink.Rgb(.76, .56, .35), cream = Ink.Rgb(.90, .76, .56), red = Ink.Rgb(.88, .12, .14), deepRed = Ink.Rgb(.66, .08, .10);
        Ink gold = Ink.Rgb(.96, .74, .22), green = Ink.Rgb(.12, .48, .25), sack = Ink.Rgb(.56, .36, .18);

        Node Deer(Ink colour, bool lead, double phase)
        {
            var deer = new Node();
            Add(deer, new VectorPath().Move(-31, 5).Line(-47, 13).Line(-42, -2).Close(), cream, z: -1);
            Add(deer, Oval(67, 34), colour, -2);
            Add(deer, Oval(43, 14), belly, 1, -6, 1);
            Add(deer, Bar(11, 22, 4), red, 25, 4, 1.5, -.35);
            Add(deer, Dot(3.4), gold, 31, -5, 2);
            Add(deer, Oval(27, 31), colour, 35, 11, 1);
            Add(deer, Oval(25, 14), cream, 50, 5, 2);
            Add(deer, Oval(9, 14), cream, 28, 24, 1);
            Add(deer, Dot(2.1), antler, 42, 15, 3);
            foreach (var x in new[] { 29, 41 })
            {
                var horns = AddGroup(deer, x, 23, -1);
                Add(horns, Bar(3, 24, 1.5), antler, 0, 10, 0, .12);
                Add(horns, Bar(2.5, 13, 1.2), antler, -5, 9, 0, -.85);
                Add(horns, Bar(2.5, 13, 1.2), antler, 5, 15, 0, .8);
                Add(horns, Bar(2.5, 13, 1.2), antler, -5, 21, 0, -.75);
            }
            if (lead)
            {
                Add(deer, Dot(8), red.WithAlpha(.28), 63, 6, 2);
                Add(deer, Dot(4.4), red, 63, 6, 3);
            }
            else Add(deer, Dot(2.8), darkBrown, 62, 6, 3);
            int[] legs = [-24, -9, 9, 24];
            for (var i = 0; i < 4; i++)
            {
                var leg = AddGroup(deer, legs[i], -10, -1);
                Add(leg, Bar(5, 26, 2), colour, 0, -11);
                var stride = i % 2 == 0 ? .72 : -.72;
                leg.Run(Motion.Sequence(Motion.Wait(phase + i * .025), Sway(stride, -stride, .17)));
            }
            return deer;
        }

        (double X, double Y, double Scale, Ink Colour, bool Lead, double Phase, double Z)[] team = withSanta
            ? [(12, -2, .82, darkBrown, false, .10, .8), (34, 9, .78, midBrown, false, .04, 1), (84, 4, .76, darkBrown, false, .12, 1.4), (128, 15, .74, brown, true, 0, 1.8)]
            : [(15, 0, .82, darkBrown, false, .08, 1), (78, 13, .72, brown, true, 0, 2)];
        var reins = new VectorPath();
        foreach (var d in team) reins.Move(-46, 12).Quad(d.X + 28 * d.Scale, d.Y + 8 * d.Scale, (d.X - 46) * .5, d.Y - 6);
        AddLine(rig, reins, gold, 1.6, .5);
        foreach (var d in team)
        {
            var deer = Deer(d.Colour, d.Lead, d.Phase);
            deer.Position = new(d.X, d.Y);
            deer.SetScale(d.Scale);
            deer.ZPosition = d.Z;
            rig.AddChild(deer);
        }

        // Red and gold sleigh
        Add(rig, new VectorPath().Move(-130, 12).Quad(-44, 10, -88, 4).Quad(-34, -19, -36, -8).Line(-116, -19).Quad(-130, 12, -129, -4).Close(), red, z: 3);
        Add(rig, Bar(86, 5.5, 2.8), gold, -86, 9, 4);
        Add(rig, Bar(11, 56, 5.5), deepRed, -124, 22, 3, -.14);
        AddLine(rig, new VectorPath().Move(-132, -31).Cubic(-42, -31, -112, -38, -64, -38).Quad(-24, -14, -22, -32), gold, 5, 2);
        foreach (var x in new[] { -108, -52 }) Add(rig, Bar(4, 18, 2), gold, x, -23, 2);

        void Gift(double x, double y, double w, double h, Ink colour, Ink ribbon)
        {
            var gift = AddGroup(rig, x, y, 2.4);
            Add(gift, Bar(w, h, 2), colour);
            Add(gift, Bar(4, h), ribbon, z: 1);
            Add(gift, Bar(w, 4), ribbon, z: 1);
        }

        if (withSanta)
        {
            Add(rig, Oval(34, 34), sack, -102, 18, 2.2);
            Gift(-108, 31, 15, 14, green, gold);
            Gift(-94, 29, 14, 16, cream, red);
            var santa = AddGroup(rig, -66, 20, 3.5);
            // Coat with white fur trim, belt and gold buckle
            Add(santa, Oval(32, 30), red, -1, -2);
            Add(santa, Bar(5.5, 24, 2.5), Ink.White, 4, -2, .6);
            Add(santa, Oval(24, 8), Ink.White, 0, 10, .8);
            Add(santa, Bar(28, 5.5, 2), Ink.Gray(.10), -1, -6, 1);
            Add(santa, Bar(7.5, 6.5, 1.2), gold, 4, -6, 1.2);
            // Face, beard and moustache
            Add(santa, Dot(10.5), Ink.Rgb(.99, .82, .72), 1, 16, 1.2);
            Add(santa, Dot(2.6), red.WithAlpha(.45), 2.5, 14, 1.6);
            Add(santa, Dot(2.6), red.WithAlpha(.45), 8.5, 14, 1.6);
            Add(santa, Oval(22, 18), Ink.White, 3, 7, 2);
            Add(santa, Oval(14, 11), Ink.White, 5, 2, 2.1);
            Add(santa, Oval(13, 5), Ink.White, 6, 12, 2.5);
            Add(santa, Oval(4.5, 2), Ink.White, 2, 21, 2.5);
            Add(santa, Oval(4.5, 2), Ink.White, 7.5, 21, 2.5);
            Add(santa, Dot(1.4), Ink.Gray(.14), 2.8, 18.5, 2.5);
            Add(santa, Dot(1.4), Ink.Gray(.14), 7.5, 18.5, 2.5);
            Add(santa, Dot(2.4), red, 7.8, 15.2, 2.8);
            // Drooping hat
            Add(santa, new VectorPath().Move(-9, 21).Line(11, 21).Quad(-16, 31, -2, 38).Close(), red, z: 3);
            Add(santa, Bar(22, 6, 3), Ink.White, 1, 21, 3.3);
            Add(santa, Dot(4), Ink.White, -16, 31, 3.4);
            // One hand on the reins, the other waving
            var reinArm = AddGroup(santa, 8, 4, 3.5);
            Add(reinArm, Bar(17, 6.5, 3), red, 7);
            Add(reinArm, Dot(3.8), Ink.White, 16, 0, 1);
            var waveArm = AddGroup(santa, -4, 8, 3.6);
            Add(waveArm, Bar(15, 6, 3), red, -6, 6);
            Add(waveArm, Dot(3.5), Ink.White, -13, 11, 1);
            waveArm.Run(Sway(.25, -.18, .42));
            // Soft glow, shading and a highlight along the sleigh
            Add(rig, Oval(240, 92), Ink.Cal(1, .84, .38, .14), -10, 8, -2);
            Add(rig, Oval(78, 18), Ink.CalGray(0, .28), -86, -12, 3.1);
            Add(rig, Bar(68, 2.5, 1.2), Ink.Cal(1, .94, .72, .85), -84, 10.5, 4.2);
        }
        else
        {
            Gift(-94, 18, 24, 25, green, cream);
            Gift(-68, 16, 27, 21, cream, red);
        }
        rig.SetScale(withSanta ? .76 : .62);
        rig.Run(Motion.Forever(Motion.Sequence(
            Motion.Group(Motion.MoveBy(0, 5, .45), Motion.RotateTo(.04, .45)),
            Motion.Group(Motion.MoveBy(0, -5, .45), Motion.RotateTo(-.04, .45)))));
        return n;
    }

    // ---- Gifts ----

    /// <summary>Returns the box and half its height.</summary>
    public static (Node Box, double HalfHeight) GiftBox(int style)
    {
        var g = new Node();
        var (w, h) = (style % 4) switch { 0 => (18.0, 16.0), 1 => (21, 15), 2 => (16, 19), _ => (20, 18) };
        var (box, lid, ribbon, dots) = (style % 4) switch
        {
            0 => (Ink.Rgb(.86, .14, .18), Ink.Rgb(.94, .22, .24), Ink.Rgb(.98, .80, .24), Ink.White),
            1 => (Ink.Rgb(.11, .50, .28), Ink.Rgb(.16, .58, .34), Ink.Rgb(.90, .18, .22), Ink.Rgb(.98, .86, .40)),
            2 => (Ink.Rgb(.96, .76, .28), Ink.Rgb(1, .84, .38), Ink.Rgb(.84, .12, .18), Ink.White),
            _ => (Ink.Rgb(.96, .95, .92), Ink.Rgb(.90, .16, .22), Ink.Rgb(.14, .56, .32), Ink.Rgb(.90, .16, .22)),
        };
        foreach (var shape in new[] { Add(g, Bar(w, h, 2.5), box), Add(g, Bar(w + 2.4, 4.5, 1.5), lid, 0, h * .5 - 1.8, .5) })
        {
            shape.Stroke = Ink.Gray(0, .16);
            shape.LineWidth = .6;
        }
        foreach (var x in new[] { -w * .26, w * .26 }) Add(g, Dot(1.4), dots.WithAlpha(.75), x, -h * .14, .6);
        Add(g, Bar(3.6, h + 2.4), ribbon, z: 1);
        Add(g, Bar(w + 1.8, 3.2), ribbon, 0, -1, 1);
        var top = h * .5 + 1.4;
        foreach (var side in new[] { -1, 1 })
        {
            var loop = Add(g, Oval(6.5, 4.2), ribbon, side * 3.5, top + 1.2, 1.4, side * -.35);
            loop.Stroke = Ink.Gray(1, .35);
            loop.LineWidth = .5;
        }
        Add(g, Dot(2), ribbon, 0, top + .4, 1.6);
        return (g, h * .5);
    }

    /// <summary>What pops out of an opened gift: a teddy, candy cane, star or bell.</summary>
    public static Node Prize(int kind)
    {
        var node = new Node();
        Add(node, Dot(12), Ink.Cal(1, .88, .42, .34), z: -1);
        Ink red = Ink.Cal(.90, .16, .22), gold = Ink.Cal(.98, .80, .24), brown = Ink.Cal(.62, .38, .20);
        switch (kind % 4)
        {
            case 0:
                Add(node, Dot(5.8), brown, 0, 1);
                Add(node, Dot(2.3), brown, -4.6, 6.2);
                Add(node, Dot(2.3), brown, 4.6, 6.2);
                Add(node, Oval(5.4, 4.2), Ink.Cal(.94, .82, .66), 0, -.4, 1);
                Add(node, Dot(1), Ink.Gray(.12), -2, 2.4, 1.2);
                Add(node, Dot(1), Ink.Gray(.12), 2, 2.4, 1.2);
                Add(node, Oval(7, 3.2), red, 0, -5.2, 1.4);
                break;
            case 1:
                AddLine(node, new VectorPath().Move(-1, -7).Line(-1, 4).Arc(2.2, 4, 3.2, Math.PI, 0, true), Ink.White, 3.4);
                foreach (var y in new[] { -4, 0, 4 }) Add(node, Bar(3.6, 1.8, .6), red, -1, y, 1);
                break;
            case 2:
                Add(node, Star(0, 0, 8.2, 3.6), gold, z: 1);
                break;
            default:
                Add(node, new VectorPath().Move(-6, -4).Quad(0, 6, -5, 5).Quad(6, -4, 5, 5).Close(), gold, z: 1);
                Add(node, Dot(2), red, 0, -5.2, .8);
                Add(node, Oval(7, 3), red, 0, 6.2, 1.2);
                break;
        }
        return node;
    }

    // ---- Friends ----

    /// <summary>One of the six friends, facing right. The body bounces and leans; the paw waves.</summary>
    public static (Node Root, Node Body, Node Paw) Buddy(BuddyKind kind)
    {
        Node root = new(), body = new(), paw = new();
        var scaler = AddGroup(root, 0, 0, 0);
        scaler.SetScale(1.24);
        scaler.AddChild(body);
        Ink red = Ink.Cal(.88, .16, .22), green = Ink.Cal(.16, .62, .34), gold = Ink.Cal(.98, .80, .26), dark = Ink.CalGray(.12), cheek = Ink.Cal(1, .62, .70, .74);

        void Paw(double x, double y)
        {
            paw.Position = new(x, y);
            paw.ZPosition = 3;
            body.AddChild(paw);
        }

        switch (kind)
        {
            case BuddyKind.Puppy:
            {
                Ink fur = Ink.CalGray(.98), shade = Ink.Cal(.89, .92, .97);
                var tail = AddGroup(body, -11, 12, -.5);
                Add(tail, Oval(9, 12), shade, -2, 5, 0, .45);
                tail.Run(Sway(.28, -.22, .18));
                Add(body, Oval(8, 5), shade, -6, 3);
                Add(body, Oval(8, 5), fur, 6, 3, 2);
                Add(body, Oval(22, 17), fur, -1, 10, 1);
                Add(paw, Oval(8, 5.5), fur, 3, -2);
                Paw(7, 11);
                Add(body, Bar(17, 5, 2.5), red, 2, 17, 3.5);
                Add(body, Bar(4.5, 9, 2), green, -4, 13, 3.6, .22);
                var head = AddGroup(body, 3, 24, 4);
                foreach (var side in new[] { -1, 1 }) Add(head, Oval(7.5, 11), Ink.Cal(.93, .81, .68), side * 10.5, 0, -.2, side * -.24);
                Add(head, Oval(22, 19), fur);
                Add(head, Dot(2.4), cheek, -3.5, -2.2, 1);
                Add(head, Dot(2.4), cheek, 8.5, -2.2, 1);
                Add(head, Dot(1.5), dark, .2, 1.5, 1.5);
                Add(head, Dot(1.5), dark, 6.8, 1.5, 1.5);
                Add(head, Oval(3.4, 2.4), dark, 4, -.6, 1.5);
                Add(head, new VectorPath().Move(-7, 8).Quad(-9, 20, -3, 19).Quad(7, 8, 3, 16).Close(), red, z: 2);
                Add(head, Bar(17, 4.5, 2.2), fur, 0, 8, 2.5);
                Add(head, Dot(3.2), fur, -9.5, 20, 2.6);
                break;
            }
            case BuddyKind.Penguin:
            {
                Ink navy = Ink.Cal(.14, .21, .36), white = Ink.CalGray(.99), orange = Ink.Cal(.98, .58, .14);
                Add(body, Oval(8, 4), orange, -4, 2);
                Add(body, Oval(8, 4), orange, 6, 2, 2);
                Add(body, Oval(24, 26), navy, 0, 15, 1);
                Add(body, Oval(16, 18), white, 2, 13, 1.5);
                Add(paw, Oval(7, 13), navy, 5, -2, 0, -.35);
                Paw(5, 15);
                paw.Run(Sway(.22, -.14, .28));
                Add(body, Bar(19, 4.5, 2.2), red, 1, 22, 3.4);
                Add(body, Bar(4.5, 8, 1.8), gold, -4, 17, 3.5);
                var head = AddGroup(body, 1, 29, 4);
                Add(head, Oval(20, 18), navy);
                Add(head, Oval(15, 12), white, 2.5, -1.5, .5);
                Add(head, Dot(2.1), cheek, -1.5, -2.5, 1);
                Add(head, Dot(2.1), cheek, 7.5, -2.5, 1);
                Add(head, Dot(1.4), dark, .5, 1, 1.5);
                Add(head, Dot(1.4), dark, 6.5, 1, 1.5);
                Add(head, new VectorPath().Move(5, -.8).Line(11.5, -2.2).Line(5, -3.8).Close(), orange, z: 2);
                Add(head, Dot(4.2), red, -9, 1, 2.2);
                break;
            }
            case BuddyKind.Reindeer:
            {
                Ink caramel = Ink.Cal(.58, .34, .18), cream = Ink.Cal(.93, .82, .66), antler = Ink.Cal(.92, .78, .42);
                Add(body, Dot(4.2), cream, -11, 13, -.2);
                Add(body, Oval(6, 6.5), dark, -6, 3);
                Add(body, Oval(6, 6.5), dark, 6, 3, 2);
                Add(body, Oval(23, 17), caramel, -1, 11, 1);
                Add(body, Oval(13, 9), cream, 1, 9, 1.3);
                Add(paw, Oval(6.5, 5.5), caramel, 3, -2);
                Paw(7, 10);
                Add(body, Bar(15, 4, 2), green, 2, 18, 3.4);
                Add(body, Dot(3), gold, 7, 15.5, 3.6);
                var head = AddGroup(body, 3, 25, 4);
                foreach (var side in new[] { -1, 1 })
                {
                    Add(head, Bar(2.8, 12, 1.4), antler, side * 5, 12, -.2, side * -.25);
                    Add(head, Bar(2.2, 6, 1.1), antler, side * 7.5, 14, -.2, side * -.8);
                }
                Add(head, Oval(20, 18), caramel);
                Add(head, Oval(12, 9), cream, 5, -3, .8);
                Add(head, Dot(1.5), dark, .5, 2, 1.5);
                Add(head, Dot(1.5), dark, 6.8, 2, 1.5);
                Add(head, Dot(3), red, 9.5, -1.2, 2.2);
                break;
            }
            case BuddyKind.Gingerbread:
            {
                Ink cookie = Ink.Cal(.72, .43, .21), icing = Ink.CalGray(.99);
                Add(body, Oval(8, 7), cookie, -5, 4);
                Add(body, Oval(8, 7), cookie, 5, 4, 2);
                Add(body, Oval(21, 19), cookie, 0, 12, 1);
                Add(body, Dot(2.2), red, 2, 14, 2.2);
                Add(body, Dot(2.2), green, 2, 8.5, 2.2);
                Add(body, Oval(10, 5), green, 2, 19, 3.3);
                Add(body, Dot(2), red, 2, 19, 3.4);
                Add(paw, Oval(8, 5.5), cookie, 3);
                Add(paw, Bar(2.2, 5, 1), icing, 4.5, 0, 1);
                Paw(8, 13);
                var head = AddGroup(body, 1, 27, 4);
                Add(head, Oval(20, 18), cookie);
                Add(head, Oval(14, 5), icing, 0, 7.5, 1);
                Add(head, Dot(2.1), cheek, -2.5, -2, 1);
                Add(head, Dot(2.1), cheek, 7.5, -2, 1);
                Add(head, Dot(1.5), icing, 0, 1.5, 1.5);
                Add(head, Dot(1.5), icing, 6, 1.5, 1.5);
                Add(head, Dot(.8), dark, .4, 1.5, 1.8);
                Add(head, Dot(.8), dark, 6.4, 1.5, 1.8);
                AddLine(head, new VectorPath().Move(0, -3.2).Quad(6.5, -3.2, 3.2, -6.2), icing, 1.6, 1.8);
                break;
            }
            case BuddyKind.PolarBear:
            {
                Ink fur = Ink.Cal(.98, .99, 1), shade = Ink.Cal(.85, .91, .97);
                Add(body, Dot(4.5), shade, -11, 12, -.4);
                Add(body, Oval(9, 6.5), shade, -6, 3.5);
                Add(body, Oval(9, 6.5), fur, 6, 3.5, 2);
                Add(body, Oval(24, 19), fur, 0, 11, 1);
                Add(paw, Oval(8, 6), fur, 3, -1);
                Paw(8, 12);
                Add(body, Bar(19, 5, 2.5), red, 1, 19, 3.4);
                Add(body, Bar(4.5, 9, 2), red, -4, 14, 3.5, .18);
                var head = AddGroup(body, 2, 26, 4);
                foreach (var side in new[] { -1, 1 })
                {
                    Add(head, Dot(4.2), fur, side * 8.5, 7.5, -.2);
                    Add(head, Dot(2.2), shade, side * 8.5, 7.5, -.1);
                }
                Add(head, Oval(22, 19), fur);
                Add(head, Oval(11, 8), shade, 3.5, -2.2, .6);
                Add(head, Dot(2.3), cheek, -3.2, -2, 1);
                Add(head, Dot(2.3), cheek, 8.5, -2, 1);
                Add(head, Dot(1.5), dark, .2, 1.6, 1.5);
                Add(head, Dot(1.5), dark, 6.8, 1.6, 1.5);
                Add(head, Oval(3.8, 2.8), dark, 4.2, -.8, 1.6);
                Add(head, new VectorPath().Move(-7, 7).Quad(7, 7, 0, 19).Close(), green, z: 2);
                Add(head, Bar(15, 3.8, 1.8), gold, 0, 7.2, 2.2);
                Add(head, Dot(3.2), fur, 0, 15.5, 2.4);
                break;
            }
            default:
            {
                Ink skin = Ink.Cal(.99, .85, .74), boots = Ink.Cal(.36, .20, .12);
                Add(body, Oval(8, 4.5), boots, -4.5, 2.5);
                Add(body, Oval(8.5, 4.5), boots, 5.5, 2.5, 2);
                Add(body, new VectorPath().Move(-10, 5).Line(-7, 20).Line(7, 20).Line(10, 5).Close(), green, z: 1);
                Add(body, Bar(17, 3.2, 1), dark, 0, 11, 1.5);
                Add(body, Bar(4.5, 4.2, .8), gold, 1.5, 11, 1.8);
                Add(body, Oval(18, 6), red, 0, 19, 2.2);
                Add(paw, Oval(7.5, 4.5), green, 2, -1);
                Add(paw, Dot(2.6), red, 5.5, -1, .5);
                Paw(7, 15);
                var head = AddGroup(body, .5, 27, 4);
                foreach (var side in new[] { -1, 1 })
                    Add(head, new VectorPath().Move(side * 7, -1).Line(side * 13.5, 3).Line(side * 7, 3.5).Close(), skin, z: -.2);
                Add(head, Oval(18, 16.5), skin);
                Add(head, Dot(2), cheek, -2.8, -2, 1);
                Add(head, Dot(2), cheek, 6.6, -2, 1);
                Add(head, Dot(1.4), dark, -.6, 1.2, 1.5);
                Add(head, Dot(1.4), dark, 5, 1.2, 1.5);
                AddLine(head, new VectorPath().Move(0, -2.8).Quad(5, -2.8, 2.5, -5.2), dark, 1.3, 1.6);
                Add(head, new VectorPath().Move(-8, 6).Quad(-10, 19, -2, 18).Quad(8, 6, 4, 15).Close(), green, z: 2);
                Add(head, Bar(17, 4, 2), red, 0, 6.5, 2.4);
                Add(head, Dot(2.7), gold, -10.5, 19, 2.6);
                break;
            }
        }
        return (root, body, paw);
    }

    /// <summary>A red and cream parachute, attached above a friend's shoulders.</summary>
    public static Node Parachute()
    {
        var root = new Node { ZPosition = -.3 };
        Ink red = Ink.Cal(.88, .16, .22, .96), cream = Ink.Cal(.98, .96, .92, .96), gold = Ink.Cal(.98, .82, .30);
        var cords = new VectorPath();
        foreach (var x in new[] { -19, -7.5, 7.5, 19 }) cords.Move(0, 18).Line(x, 38);
        AddLine(root, cords, Ink.CalGray(.96, .72), 1, 0, Cap.Butt);
        var canopy = Add(root, new VectorPath().Move(-22, 38).Quad(22, 38, 0, 66).Quad(11, 38, 16.5, 41)
            .Quad(0, 38, 5.5, 41).Quad(-11, 38, -5.5, 41).Quad(-22, 38, -16.5, 41).Close(), red, z: .5);
        canopy.Stroke = gold;
        canopy.LineWidth = 1.2;
        Add(root, new VectorPath().Move(-8.5, 38.5).Quad(8.5, 38.5, 0, 65).Close(), cream, z: .8);
        Add(root, Dot(2.6), gold, 0, 53, 1);
        root.SetScale(.15);
        root.Run(Motion.Sequence(Motion.ScaleTo(1.08, .14), Motion.ScaleTo(1, .10)));
        return root;
    }

    /// <summary>A snowball cannon pointing right. Returns its barrel, which recoils, and the burning fuse.</summary>
    public static (Node Cannon, Node Barrel, Node Fuse) Cannon(double aim)
    {
        var cannon = new Node();
        Ink red = Ink.Cal(.84, .14, .18), gold = Ink.Cal(.98, .80, .28), wood = Ink.Cal(.44, .25, .12);
        var barrel = AddGroup(cannon, 0, 11, 0);
        barrel.ZRotation = aim;
        Add(barrel, Dot(3.4), gold, -6.5);
        var tube = Add(barrel, Bar(24, 11, 3.2), red, 7);
        tube.Stroke = gold;
        tube.LineWidth = 1.4;
        Add(barrel, Bar(5, 14, 2), gold, 19.5);
        var fuse = Add(barrel, Dot(2.2), Ink.Cal(1, .92, .42), -3, 7);
        var wheel = Add(cannon, Dot(7.5), wood, -1, 7.5, 2);
        wheel.Stroke = gold;
        wheel.LineWidth = 1.8;
        Add(cannon, Dot(2.5), gold, -1, 7.5, 2.2);
        return (cannon, barrel, fuse);
    }
}

internal enum BuddyKind { Puppy, Penguin, Reindeer, Gingerbread, PolarBear, Elf }
