using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearthfall;

// String lights, shooting stars, Christmas trees, snowplows, Santa's sleigh and gifts.
internal sealed partial class SnowScene
{
    // ---- String lights ----

    private sealed class Bulb(Node pivot, SpriteNode glow, ShapeNode core, (double R, double G, double B) colour, double phase)
    {
        public readonly Node Pivot = pivot;
        public readonly SpriteNode Glow = glow;
        public readonly ShapeNode Core = core;
        public readonly (double R, double G, double B) Colour = colour;
        public readonly double Phase = phase;
        public double LastTouch = -10, Boost;
    }

    private static readonly (double R, double G, double B)[][] garlandPalettes =
    [
        [(1, .24, .22), (1, .78, .28), (.24, .84, .40), (1, .90, .68)],     // classic
        [(1, .86, .56), (1, .72, .30), (1, .93, .78)],                      // warm
        [(.62, .88, 1), (.34, .70, 1), (.94, .98, 1)],                      // ice
        [(1, .30, .52), (.32, .92, .72), (1, .70, .85), (.98, .96, 1)],     // candy
    ];

    /// <summary>The string lights and the still night sky behind them, which the app shows beneath open windows.</summary>
    public readonly Stage GarlandStage, NightSky;
    private readonly Node garland = new();
    private readonly SpriteNode nightSky = new(MakeNightSky());
    private readonly List<Bulb> bulbs = [];
    private Pt lastGarlandMouse;

    private static (double R, double G, double B) Lighten((double R, double G, double B) c, double by) =>
        (c.R + (1 - c.R) * by, c.G + (1 - c.G) * by, c.B + (1 - c.B) * by);

    private static Ink Paint((double R, double G, double B) c, double alpha = 1) => Ink.Cal(c.R, c.G, c.B, alpha);

    private static Texture MakeNightSky() => Texture.Make(4, 256, c => c.Linear(
        new(new(0, Ink.Cal(.03, .07, .20, 0)), new(.55, Ink.Cal(.04, .09, .24, .10)), new(1, Ink.Cal(.05, .10, .28, .30))),
        Pt.Zero, new(0, 256)));

    /// <summary>A thin deep blue band along the top edge gives the lights a night sky to glow against.</summary>
    public double NightSkyHeight => Math.Max(120, Size.Height * .20);

    private void LayoutNightSky()
    {
        nightSky.Size = new(Size.Width, NightSkyHeight);
        nightSky.Position = new(Size.Width / 2, Size.Height - NightSkyHeight / 2);
    }

    public void RebuildGarlands()
    {
        garland.RemoveAllChildren();
        bulbs.Clear();
        garland.IsHidden = !Cfg.GarlandsEnabled;
        if (!Cfg.GarlandsEnabled || Size.Width <= 120) return;

        garland.Position = new(-10, Size.Height - TopInset);
        const double sag = 18, inset = 14;
        var span = Math.Max(40, Size.Width + 20 - inset * 2);
        var swags = Math.Max(2, (int)Math.Round(span / 148, MidpointRounding.AwayFromZero));
        var step = span / swags;
        var wire = new VectorPath().Move(inset, -1);
        for (var i = 0; i < swags; i++) wire.Quad(inset + (i + 1) * step, -1, inset + (i + .5) * step, -1 - sag * 2);
        PropArt.AddLine(garland, wire, Ink.Cal(.09, .24, .14, .92), 1.45);

        var palette = garlandPalettes[Math.Clamp(Cfg.GarlandPreset, 0, garlandPalettes.Length - 1)];
        for (var i = 0; i < swags * 4; i++)
        {
            // Each socket sits exactly on the wire's curve.
            var u = (i % 4 + .5) / 4;
            var colour = palette[i % palette.Length];
            var pivot = new Node { Position = new(inset + (i / 4 + u) * step, -1 - 4 * u * (1 - u) * sag), ZPosition = .8 };
            garland.AddChild(pivot);
            PropArt.Add(pivot, PropArt.Bar(2.8, 2.4, .8), Ink.Cal(.78, .66, .34, .95), 0, -1.5, .2);
            var glow = new SpriteNode(glowTexture, new(22, 22)) { Tint = Paint(colour), Additive = true, Alpha = .72, Y = -5.2, ZPosition = .4 };
            pivot.AddChild(glow);
            var core = PropArt.Add(pivot, PropArt.Oval(4.8, 6.8), Paint(Lighten(colour, .28)), 0, -5.5, .8);
            core.Stroke = Paint(colour, .65);
            core.LineWidth = .5;
            PropArt.Add(pivot, PropArt.Dot(.95), Ink.Gray(1, .88), -.8, -4.2, 1);
            bulbs.Add(new(pivot, glow, core, colour, i * .85));
        }
    }

    private void StepGarlands(double dt, Pt m)
    {
        if (!Cfg.GarlandsEnabled) return;
        double speed = 1.2 + Cfg.GarlandTwinkle * 7.8, amount = .22 + Cfg.GarlandTwinkle * .65, music = MusicIsPlaying ? 1.45 : 1;
        var dx = m.X - lastGarlandMouse.X;
        var moved = (m - lastGarlandMouse).Length > 1.5;
        var sparks = !(PointerIsPressed?.Invoke() ?? false);
        lastGarlandMouse = m;
        foreach (var b in bulbs)
        {
            if (b.Boost > 0) b.Boost = Math.Max(0, b.Boost - dt * 1.65);
            if (moved && t - b.LastTouch > .35)
            {
                var at = garland.Position + b.Pivot.Position;
                if ((m - at with { Y = at.Y - 4.5 }).Length < 20) Touch(b, at - garland.Position, dx >= 0 ? 1 : -1, sparks);
            }
            var s = .5 + .5 * Math.Sin(t * speed * music + b.Phase);
            var glow = Math.Clamp(1 - amount + amount * s + b.Boost * .65, .18, 1);
            b.Glow.Alpha = glow;
            b.Glow.SetScale(.85 + .28 * s + b.Boost * .55);
            b.Core.Alpha = Math.Min(1, .55 + .45 * glow + b.Boost * .35);
        }
    }

    /// <summary>The pointer brushed a bulb: it swings, brightens and sheds a couple of sparks.</summary>
    private void Touch(Bulb b, Pt at, double direction, bool sparks)
    {
        b.LastTouch = t;
        b.Boost = 1;
        b.Pivot.Run(Motion.Sequence(Motion.RotateTo(direction * .44, .08), Motion.RotateTo(-direction * .28, .12),
            Motion.RotateTo(direction * .14, .11), Motion.RotateTo(-direction * .05, .10), Motion.RotateTo(0, .09)), "touchSwing");
        if (!sparks) return;
        for (var i = 0; i < 2; i++)
        {
            var spark = PropArt.Add(garland, PropArt.Dot(Rng.Range(1.3, 2.2)), Paint(Lighten(b.Colour, .45)), at.X, at.Y - 5, 20);
            var x = Rng.Range(-18, 18);
            spark.Run(Motion.Sequence(Motion.Group(Motion.MoveBy(x, Rng.Range(-22, -6), .55), Motion.FadeOut(.55), Motion.ScaleTo(.2, .55)), Motion.Remove()));
        }
    }

    // ---- Shaking snow off the taskbar ----

    private double lastHoverShake = -10;
    private bool pointerWasOnTaskbar;
    private Pt lastTaskbarMouse;

    private void StepTaskbarHoverShake(Pt m)
    {
        if (!Cfg.TaskbarHoverDropSnow || !Cfg.SnowOnTaskbar || !onTaskbar) { pointerWasOnTaskbar = false; return; }
        var over = dragBall is null && draggedBuddy is null && draggedTree is null
            && m.Y >= 0 && m.Y <= ground.TopY + 19 && m.X >= 0 && m.X <= Size.Width;
        if (over && (!pointerWasOnTaskbar || t - lastHoverShake > .45 && (m - lastTaskbarMouse).Length > 10))
        {
            var hasSnow = ground.H.Any(h => h > .8);
            var resting = balls.Where(b => !b.Falling && !b.Dragging && BaseOf(b).Pile == ground).ToList();
            if (hasSnow || resting.Count > 0)
            {
                lastHoverShake = t;
                foreach (var b in resting)
                {
                    RemoveDecor(b);
                    var vx = Rng.Range(-120, 120);
                    b.Drop(new(vx, Rng.Range(140, 260)));
                }
                if (hasSnow)
                {
                    Release(ground, new(Rng.Range(-80, 80), 215), GroundId);
                    ground.Redraw();
                }
            }
        }
        if (over) lastTaskbarMouse = m;
        pointerWasOnTaskbar = over;
    }

    // ---- Shooting stars ----

    private double nextMeteor = 18;

    private void StepMeteor(double dt)
    {
        nextMeteor -= dt;
        if (nextMeteor > 0 || Cfg.SaveBattery) return;
        nextMeteor = Rng.Range(20, 36);
        LaunchMeteor();
    }

    internal void LaunchMeteor()
    {
        var right = Rng.Flip();
        var x = right ? Rng.Range(Size.Width * .06, Size.Width * .48) : Rng.Range(Size.Width * .52, Size.Width * .94);
        var y = Rng.Range(Size.Height * .70, Size.Height * .95);
        var dx = (right ? 1 : -1) * Rng.Range(320, 500);
        var dy = -Rng.Range(115, 195);
        var meteor = new Node { Position = new(x, y), ZPosition = 18 };
        var tail = new VectorPath().Move(0, 0).Line(-dx * .36, -dy * .36);
        PropArt.AddLine(meteor, tail, Ink.Cal(.58, .88, 1, .72), 4.6).GlowWidth = 5;
        PropArt.AddLine(meteor, tail, Ink.Cal(1, .98, .86, .92), 2, 1);
        PropArt.Add(meteor, PropArt.Dot(4.2), Ink.Cal(1, .96, .72), z: 2);
        world.AddChild(meteor);
        var dust = Motion.Repeat(Motion.Sequence(Motion.Wait(.06), Motion.Run(() =>
        {
            var r = Rng.Range(1.4, 2.8);
            var colour = Rng.Flip() ? Ink.Cal(1, .92, .56, .95) : Ink.White;
            var px = meteor.X + Rng.Range(-4, 4);
            var speck = PropArt.Add(world, PropArt.Dot(r), colour, px, meteor.Y + Rng.Range(-4, 4), 17);
            speck.Run(Motion.Sequence(Motion.Group(Motion.FadeOut(.5), Motion.ScaleTo(.2, .5)), Motion.Remove()));
        })), 14);
        meteor.Run(Motion.Sequence(Motion.Group(Motion.MoveBy(dx, dy, 1.05, Timing.EaseOut), dust,
            Motion.Sequence(Motion.Wait(.45), Motion.FadeOut(.60))), Motion.Remove()));
    }

    // ---- Christmas trees ----

    internal sealed class ChristmasTree(Node node, bool onTaskbar, double anchor, double baseScale, double x) : IProp
    {
        public Node Node { get; } = node;
        /// <summary>Belongs to the middle of the taskbar rather than the screen's edges.</summary>
        public bool OnTaskbar = onTaskbar;
        public Pile? WindowPile;
        public double WindowOffsetX;
        /// <summary>Place along the taskbar or screen, 0…1.</summary>
        public double Anchor = anchor;
        public double BaseScale = baseScale, TargetScale = baseScale, CurrentScale = baseScale;
        public double TargetX = x, TargetY;
        public readonly List<Node> Gifts = [];
        public int LastWave = -1, HungInWave, TapCombo;
        public double LastTap = -10, Vx, Vy, Spin;
        public bool Falling, Removing;
        /// <summary>Its taskbar is hidden, so it is out of sight until the bar returns.</summary>
        public bool Away;
        public bool IsStanding => !Falling && !Removing && !Away;
        public void Rescale(double scale) { BaseScale = scale; TargetScale = scale * (1 + Gifts.Count * .14); }
    }

    private const double TaskbarTreeScale = .84, EdgeTreeScale = 1.12, WindowTreeScale = .80;
    private readonly Node treeRoot = new() { ZPosition = 5.5 };
    private readonly List<ChristmasTree> trees = [];
    private ChristmasTree? draggedTree;
    private Pt treeDragOffset;

    /// <summary>Where trunks stand: just behind the taskbar's top edge, or a little above the bottom of the screen.</summary>
    private double TreeY => onTaskbar ? ground.TopY - 1 : 2;

    // The middle of the screen plays the part of the Mac's Dock: some trees and friends belong there, the others near the edges.
    private double MiddleLeft => Size.Width * .175;
    private double MiddleWidth => Size.Width * .65;
    private bool IsInMiddle(double x) => x >= MiddleLeft && x <= MiddleLeft + MiddleWidth;

    public void RebuildTrees()
    {
        treeRoot.RemoveAllChildren();
        trees.Clear();
        draggedTree = null;
        treeRoot.IsHidden = !Cfg.ChristmasTreesEnabled;
        if (!Cfg.ChristmasTreesEnabled || Size.Width <= 200) return;
        if (Cfg.ChristmasTreePlacement != 1)
            foreach (var (anchor, phase) in new[] { (.03, 0.0), (.97, 1.7) })
                AddTree(MiddleLeft + Math.Clamp(MiddleWidth * anchor, 20, MiddleWidth - 20), true, anchor, TaskbarTreeScale, phase);
        if (Cfg.ChristmasTreePlacement != 0)
        {
            var left = Math.Max(46, Math.Min(Math.Min(92, Size.Width * .12), MiddleLeft - 48));
            foreach (var (x, phase) in new[] { (left, .8), (Size.Width - left, 2.5) })
                AddTree(x, false, x / Math.Max(1, Size.Width), EdgeTreeScale, phase);
        }
    }

    private ChristmasTree AddTree(double x, bool forTaskbar, double anchor, double scale, double phase)
    {
        var node = PropArt.ChristmasTree(scale, phase, glowTexture);
        node.Position = new(x, TreeY);
        treeRoot.AddChild(node);
        var tree = new ChristmasTree(node, forTaskbar, anchor, scale, x) { TargetY = TreeY };
        node.IsHidden = tree.Away = forTaskbar && !onTaskbar;
        trees.Add(tree);
        return tree;
    }

    public void AddExtraTree()
    {
        Cfg.ChristmasTreesEnabled = true;
        treeRoot.IsHidden = false;
        ChristmasTree tree;
        if ((Cfg.ChristmasTreePlacement == 0 || Cfg.ChristmasTreePlacement == 2 && Rng.Flip()) && onTaskbar)
        {
            var anchor = Rng.Range(.14, .86);
            tree = AddTree(MiddleLeft + 12 + (MiddleWidth - 24) * anchor, true, anchor, .72, Rng.Range(0, 2.5));
        }
        else
        {
            var reach = Math.Max(54, Math.Min(140, MiddleLeft - 24));
            var left = Rng.Flip();
            var x = !onTaskbar ? Rng.Range(50, Math.Max(70, Size.Width - 50))
                : left ? Rng.Range(36, reach) : Rng.Range(Size.Width - reach, Size.Width - 36);
            tree = AddTree(x, false, x / Math.Max(1, Size.Width), .92, Rng.Range(0, 2.5));
        }
        tree.Node.SetScale(tree.CurrentScale = .1);
        SpawnBurstParticles(new(tree.TargetX, tree.TargetY + 36), true);
    }

    public void ClearTreesOneByOne()
    {
        var i = 0;
        foreach (var tree in trees)
        {
            if (tree.Removing) continue;
            tree.Removing = true;
            tree.Node.Run(Motion.Sequence(
                Motion.Wait(i++ * .18),
                Motion.Run(() => SpawnBurstParticles(new(tree.Node.X, tree.Node.Y + 34), true)),
                Motion.Group(Motion.ScaleTo(.05, .24), Motion.RotateBy(.55, .24), Motion.FadeOut(.24)),
                Motion.Remove(),
                Motion.Run(() => trees.Remove(tree))));
        }
    }

    private ChristmasTree? TreeAt(Pt m)
    {
        if (!Cfg.ChristmasTreesEnabled) return null;
        for (var i = trees.Count - 1; i >= 0; i--)
        {
            var tree = trees[i];
            if (tree.Removing || tree.Falling || tree.Node.IsHidden) continue;
            var p = tree.Node.Position;
            if (Math.Abs(m.X - p.X) <= 28 * tree.CurrentScale && m.Y >= p.Y && m.Y <= p.Y + 76 * tree.CurrentScale) return tree;
        }
        return null;
    }

    private void TriggerTreeTap(ChristmasTree tree)
    {
        var p = tree.Node.Position;
        tree.Node.Run(Motion.Sequence(Motion.RotateTo(.11, .08), Motion.RotateTo(-.11, .10), Motion.RotateTo(.06, .08), Motion.RotateTo(0, .08)), "treeTap");
        Pt top = new(p.X, p.Y + 46 * tree.CurrentScale);
        SpawnBurstParticles(top, true);
        for (var i = 0; i < 8; i++)
        {
            Pt at = new(p.X + Rng.Range(-16, 16), p.Y + Rng.Range(18, 52) * tree.CurrentScale);
            var vx = Rng.Range(-85, 85);
            SpawnClump(at, new(vx, Rng.Range(45, 130)), UnderfootId, discardOnLanding: true);
        }
        // Three quick taps release a green ring and a storm of stars.
        tree.TapCombo = t - tree.LastTap < 2.4 ? tree.TapCombo + 1 : 1;
        tree.LastTap = t;
        if (tree.TapCombo < 3) return;
        tree.TapCombo = 0;
        var ring = PropArt.AddLine(this, PropArt.Dot(16), Ink.Cal(.36, .96, .78, .88), 3, 20, Cap.Butt);
        ring.Position = top;
        ring.GlowWidth = 6;
        ring.Run(Motion.Sequence(Motion.Group(Motion.ScaleTo(5.5, .85), Motion.FadeOut(.85)), Motion.Remove()));
        for (var i = 0; i < 18; i++)
        {
            var x = top.X + Rng.Range(-26, 26);
            SpawnBurstParticles(new(x, top.Y + Rng.Range(-10, 26)), false);
        }
        if (Cfg.Jingle) PlayArrival?.Invoke();
    }

    /// <summary>A tree takes three gifts from each of Santa's visits, and nine in all.</summary>
    private static bool AcceptsGift(ChristmasTree tree, int wave) =>
        tree.IsStanding && !(wave > 0 && tree.LastWave == wave && tree.HungInWave >= 3) && tree.Gifts.Count < 9;

    private static readonly Pt[] giftSlots = [new(-14, 20), new(13, 23), new(0, 28), new(-11, 36), new(11, 40), new(-6, 48), new(7, 52), new(-3, 58), new(4, 63)];

    private void HangGift(ChristmasTree tree, int style, int wave = 0)
    {
        if (wave > 0)
        {
            tree.HungInWave = tree.LastWave == wave ? tree.HungInWave + 1 : 1;
            tree.LastWave = wave;
        }
        var gift = PropArt.GiftBox(style).Box;
        gift.SetScale(.54);
        gift.Position = giftSlots[tree.Gifts.Count % giftSlots.Length];
        gift.ZPosition = 2.8;
        tree.Node.AddChild(gift);
        gift.Run(Motion.Sequence(Motion.ScaleTo(.72, .12), Motion.ScaleTo(.54, .12)));
        tree.Gifts.Add(gift);
        tree.Rescale(tree.BaseScale);
        TriggerTreeTap(tree);
        if (tree.Gifts.Count < 9) return;

        // A full tree shakes every gift loose and shrinks back.
        var at = tree.Node.Position;
        var scale = tree.CurrentScale;
        var hung = tree.Gifts.ToArray();
        tree.Gifts.Clear();
        tree.HungInWave = 0;
        tree.Node.Run(Motion.Sequence(Motion.Wait(.65), Motion.Run(() =>
        {
            SpawnBurstParticles(new(at.X, at.Y + 62 * scale), true);
            for (var i = 0; i < hung.Length; i++)
            {
                var from = at + hung[i].Position * scale;
                hung[i].RemoveFromParent();
                var (box, half) = PropArt.GiftBox(i);
                box.SetScale(.76);
                box.Position = from;
                box.ZPosition = 8;
                world.AddChild(box);
                var vx = Rng.Range(-95, 95);
                var vy = Rng.Range(90, 175);
                droppedGifts.Add(new(box, half * .76, 0) { Vel = new(vx, vy), Spin = Rng.Range(-4.5, 4.5) });
            }
            tree.TargetScale = tree.BaseScale;
        })));
    }

    /// <summary>A mischievous friend knocks a tree sideways.</summary>
    private void PushTree(ChristmasTree tree, double direction)
    {
        if (!tree.OnTaskbar || tree.Falling || tree.Removing || tree.Node.IsHidden) return;
        tree.OnTaskbar = false;
        tree.Falling = true;
        tree.Vx = direction * Rng.Range(110, 175);
        tree.Vy = Rng.Range(140, 210);
        tree.Spin = -direction * Rng.Range(2.2, 3.6);
        SpawnBurstParticles(new(tree.Node.X, tree.Node.Y + 30), false);
    }

    private void StandOnGround(ChristmasTree tree, double x)
    {
        tree.OnTaskbar = onTaskbar && IsInMiddle(x);
        tree.WindowPile = null;
        tree.TargetX = Math.Clamp(x, 36, Math.Max(36, Size.Width - 36));
        tree.TargetY = TreeY;
        tree.Anchor = tree.OnTaskbar ? Math.Clamp((x - MiddleLeft - 12) / Math.Max(10, MiddleWidth - 24), 0, 1) : tree.TargetX / Math.Max(1, Size.Width);
        tree.Rescale(tree.OnTaskbar ? TaskbarTreeScale : EdgeTreeScale);
    }

    private void StandOnWindow(ChristmasTree tree, Pile pile, double x)
    {
        tree.OnTaskbar = false;
        tree.WindowPile = pile;
        tree.WindowOffsetX = x - pile.MinX;
        tree.TargetX = x;
        tree.TargetY = pile.TopY - 1;
        tree.Rescale(WindowTreeScale);
    }

    private void StepTrees(double dt)
    {
        double follow = 1 - Math.Pow(.0004, dt), grow = 1 - Math.Pow(.003, dt);
        foreach (var tree in trees)
        {
            if (tree.Removing || tree == draggedTree) continue;
            var p = tree.Node.Position;
            if (tree.Falling)
            {
                var before = p.Y;
                tree.Vy -= Cfg.Gravity * .65 * dt;
                p = new(p.X + tree.Vx * dt, p.Y + tree.Vy * dt);
                tree.Node.ZRotation += tree.Spin * dt;
                var landed = false;
                if (tree.Vy < 0)
                    foreach (var (id, _) in order)
                    {
                        if (!piles.TryGetValue(id, out var pile) || pile.Width <= 70 || p.X < pile.MinX + 16 || p.X > pile.MinX + pile.Width - 16
                            || pile.Col(p.X) is not { } c || pile.Occ[c] || before < pile.TopY - 4 || p.Y > pile.TopY - 1) continue;
                        StandOnWindow(tree, pile, p.X);
                        landed = true;
                        break;
                    }
                if (!landed && p.Y <= TreeY)
                {
                    StandOnGround(tree, p.X);
                    landed = true;
                }
                if (landed)
                {
                    p = p with { Y = tree.TargetY };
                    tree.Falling = false;
                    tree.Vx = tree.Vy = tree.Spin = 0;
                    tree.Node.Run(Motion.RotateTo(0, .22));
                    for (var i = 0; i < 8; i++)
                    {
                        Pt at = new(p.X + Rng.Range(-16, 16), p.Y + 6);
                        var vx = Rng.Range(-90, 90);
                        SpawnClump(at, new(vx, Rng.Range(50, 140)), LooseId, discardOnLanding: true);
                    }
                }
            }
            else
            {
                if (tree.WindowPile is not { } pile)
                {
                    tree.TargetY = TreeY;
                    var away = tree.OnTaskbar && !onTaskbar;
                    if (tree.Away && !away)
                    {
                        p = new(tree.TargetX, tree.TargetY);
                        tree.Node.Alpha = 0;
                        tree.Node.Run(Motion.FadeIn(.18), "reveal");
                    }
                    if (tree.Away != away) tree.Node.IsHidden = tree.Away = away;
                }
                else if (piles.ContainsValue(pile) && tree.WindowOffsetX >= 12 && tree.WindowOffsetX <= pile.Width - 12)
                {
                    tree.TargetX = pile.MinX + tree.WindowOffsetX;
                    tree.TargetY = pile.TopY - 1;
                    tree.Node.IsHidden = pile.Col(tree.TargetX) is { } c && pile.Occ[c];
                }
                else
                {
                    tree.WindowPile = null;
                    tree.Node.IsHidden = false;
                    tree.Falling = true;
                    tree.Vx = Rng.Range(-30, 30);
                    tree.Vy = 25;
                    tree.Spin = Rng.Range(-1.2, 1.2);
                }
                p = new(p.X + (tree.TargetX - p.X) * follow, p.Y + (tree.TargetY - p.Y) * follow);
            }
            tree.Node.Position = p;
            if (Math.Abs(tree.CurrentScale - tree.TargetScale) <= .002) continue;
            tree.CurrentScale += (tree.TargetScale - tree.CurrentScale) * grow;
            tree.Node.SetScale(tree.CurrentScale);
        }
    }

    // ---- Snowplows ----

    private sealed class Sweeper
    {
        public required Node Node;
        public required ShapeNode Wave;
        /// <summary>The window being cleared, or the ground.</summary>
        public required nint Surface;
        public required double FrontOffset, BaseSpeed, EndX;
        public double PreviousFront, Speed, WaveMass;
    }

    private readonly List<Sweeper> sweepers = [];
    private bool cleanupActive;
    private double cleanupGraceUntil, lastSweepTime;

    private static double PlowSpeed => Math.Max(.45, Cfg.PlowSpeedScale);

    public bool IsPlowing => cleanupActive;

    public void StartCleanup(bool force = false)
    {
        if (cleanupActive) return;
        cleanupActive = true;
        lastSweepTime = t;
        AddSweeper(GroundId, ground, 1, force);
        foreach (var (id, p) in piles) AddSweeper(id, p, .65, false);
        if (sweepers.Count == 0) FinishCleanup(); else Stats.AddPlowTrip();
    }

    private void AddSweeper(nint surface, Pile pile, double scale, bool always)
    {
        if (!always && !pile.H.Any(h => h > .4)) return;
        var margin = 78 * scale;
        // On the ground a plow drives in from beyond the screen. On a window it appears on the ledge and tips off the far end.
        var (start, end) = surface == GroundId
            ? (pile.MinX + pile.Width + margin, pile.MinX - margin)
            : (pile.MinX + Math.Max(20 * scale, pile.Width - 18 * scale), pile.MinX + 4 * scale);
        var seconds = Math.Min(Cfg.SweepDuration, Math.Max(1.8, Cfg.SweepDuration * pile.Width / Math.Max(1, Size.Width)));
        var (node, wave) = PropArt.Snowplow(Cfg.PlowStyle);
        node.XScale = -scale;
        node.YScale = scale;
        node.Position = new(start, pile.TopY);
        node.ZPosition = 500;
        node.Alpha = 0;
        node.Run(Motion.FadeIn(.16));
        world.AddChild(node);
        SpawnBurstParticles(new(start, pile.TopY + 14), false);
        var speed = (end - start) / seconds;
        sweepers.Add(new()
        {
            Node = node, Wave = wave, Surface = surface, FrontOffset = 42 * scale, PreviousFront = start - 42 * scale,
            BaseSpeed = speed, Speed = speed * PlowSpeed, EndX = end,
        });
    }

    /// <summary>Repaints any plow already on the road in the chosen style, or sends one out to show it.</summary>
    public void PreviewPlowStyle()
    {
        if (!cleanupActive || sweepers.Count == 0) { StartCleanup(true); return; }
        foreach (var s in sweepers)
        {
            var (node, wave) = PropArt.Snowplow(Cfg.PlowStyle);
            node.Position = s.Node.Position;
            node.XScale = s.Node.XScale;
            node.YScale = s.Node.YScale;
            node.ZPosition = s.Node.ZPosition;
            wave.Path = s.Wave.Path;
            s.Node.RemoveAllMotions();
            s.Node.RemoveFromParent();
            world.AddChild(node);
            s.Node = node;
            s.Wave = wave;
            SpawnBurstParticles(new(node.X, node.Y + 18), true);
        }
    }

    public void UpdatePlowSpeed(bool spawnIfIdle)
    {
        if (cleanupActive && sweepers.Count > 0) foreach (var s in sweepers) s.Speed = s.BaseSpeed * PlowSpeed;
        else if (spawnIfIdle && Cfg.PlowLivePreview) StartCleanup(true);
    }

    private double ThrowColumns(Pile p, nint surface, double from, double to, ref double budget)
    {
        double low = Math.Min(from, to), high = Math.Max(from, to), collected = 0;
        for (var c = 0; c < p.Count; c++)
        {
            var x = p.ColX(c);
            if (x < low || x >= high || p.Occ[c] || p.H[c] <= .4) continue;
            var depth = p.H[c];
            collected += depth;
            p.H[c] = 0;
            p.Dirty = true;
            for (var amount = depth / 4.5; amount > 0 && budget > 0; amount--, budget--)
            {
                if (amount < 1 && Rng.Unit() > amount) break;
                Pt at = new(x + Rng.Range(-2, 2), p.TopY + Rng.Range(0, Math.Min(14, depth)));
                var vx = Rng.Range(-320, -140);
                SpawnClump(at, new(vx, Rng.Range(90, 220)), surface, discardOnLanding: true);
            }
        }
        return collected;
    }

    private void PoofBalls(double from, double to, Pile on)
    {
        double low = Math.Min(from, to), high = Math.Max(from, to);
        var hit = balls.Where(b => !b.Dragging && !b.Falling && b.Pile == on && b.X >= low && b.X <= high).SelectMany(StackFrom).ToHashSet();
        if (hit.Count == 0) return;
        for (var i = balls.Count - 1; i >= 0; i--)
        {
            var b = balls[i];
            if (!hit.Contains(b)) continue;
            var vx = Rng.Range(-340, -180);
            b.Vel = new(vx, Rng.Range(80, 200));
            b.Decor?.RemoveFromParent();
            b.Decor = null;
            Poof(b);
            b.Node.RemoveFromParent();
            balls.RemoveAt(i);
        }
    }

    private void FinishCleanup()
    {
        cleanupActive = false;
        cleanupGraceUntil = t + 1.2;
        snowSinceSweep = 0;
        foreach (var p in AllPiles()) { p.Clear(); p.Redraw(); }
        foreach (var s in sweepers) s.Node.Run(Motion.Sequence(Motion.FadeOut(.3), Motion.Remove()));
        sweepers.Clear();
    }

    /// <summary>Drives each plow along its surface, pushing a growing ridge of snow and clearing everything in its path.</summary>
    private void StepCleanup(double dt)
    {
        double budget = Math.Max(0, Cfg.MaxClumps - flakes.Count + Cfg.EffectiveTargetFlakes);
        foreach (var s in sweepers.ToArray())
        {
            var isGround = s.Surface == GroundId;
            if ((isGround ? ground : piles.GetValueOrDefault(s.Surface)) is not { } p)
            {
                s.Node.Run(Motion.Sequence(Motion.FadeOut(.2), Motion.Remove()));
                sweepers.Remove(s);
                continue;
            }
            s.Node.X += s.Speed * dt;
            var front = s.Node.X - s.FrontOffset;
            var gathered = ThrowColumns(p, s.Surface, s.PreviousFront, front, ref budget);
            PoofBalls(s.PreviousFront, front, p);
            s.PreviousFront = front;

            // The ridge ahead of the blade may not hang past the end of a window, so it spills over instead.
            var mass = Math.Clamp(s.WaveMass * (1 - dt * 1.4) + gathered * .28, 0, 32);
            double width = 18 + mass * 1.5, height = 5 + mass * .72;
            if (!isGround)
            {
                var room = (s.Node.X - p.MinX) / Math.Max(.2, Math.Abs(s.Node.XScale)) - 37;
                if (room < width)
                {
                    var shed = Math.Min(mass, Math.Max(4, mass * 9) * dt);
                    mass = Math.Max(0, mass - shed);
                    for (var n = Math.Clamp((int)Math.Ceiling(shed * .9), 1, 6); n > 0 && budget > 0; n--, budget--)
                    {
                        Pt at = new(p.MinX - Rng.Range(0, 6), p.TopY + Rng.Range(0, 8));
                        var vx = Rng.Range(-95, -22);
                        SpawnClump(at, new(vx, Rng.Range(-35, 35)), LooseId, true, p.TopY);
                    }
                    width = Math.Max(0, Math.Min(width, room));
                }
            }
            s.WaveMass = mass;
            s.Wave.Path = mass > .6 && width >= 3
                ? new VectorPath().Move(37, 0).Quad(37 + width * .45, height, 37 + width * .15, height * .9).Quad(37 + width, 0, 37 + width * .78, height * .65).Close()
                : null;

            if (s.Node.X > s.EndX) continue;
            if (isGround) s.Node.Run(Motion.Sequence(Motion.FadeOut(.3), Motion.Remove()));
            else TipOver(s, p);
            sweepers.Remove(s);
        }
        if (sweepers.Count == 0) FinishCleanup();
    }

    /// <summary>The last snow cascades off the ledge and the plow tumbles after it.</summary>
    private void TipOver(Sweeper s, Pile p)
    {
        var node = s.Node;
        node.RemoveAllMotions();
        s.Wave.Path = null;
        var from = node.Position;
        for (var i = 0; i < 12; i++)
        {
            Pt at = new(p.MinX + Rng.Range(-5, 4), p.TopY + Rng.Range(2, 12));
            var vx = Rng.Range(-110, -25);
            SpawnClump(at, new(vx, Rng.Range(-20, 65)), LooseId, true, p.TopY);
        }
        SpawnBurstParticles(new(from.X - 10, from.Y + 12), false);
        var scale = Math.Max(.3, Math.Abs(node.XScale));
        var fall = new VectorPath().Move(from).Quad(from.X - 54 * scale, Math.Max(-40, from.Y - 210), from.X - 24 * scale, from.Y - 2);
        node.Run(Motion.Sequence(Motion.Group(
            Motion.Follow(fall, .72, Timing.EaseIn), Motion.RotateBy(.96, .72),
            Motion.ScaleXTo(-scale * .55, .72), Motion.ScaleYTo(scale * .55, .72),
            Motion.Sequence(Motion.Wait(.32), Motion.FadeOut(.40))), Motion.Remove()));
    }

    // ---- Extra actions ----

    public void BuildRandomSnowman()
    {
        // Three in four stand in the middle of the taskbar, where the smaller ones belong.
        List<int> OpenColumns(double low, double high, double gap)
        {
            List<int> open = [];
            for (var c = 0; c < ground.Count; c++)
            {
                var x = ground.ColX(c);
                if (x >= low && x < high && !ground.Occ[c] && !balls.Exists(b => !b.Falling && Math.Abs(b.X - x) < gap)) open.Add(c);
            }
            return open;
        }

        List<int> choices = [];
        if (onTaskbar && Rng.Unit() < .75) choices = OpenColumns(MiddleLeft + 24, MiddleLeft + MiddleWidth - 24, 44);
        if (choices.Count == 0) choices = OpenColumns(42, Size.Width - 42, 55);
        var x = choices.Count > 0 ? ground.ColX(Rng.Pick(choices)) : Rng.Range(80, Math.Max(90, Size.Width - 80));
        BuildSnowman(ground, x, onTaskbar && IsInMiddle(x) ? [17, 12.5, 9] : [22, 16, 11.5], true);
    }

    private void BuildSnowman(Pile pile, double x, double[] radii, bool bounce)
    {
        List<Snowball> stack = [];
        for (var i = 0; i < radii.Length; i++)
        {
            var b = new Snowball(ballTexture, speckTexture) { R = radii[i], X = x };
            if (i == 0)
            {
                b.Pile = pile;
                b.Y = pile.TopY + b.R - 1.5;
            }
            else
            {
                b.Below = stack[i - 1];
                b.Y = b.Below.Y + b.Below.R + b.R * .82;
            }
            b.Node.ZPosition = 6.5 + i * .3;
            b.Layout();
            b.Node.SetScale(.2);
            b.Node.Run(bounce
                ? Motion.Sequence(Motion.Wait(i * .08), Motion.ScaleTo(1.08, .14), Motion.ScaleTo(1, .08))
                : Motion.Sequence(Motion.Wait(i * .08), Motion.ScaleTo(1, .14)));
            world.AddChild(b.Node);
            balls.Add(b);
            stack.Add(b);
        }
        MakeSnowman(stack);
        TrimBalls();
    }

    public void ShakeItOff()
    {
        foreach (var (id, p) in piles)
        {
            var vx = Rng.Range(-260, 260);
            Release(p, new(vx, Rng.Range(260, 440)), id);
            p.Redraw();
        }
        var (side, low, high) = onTaskbar ? (240, 240, 400) : (220, 280, 460);
        var x = Rng.Range(-side, side);
        Release(ground, new(x, Rng.Range(low, high)), GroundId);
        ground.Redraw();
        foreach (var b in balls)
        {
            if (b.Falling || b.Dragging) continue;
            RemoveDecor(b);
            var vx = Rng.Range(-220, 220);
            b.Drop(new(vx, Rng.Range(200, 380)), burst: true);
        }
    }

    public void SnowBurst()
    {
        for (var i = Cfg.SaveBattery ? 110 : 220; i > 0; i--) SpawnFlake(Size.Height + Rng.Range(4, 240), true);
    }

    public void SyncDriftDepth()
    {
        foreach (var p in piles.Values) p.UpdateMaxH(Cfg.WindowPileMax);
        ground.UpdateMaxH(Cfg.GroundPileMax);
        foreach (var p in AllPiles()) p.Redraw();
    }

    public void SetSnowOnWindows(bool on)
    {
        Cfg.SnowOnWindows = on;
        if (on) return;
        foreach (var (id, p) in piles)
        {
            Release(p, Vec.Zero, id);
            p.Remove();
        }
        piles.Clear();
        order.Clear();
        ComputeOcclusion();
        ground.Redraw();
    }

    public void SetSnowOnTaskbar(bool on)
    {
        Cfg.SnowOnTaskbar = on;
        if (on || !onTaskbar) return;
        Release(ground, Vec.Zero, GroundId);
        ground.Redraw();
    }

    // ---- Reindeer and Santa ----

    private Node? reindeer;
    private double lastReindeerTime, reindeerDirection = 1, sinceGiftDrop;
    private int santaFlights;
    private bool dropsGifts;

    /// <summary>Sends a sleigh across the sky. Asking for Santa by hand replaces any sleigh already flying.</summary>
    public void StartReindeer(bool? withSanta = null)
    {
        var santa = withSanta ?? Cfg.SantaWithReindeer;
        if (withSanta is null && (cleanupActive || reindeer is not null)) return;
        reindeer?.RemoveAllMotions();
        reindeer?.RemoveFromParent();
        lastReindeerTime = t;
        var sleigh = PropArt.Sleigh(santa);
        var right = Rng.Flip();
        reindeerDirection = right ? 1 : -1;
        sinceGiftDrop = .22;
        dropsGifts = false;
        if (santa)
        {
            // Gifts are almost certain on the first few visits, settling towards every other one.
            dropsGifts = Rng.Unit() < .50 + .48 * Math.Pow(.74, santaFlights++);
            sleigh.Run(Motion.Forever(Motion.Sequence(Motion.Wait(.09), Motion.Run(() => TrailStardust(sleigh)))));
        }
        var margin = santa ? 210 : 140;
        sleigh.Position = new(right ? -margin : Size.Width + margin, Rng.Range(Size.Height * .78, Size.Height * .90));
        sleigh.XScale = reindeerDirection;
        sleigh.ZPosition = 600;
        world.AddChild(sleigh);
        reindeer = sleigh;
        if (santa) PlayArrival?.Invoke(); else if (Cfg.Jingle) RingBells?.Invoke();

        var wobble = Motion.Repeat(Motion.Sequence(Motion.MoveBy(0, 6, .75), Motion.MoveBy(0, -6, .75)), Math.Max(1, (int)Math.Ceiling(Cfg.ReindeerFlightDuration / 1.5)));
        sleigh.Run(Motion.Sequence(
            Motion.Group(Motion.MoveToX(right ? Size.Width + margin : -margin, Cfg.ReindeerFlightDuration, Timing.EaseInEaseOut), wobble),
            Motion.Run(() =>
            {
                sleigh.RemoveFromParent();
                if (reindeer == sleigh) reindeer = null;
            })));
    }

    private void TrailStardust(Node sleigh)
    {
        var r = Rng.Range(1.4, 3);
        var colour = Rng.Flip() ? Ink.Cal(1, .86, .34, .92) : Ink.Cal(.82, .94, 1, .88);
        var x = sleigh.X - sleigh.XScale * Rng.Range(68, 92);
        var dot = PropArt.Add(world, PropArt.Dot(r), colour, x, sleigh.Y + Rng.Range(-22, 16), 595);
        var dx = -sleigh.XScale * Rng.Range(24, 52);
        dot.Run(Motion.Sequence(Motion.Group(Motion.MoveBy(dx, Rng.Range(-20, 12), .55), Motion.FadeOut(.55), Motion.ScaleTo(.2, .55)), Motion.Remove()));
    }

    // ---- Gifts ----

    internal sealed class DroppedGift(Node node, double halfHeight, int wave)
    {
        public readonly Node Node = node;
        public readonly double HalfHeight = halfHeight;
        /// <summary>Which of Santa's flights it came from.</summary>
        public readonly int Wave = wave;
        public Vec Vel;
        public double Spin, RestAge;
        public bool Resting, Bounced, Fading, Claimed;
        public Pile? RestingPile;

        public void ResumeFalling(Vec velocity = default)
        {
            Resting = Bounced = false;
            RestingPile = null;
            Node.IsHidden = false;
            Vel = velocity;
        }
    }

    private readonly List<DroppedGift> droppedGifts = [];

    private void StepSantaGifts(double dt)
    {
        if (reindeer is { } sleigh && dropsGifts && sleigh.X > 10 && sleigh.X < Size.Width - 10)
        {
            sinceGiftDrop += dt;
            if (sinceGiftDrop >= .28)
            {
                sinceGiftDrop = 0;
                for (var n = Rng.Int(2, 3); n > 0 && droppedGifts.Count < 72; n--)
                {
                    var (node, half) = PropArt.GiftBox(Rng.Int(0, 3));
                    var x = sleigh.X - reindeerDirection * Rng.Range(32, 58) + Rng.Range(-12, 12);
                    node.Position = new(x, sleigh.Y - Rng.Range(4, 14));
                    node.ZPosition = 7.2;
                    world.AddChild(node);
                    var vx = reindeerDirection * Rng.Range(-55, 75) + Rng.Range(-45, 45);
                    var vy = Rng.Range(20, 95);
                    droppedGifts.Add(new(node, half, santaFlights) { Vel = new(vx, vy), Spin = Rng.Range(-3.4, 3.4) });
                }
                SpawnBurstParticles(new(sleigh.X - reindeerDirection * 44, sleigh.Y - 2), true);
            }
        }

        for (var i = droppedGifts.Count - 1; i >= 0; i--)
        {
            var g = droppedGifts[i];
            if (g.Fading && g.Node.Parent is null) { droppedGifts.RemoveAt(i); continue; }
            if (g.Resting)
            {
                if (g.RestingPile is { } pile && (pile == ground || piles.ContainsValue(pile)) && pile.Col(g.Node.X) is { } column)
                {
                    g.Node.Y = pile.Surface(column) + g.HalfHeight - 1;
                    g.Node.IsHidden = pile.Occ[column];
                }
                else g.ResumeFalling();
            }
            if (g.Resting)
            {
                g.RestAge += dt;
                if (g.RestAge <= 36 || g.Fading) continue;
                g.Fading = true;
                g.Node.Run(Motion.Sequence(Motion.FadeOut(.8), Motion.Remove()));
                continue;
            }

            var from = g.Node.Position;
            g.Vel = new(g.Vel.X + Cfg.WindBias * 28 * dt, g.Vel.Y - Cfg.Gravity * .34 * dt);
            Pt to = new(from.X + g.Vel.X * dt, from.Y + g.Vel.Y * dt);
            g.Node.ZRotation += g.Spin * dt;
            if (g.Vel.Y < 0 && SnowContact(new(from.X, from.Y - g.HalfHeight + 1), new(to.X, to.Y - g.HalfHeight)) is var (surface, c, x))
            {
                to = new(x, surface.Surface(c) + g.HalfHeight - 1);
                if (!g.Bounced && Math.Abs(g.Vel.Y) > 95)
                {
                    g.Bounced = true;
                    g.Vel = new(g.Vel.X * .45, Math.Abs(g.Vel.Y) * .28);
                    g.Spin *= .25;
                }
                else
                {
                    g.Resting = true;
                    g.RestingPile = surface;
                    g.Node.IsHidden = surface.Occ[c];
                    g.Vel = Vec.Zero;
                    g.Spin = 0;
                    g.Node.Run(Motion.RotateTo(0, .14));
                    for (var n = 0; n < 4; n++)
                    {
                        var px = to.X + Rng.Range(-6, 6);
                        var vx = Rng.Range(-50, 50);
                        SpawnClump(new(px, to.Y), new(vx, Rng.Range(30, 80)), LooseId, discardOnLanding: true);
                    }
                }
            }
            g.Node.Position = to;
            if (to.Y >= -45 && to.X >= -60 && to.X <= Size.Width + 60) continue;
            g.Node.RemoveFromParent();
            droppedGifts.RemoveAt(i);
        }
    }
}
