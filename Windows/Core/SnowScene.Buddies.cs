using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearthfall;

// The six friends who live on the taskbar: strolling, throwing snowballs, building snowmen, climbing walls and opening gifts.
internal sealed partial class SnowScene
{
    internal enum BuddyAction { Stroll, Idle, ThrowBall, BuildSnowman }

    internal sealed class Buddy(BuddyKind kind, double x, double y, double dir, double speed, int zone, double offset) : IProp
    {
        public readonly BuddyKind Kind = kind;
        private readonly (Node Root, Node Body, Node Paw) parts = PropArt.Buddy(kind);
        public Node Node => parts.Root;
        public Node Body => parts.Body;
        public Node Paw => parts.Paw;
        public double X = x, Y = y, Vx, Vy, Dir = dir, Speed = speed;
        /// <summary>Its patch of the taskbar: 0 in the middle, -1 and 1 beside the screen's edges.</summary>
        public int Zone = zone;
        /// <summary>The window it stands on, if any.</summary>
        public Pile? WindowPile;
        public Node? Parachute;
        /// <summary>-1 while climbing the left edge of the screen, 1 on the right.</summary>
        public int WallSide;
        public double WallTimer, ClimbDir = 1, Wobble, Timer = 1.6 + offset;
        public bool Falling;
        public BuddyAction Action;
        public int ReactionIndex, TapCount;
        public double LastThrow = -10, LastSnowballReaction = -10, LastTap = -10, CannonUntil = -10, LastShotTime = -10;
        public double SnowmanCooldown = 5 + offset * 4, TreeCooldown = 2 + offset, VisitCooldown = 3 + offset, PeerCooldown = 5 + offset;
        public double ZoneCooldown = 2, CannonCooldown = 11, WallCooldown = 6;
    }

    private readonly List<Buddy> buddies = [];
    private Buddy? draggedBuddy;
    private Pt buddyDragOffset, buddyDragTarget;
    private Vec buddyDragVel;
    public const int MaxPerBuddy = 3, MaxBuddies = 14;

    private static void Begin(Buddy b, BuddyAction action, double seconds) { b.Action = action; b.Timer = seconds; }

    public void SetupBuddiesIfNeeded()
    {
        if (!Cfg.BuddiesEnabled)
        {
            foreach (var b in buddies)
            {
                b.Node.RemoveAllMotions();
                b.Node.RemoveFromParent();
            }
            buddies.Clear();
            draggedBuddy = null;
            return;
        }
        if (buddies.Count > 0) return;
        if (Cfg.BuddyCounts.Sum() == 0) Array.Fill(Cfg.BuddyCounts, 1);
        foreach (var kind in Enum.GetValues<BuddyKind>())
            for (var n = 0; n < Math.Clamp(Cfg.BuddyCounts[(int)kind], 0, MaxPerBuddy); n++) SpawnBuddy(kind, n, false);
    }

    private void SpawnBuddy(BuddyKind kind, int nth, bool pop)
    {
        var middle = kind is BuddyKind.Puppy or BuddyKind.Penguin or BuddyKind.Elf;
        var side = kind is BuddyKind.Puppy or BuddyKind.Reindeer || kind == BuddyKind.PolarBear && nth % 2 == 0 ? -1 : 1;
        double x;
        if (middle)
        {
            var place = kind switch { BuddyKind.Puppy => .20, BuddyKind.Elf => .50, _ => .80 };
            place += nth * (kind == BuddyKind.Penguin ? -.10 : .10) + (pop ? Rng.Range(-.06, .06) : 0);
            x = MiddleLeft + MiddleWidth * Math.Clamp(place, .08, .92);
        }
        else
        {
            var inward = 68 + nth * 34 + (pop ? Rng.Range(0, 22) : 0);
            x = side < 0 ? Math.Min(Size.Width * .42, inward) : Math.Max(Size.Width * .58, Size.Width - inward);
        }
        double[] speeds = [46, 38, 48, 44, 40, 52];
        var speed = speeds[(int)kind] + Rng.Range(-4, 5);
        var b = new Buddy(kind, x, ground.TopY, nth % 2 == 0 ? -side : side, speed, middle ? 0 : side, Rng.Range(0, 2.8));
        b.Node.Position = new(x, b.Y);
        b.Node.ZPosition = 9;
        world.AddChild(b.Node);
        buddies.Add(b);
        if (!pop) return;
        b.Node.SetScale(.1);
        b.Node.Run(Motion.Sequence(Motion.ScaleTo(1.18, .16), Motion.ScaleTo(1, .12)));
        SpawnBurstParticles(new(x, b.Y + 26), true);
    }

    /// <summary>Adds or removes one friend of a kind, up to three of each and fourteen in all.</summary>
    public void AdjustBuddyCount(BuddyKind kind, int delta)
    {
        ref var count = ref Cfg.BuddyCounts[(int)kind];
        if (delta > 0)
        {
            if (count >= MaxPerBuddy || Cfg.BuddyCounts.Sum() >= MaxBuddies) return;
            if (!Cfg.BuddiesEnabled)
            {
                Cfg.BuddiesEnabled = true;
                SetupBuddiesIfNeeded();
            }
            var existing = buddies.Count(b => b.Kind == kind);
            count = Math.Min(MaxPerBuddy, existing + 1);
            SpawnBuddy(kind, existing, true);
            return;
        }
        if (count <= 0) return;
        count--;
        if (buddies.FindLast(b => b.Kind == kind) is { } leaving)
        {
            buddies.Remove(leaving);
            if (draggedBuddy == leaving) draggedBuddy = null;
            SpawnBurstParticles(new(leaving.X, leaving.Y + 22), false);
            leaving.Node.RemoveAllMotions();
            leaving.Node.Run(Motion.Sequence(Motion.Group(Motion.ScaleTo(.08, .22), Motion.FadeOut(.22)), Motion.Remove()));
        }
        if (Cfg.BuddyCounts.Sum() == 0) Cfg.BuddiesEnabled = false;
    }

    /// <summary>The surface a friend stands on and how far it may stroll.</summary>
    private (Pile Pile, double MinX, double MaxX) SurfaceOf(Buddy b)
    {
        if (b.WindowPile is { } window)
        {
            if (piles.ContainsValue(window) && window.Width > 60) return (window, window.MinX + 16, window.MinX + window.Width - 16);
            b.WindowPile = null;
            b.Falling = true;
        }
        // Without a taskbar the whole ground is one patch.
        if (!onTaskbar) return (ground, 40, Math.Max(60, Size.Width - 40));
        var side = Math.Max(62, Math.Min(Math.Min(148, Size.Width * .14), MiddleLeft - 24));
        return b.Zone switch
        {
            0 => (ground, MiddleLeft + 18, MiddleLeft + MiddleWidth - 18),
            < 0 => (ground, 28, side),
            _ => (ground, Size.Width - side, Size.Width - 28),
        };
    }

    private void SettleInZone(Buddy b)
    {
        b.WindowPile = null;
        b.Zone = IsInMiddle(b.X) ? 0 : b.X < Size.Width / 2 ? -1 : 1;
    }

    private Buddy? BuddyAt(Pt m)
    {
        if (!Cfg.BuddiesEnabled) return null;
        for (var i = buddies.Count - 1; i >= 0; i--)
        {
            var b = buddies[i];
            if (b.Node.IsHidden) continue;
            double dx = m.X - (b.X - b.WallSide * 22), dy = m.Y - (b.WallSide != 0 ? b.Y : b.Y + 22);
            if (dx * dx + dy * dy <= 34 * 34) return b;
        }
        return null;
    }

    private static void Face(Buddy b, double direction) => b.Node.XScale = b.Dir = direction;

    private static void Hop(Buddy b, double speed)
    {
        if (b.Vy > 1) return;
        b.Vy = speed;
        b.Falling = true;
    }

    // ---- Meeting snowballs ----

    private (Buddy Buddy, double X)? RollingBuddyContact(Snowball ball, Pile pile, double travel)
    {
        if (!Cfg.BuddiesEnabled || !Cfg.SnowballsEnabled || buddies.Count == 0 || ball.Node.IsHidden || ball.Falling || ball.Dragging
            || ball.Decor is not null || Above(ball) is not null) return null;
        double direction = travel > 0 ? 1 : -1, reach = ball.R + 12, nearest = Math.Abs(travel) + reach;
        Buddy? found = null;
        foreach (var b in buddies)
        {
            if (!CanReactToSnowball(b)) continue;
            var distance = (b.X - ball.X) * direction;
            if (distance < 0 || distance >= nearest || SurfaceOf(b).Pile != pile || pile.Col(b.X) is not { } c || pile.Occ[c]) continue;
            found = b;
            nearest = distance;
        }
        return found is null ? null : (found, ball.X + direction * Math.Max(0, nearest - reach));
    }

    private void ReactToRolledSnowball(Buddy b, Snowball ball, Pile pile, double direction)
    {
        AnimateSnowballReaction(b, -direction);
        Vec velocity;
        switch (b.Kind)
        {
            case BuddyKind.Puppy or BuddyKind.Penguin:
                velocity = new(-direction * Math.Clamp(Math.Abs(ball.SlideVx) * .8, 132, 250), 115);
                break;
            case BuddyKind.Reindeer or BuddyKind.Gingerbread:
                // Leaps clear over the ball.
                b.Vx = 0;
                b.Vy = Math.Sqrt(2 * Cfg.Gravity * (ball.R * 2 + 9));
                b.Falling = true;
                SpawnBurstParticles(new(b.X, b.Y + 6), false);
                return;
            default:
                velocity = new(direction * 132, 225);
                break;
        }
        if (pile.Col(ball.X) is { } c) ball.Y = Math.Max(ball.Y, pile.Surface(c) + ball.R + 1);
        if (activeBall == ball) activeBall = null;
        ball.Drop(velocity);
        SpawnBurstParticles(new(b.X, b.Y + 28), true);
    }

    private (Buddy Buddy, Pt Point)? ThrownBuddyContact(Pt start, Pt end, double radius)
    {
        if (!Cfg.BuddiesEnabled || !Cfg.SnowballsEnabled || end.Y >= start.Y) return null;
        double dx = end.X - start.X, dy = end.Y - start.Y, length = dx * dx + dy * dy, reach = radius + 18, first = 1;
        Buddy? found = null;
        foreach (var b in buddies)
        {
            if (!CanReactToSnowball(b)) continue;
            double ox = start.X - b.X, oy = start.Y - (b.Y + 22), along = ox * dx + oy * dy;
            var discriminant = along * along - length * (ox * ox + oy * oy - reach * reach);
            if (oy < 0 || along >= 0 || discriminant < 0) continue;
            var hit = Math.Max(0, (-along - Math.Sqrt(discriminant)) / length);
            if (hit > first) continue;
            var pile = SurfaceOf(b).Pile;
            if (pile.Col(b.X) is { } c && pile.Occ[c]) continue;
            found = b;
            first = hit;
        }
        return found is null ? null : (found, new(start.X + dx * first, start.Y + dy * first));
    }

    /// <summary>Returns whether the friend knocked the ball away.</summary>
    private bool ReactToThrownSnowball(Buddy b, Snowball ball, Pt point)
    {
        ball.ThrownByPlayer = false;
        var side = Math.Abs(point.X - b.X) > 2 ? point.X < b.X ? -1 : 1 : b.Dir;
        AnimateSnowballReaction(b, side);
        Vec rebound;
        switch (b.Kind)
        {
            case BuddyKind.Puppy or BuddyKind.Penguin:
                b.Vx = -side * 36;
                b.Vy = 145;
                b.Falling = true;
                rebound = new(side * 118, 170);
                break;
            case BuddyKind.Reindeer or BuddyKind.Gingerbread:
                b.Vx = -side * 138;
                b.Vy = 150;
                b.Falling = true;
                SpawnBurstParticles(new(b.X, b.Y + 8), false);
                return false;
            default:
                rebound = new(side * 178, 235);
                break;
        }
        ball.X = point.X;
        ball.Y = point.Y;
        ball.Drop(rebound);
        SpawnBurstParticles(new(b.X, b.Y + 31), true);
        return true;
    }

    private bool CanReactToSnowball(Buddy b) => !b.Node.IsHidden && !b.Falling && b != draggedBuddy && b.WallSide == 0
        && t >= b.CannonUntil && t - b.LastSnowballReaction >= 1.2;

    private void AnimateSnowballReaction(Buddy b, double facing)
    {
        b.LastSnowballReaction = b.LastThrow = t;
        Face(b, facing);
        Begin(b, BuddyAction.Idle, .65);
        b.Wobble = .6;
        b.Paw.Run(Motion.Sequence(Motion.MoveBy(6, 2, .08), Motion.MoveBy(-6, -2, .18)));
    }

    // ---- Celebrations ----

    /// <summary>A small burst of snow puffs, with stars and hearts among them when somebody is happy.</summary>
    private void SpawnBurstParticles(Pt centre, bool hearts)
    {
        var count = hearts ? 8 : 10;
        for (var i = 0; i < count; i++)
        {
            var angle = (double)i / count * Math.PI * 2 + Rng.Range(-.2, .2);
            var distance = Rng.Range(24, 46);
            var node = hearts && i % 2 == 0
                ? i % 4 == 0 ? new ShapeNode(Glyphs.Star(Rng.Range(11, 15)), Ink.Cal(1, .84, .26)) : new ShapeNode(Glyphs.Heart(Rng.Range(11, 15)), Ink.Cal(1, .44, .62))
                : new ShapeNode(PropArt.Dot(Rng.Range(2.2, 4)), Ink.CalGray(.99, .95));
            node.Position = centre;
            node.ZPosition = 12;
            world.AddChild(node);
            node.Run(Motion.Sequence(Motion.Group(
                Motion.MoveBy(Math.Cos(angle) * distance, Math.Abs(Math.Sin(angle)) * distance + 14, .48, Timing.EaseOut), Motion.FadeOut(.48)), Motion.Remove()));
        }
    }

    private static readonly Ink[] fireworkColours = [Ink.SystemRed, Ink.Cal(1, .84, .26), Ink.Cal(.26, .88, .54), Ink.Cal(.45, .84, 1)];

    private void SpawnFireworks(Pt centre)
    {
        for (var i = 0; i < 18; i++)
        {
            var angle = i / 18.0 * Math.PI * 2 + Rng.Range(-.1, .1);
            var distance = Rng.Range(42, 76);
            var spark = PropArt.Add(world, PropArt.Dot(Rng.Range(2.2, 3.8)), fireworkColours[i % 4], centre.X, centre.Y, 14);
            spark.Run(Motion.Sequence(Motion.Group(
                Motion.MoveBy(Math.Cos(angle) * distance, Math.Sin(angle) * distance + 10, .65, Timing.EaseOut), Motion.FadeOut(.65)), Motion.Remove()));
        }
    }

    private void TriggerBuddyReaction(Buddy b)
    {
        // Three quick clicks set off fireworks and everybody jumps.
        b.TapCount = t - b.LastTap < 2 ? b.TapCount + 1 : 1;
        b.LastTap = t;
        if (b.TapCount >= 3)
        {
            b.TapCount = 0;
            SpawnFireworks(new(b.X, b.Y + 52));
            foreach (var peer in buddies)
            {
                Hop(peer, 240);
                SpawnBurstParticles(new(peer.X, peer.Y + 26), true);
            }
            return;
        }
        b.ReactionIndex = (b.ReactionIndex + 1) % 3;
        switch (b.ReactionIndex)
        {
            case 0:
                // A leap with a full spin
                Hop(b, 260);
                b.Body.Run(Motion.Sequence(Motion.RotateBy(Math.PI * 2, .46), Motion.Run(() => b.Body.ZRotation = 0)));
                SpawnBurstParticles(new(b.X, b.Y + 26), true);
                break;
            case 1:
                // A squashy bounce that kicks up snow
                b.Body.Run(Motion.Sequence(Motion.ScaleYTo(.76, .08), Motion.ScaleYTo(1.12, .12), Motion.ScaleYTo(1, .08)));
                SpawnBurstParticles(new(b.X, b.Y + 14), false);
                for (var i = 0; i < 8; i++)
                {
                    Pt at = new(b.X + Rng.Range(-10, 10), b.Y + 10);
                    var vx = Rng.Range(-110, 110);
                    SpawnClump(at, new(vx, Rng.Range(90, 190)), UnderfootId, discardOnLanding: true);
                }
                break;
            default:
                // A hop and a snowball
                Hop(b, 195);
                TossSnowball(b, b.X + b.Dir * Rng.Range(130, 240));
                SpawnBurstParticles(new(b.X, b.Y + 28), true);
                break;
        }
        b.Node.XScale = b.Dir;
    }

    private void ShowPrize(Pt at, double rise, double scale, Motion then)
    {
        var prize = PropArt.Prize(Rng.Int(0, 3));
        prize.Position = new(at.X, at.Y + 10);
        prize.ZPosition = 13;
        prize.SetScale(.2);
        world.AddChild(prize);
        prize.Run(Motion.Sequence(Motion.Group(Motion.ScaleTo(scale, .25), Motion.MoveBy(0, rise, .55, Timing.EaseOut)), then, Motion.FadeOut(.35), Motion.Remove()));
    }

    private void UnwrapGift(DroppedGift g, Buddy b)
    {
        g.Claimed = true;
        var at = g.Node.Position;
        droppedGifts.Remove(g);
        g.Node.Run(Motion.Sequence(Motion.Group(Motion.ScaleTo(1.45, .14), Motion.FadeOut(.22)), Motion.Remove()));
        SpawnBurstParticles(new(at.X, at.Y + 10), true);
        ShowPrize(at, 38, 1.15, Motion.Repeat(Motion.Sequence(Motion.RotateTo(.16, .18), Motion.RotateTo(-.16, .18)), 4));

        Face(b, at.X >= b.X ? 1 : -1);
        Begin(b, BuddyAction.Idle, 1.65);
        b.Paw.Run(Motion.Repeat(Motion.Sequence(Motion.RotateTo(.95, .14), Motion.RotateTo(-.25, .14)), 4));
        b.Body.Run(Motion.Repeat(Motion.Sequence(
            Motion.Group(Motion.MoveBy(0, 18, .16), Motion.ScaleYTo(1.12, .16)),
            Motion.Group(Motion.MoveBy(0, -18, .16), Motion.ScaleYTo(.90, .16))), 3));
        b.Body.Run(Motion.ScaleYTo(1, 1));
        SpawnBurstParticles(new(b.X, b.Y + 30), true);
    }

    // ---- Throwing and firing snowballs ----

    private void Launch(Snowball ball, Buddy shooter, Pt from, Vec velocity)
    {
        ball.Shooter = shooter;
        ball.X = from.X;
        ball.Y = from.Y;
        ball.Layout();
        ball.Drop(velocity, burst: true);
        world.AddChild(ball.Node);
        balls.Add(ball);
        TrimBalls();
    }

    private void TossSnowball(Buddy b, double targetX)
    {
        if (!Cfg.SnowballsEnabled) return;
        Face(b, targetX >= b.X ? 1 : -1);
        b.Paw.Run(Motion.Sequence(Motion.RotateTo(.9, .09), Motion.RotateTo(-.6, .12), Motion.RotateTo(0, .12)));
        var ball = new Snowball(ballTexture, speckTexture) { R = Rng.Range(7, 10.5) };
        var vx = b.Dir * Rng.Range(150, 240);
        Launch(ball, b, new(b.X + b.Dir * 14, b.Y + 18), new(vx, Rng.Range(190, 270)));
    }

    /// <summary>Wheels out a cannon, fires a big snowball that lands on the target, then packs it away.</summary>
    private void FireCannon(Buddy b, Pt target)
    {
        if (!Cfg.SnowballsEnabled) return;
        double dir = target.X >= b.X ? 1 : -1;
        Face(b, dir);
        b.LastShotTime = t;
        b.CannonUntil = t + 2.8;
        Pt at = new(b.X + dir * 26, b.Y);
        // Aim higher for nearer and higher targets.
        var rawDx = Math.Max(60, Math.Abs(target.X - at.X));
        var aim = Math.Clamp(Math.Atan2(target.Y - (at.Y + 16) + rawDx * .42, rawDx), .34, .70);
        var (cannon, barrel, fuse) = PropArt.Cannon(aim);
        // The outer node faces the target, so growing and shrinking the cannon does not turn it round.
        var mount = new Node { Position = at, XScale = dir, ZPosition = 8.6 };
        mount.AddChild(cannon);
        cannon.SetScale(.1);
        world.AddChild(mount);
        cannon.Run(Motion.Sequence(Motion.ScaleTo(1.12, .14), Motion.ScaleTo(1, .10)));
        SpawnBurstParticles(new(at.X, at.Y + 16), false);
        b.Paw.Run(Motion.Sequence(Motion.RotateTo(.85, .16), Motion.RotateTo(-.25, .16), Motion.RotateTo(0, .14)));
        Pt muzzle = new(at.X + dir * Math.Cos(aim) * 22, at.Y + 11 + Math.Sin(aim) * 22);

        var puff = Motion.Run(() =>
        {
            var smoke = PropArt.Add(world, PropArt.Dot(Rng.Range(3.2, 5.2)), Ink.CalGray(.96, .55), muzzle.X, muzzle.Y, 8.9);
            var dx = dir * Rng.Range(8, 22);
            smoke.Run(Motion.Sequence(Motion.Group(Motion.MoveBy(dx, Rng.Range(18, 36), .75), Motion.ScaleTo(2, .75), Motion.FadeOut(.75)), Motion.Remove()));
        });
        mount.Run(Motion.Sequence(
            Motion.Wait(.50),
            Motion.Run(() =>
            {
                fuse.RemoveFromParent();
                barrel.Run(Motion.Sequence(Motion.MoveBy(-4.5, 0, .06), Motion.MoveBy(4.5, 0, .16)));
                mount.Run(Motion.Sequence(Motion.MoveBy(-dir * 4.5, 0, .07), Motion.MoveBy(dir * 4.5, 0, .18)));
                SpawnBurstParticles(muzzle, false);
                for (var i = 0; i < 8; i++)
                {
                    var vx = dir * Rng.Range(70, 160);
                    SpawnClump(muzzle, new(vx, Rng.Range(40, 130)), UnderfootId, discardOnLanding: true);
                }
                double dx = target.X - muzzle.X, dy = target.Y - muzzle.Y, flight = Math.Clamp(Math.Abs(dx) / 480 + .28, .55, .95);
                Launch(new(ballTexture, speckTexture) { R = 10.5 }, b, muzzle, new(dx / flight, (dy + .5 * Cfg.Gravity * flight * flight) / flight));
            }),
            puff, Motion.Wait(.55), puff, Motion.Wait(.65), puff, Motion.Wait(.65),
            Motion.Run(() => cannon.Run(Motion.ScaleTo(.1, .24))), Motion.FadeOut(.24), Motion.Remove()));
    }

    // ---- Parachutes and walls ----

    private void RemoveParachute(Buddy b, bool floatAway)
    {
        if (b.Parachute is not { } chute) return;
        b.Parachute = null;
        var at = b.Node.Convert(chute.Position, world);
        chute.RemoveFromParent();
        if (!floatAway) return;
        chute.Position = at;
        chute.ZPosition = 11;
        world.AddChild(chute);
        chute.Run(Motion.Sequence(Motion.Group(Motion.MoveBy(Cfg.WindBias * 28 + Rng.Range(-14, 14), 24, .45), Motion.FadeOut(.45), Motion.ScaleTo(.65, .45)), Motion.Remove()));
    }

    private double WallBottom => ground.TopY + 90;
    private double WallTop => Math.Max(WallBottom, Size.Height - 95);

    private void AttachToWall(Buddy b, int side)
    {
        RemoveParachute(b, false);
        b.WindowPile = null;
        b.Falling = false;
        b.Vx = b.Vy = 0;
        b.WallSide = side;
        b.X = side < 0 ? 2 : Size.Width - 2;
        b.Y = Math.Clamp(b.Y, WallBottom, WallTop);
        Face(b, -side);
        b.Body.ZRotation = -Math.PI / 2;
        b.WallTimer = Rng.Range(5.5, 9.5);
        b.ClimbDir = Rng.Flip() ? 1 : -1;
        b.Wobble = .55;
        SpawnBurstParticles(new(side < 0 ? 16 : Size.Width - 16, b.Y), true);
    }

    // ---- Per-frame behaviour ----

    private void StepBuddies(double dt, Pt m)
    {
        if (!Cfg.BuddiesEnabled) return;
        SetupBuddiesIfNeeded();
        for (var i = 0; i < buddies.Count; i++)
        {
            var b = buddies[i];
            if (b.Wobble > 0) b.Wobble = Math.Max(0, b.Wobble - dt);
            if (b == draggedBuddy) { StepDraggedBuddy(b, dt); continue; }

            // A jelly-like wobble after landing or being let go.
            var wobble = b.Wobble > 0 ? Math.Sin(t * 30) * .18 * b.Wobble / .60 : 0;
            b.Body.XScale = 1 + wobble;
            b.Body.YScale = 1 - wobble * .85;
            if (b.WallSide != 0) StepClimbing(b, dt);
            else
            {
                var surface = SurfaceOf(b);
                if (b.Falling) StepFallingBuddy(b, dt, surface.Pile.TopY); else StepStandingBuddy(b, dt, m, surface);
            }
            b.Node.Position = new(b.X, b.Y);
        }
    }

    private void StepDraggedBuddy(Buddy b, double dt)
    {
        var target = buddyDragTarget + buddyDragOffset;
        if (dt > 0)
        {
            var blend = 1 - Math.Pow(.72, dt * 60);
            buddyDragVel = new(buddyDragVel.X * (1 - blend) + (target.X - b.X) / dt * blend, buddyDragVel.Y * (1 - blend) + (target.Y - b.Y) / dt * blend);
        }
        b.X = target.X;
        b.Y = target.Y;
        b.Node.Position = target;
        // Stretches along the direction it is pulled.
        var stretch = Math.Min(.30, Hypot(buddyDragVel.X, buddyDragVel.Y) / 1500);
        var wobble = Math.Sin(t * 26) * .11 * Math.Min(1, b.Wobble * 2.2 + stretch * 2.5);
        var sx = (Math.Abs(buddyDragVel.X) > Math.Abs(buddyDragVel.Y) ? 1 + stretch : 1 - stretch * .6) + wobble;
        b.Body.XScale = sx;
        b.Body.YScale = 1 / Math.Clamp(sx, .74, 1.36);
        b.Body.ZRotation = Math.Clamp(-buddyDragVel.X * .00055, -.40, .40);
        b.Paw.ZRotation = Math.Sin(t * 16) * .42;
    }

    private void StepClimbing(Buddy b, double dt)
    {
        b.X = b.WallSide < 0 ? 2 : Size.Width - 2;
        b.Y += b.ClimbDir * 20 * dt;
        if (b.Y <= WallBottom) { b.Y = WallBottom; b.ClimbDir = 1; }
        else if (b.Y >= WallTop) { b.Y = WallTop; b.ClimbDir = -1; }
        Face(b, -b.WallSide);
        b.Body.Y = Math.Abs(Math.Sin(t * 7.5)) * 2;
        b.Body.ZRotation = -Math.PI / 2;
        b.Paw.ZRotation = Math.Sin(t * 10) * .45;
        b.WallTimer -= dt;
        if (b.WallTimer > 0) return;
        // Kicks off and parachutes down.
        var away = -b.WallSide;
        b.WallSide = 0;
        b.Body.Y = b.Body.ZRotation = 0;
        b.X += away * 14;
        b.Vx = away * Rng.Range(105, 175);
        b.Vy = Rng.Range(115, 190);
        b.Falling = true;
        b.WallCooldown = Rng.Range(14, 24);
        b.Wobble = .48;
    }

    private void StepFallingBuddy(Buddy b, double dt, double surfaceY)
    {
        var before = b.Y;
        b.X += b.Vx * dt;
        b.Vx *= Math.Pow(.985, dt * 60);
        if (b.Y > Size.Height - 52 && b.Vy > 0)
        {
            b.Y = Size.Height - 52;
            b.Vy *= -.45;
            b.Wobble = .42;
        }
        // Thrown against the side of the screen, it clings on.
        if (b.Y > ground.TopY + 75 && (b.X <= 18 && b.Vx < -35 || b.X >= Size.Width - 18 && b.Vx > 35))
        {
            AttachToWall(b, b.X < Size.Width * .5 ? -1 : 1);
            return;
        }
        if (b.X < 16) { b.X = 16; b.Vx = Math.Abs(b.Vx) * .45; }
        else if (b.X > Size.Width - 16) { b.X = Size.Width - 16; b.Vx = -Math.Abs(b.Vx) * .45; }

        if (b.Parachute is null && b.Vy < -75 && b.Y > surfaceY + 150)
        {
            b.Parachute = PropArt.Parachute();
            b.Node.AddChild(b.Parachute);
            SpawnBurstParticles(new(b.X, b.Y + 38), false);
        }
        if (b.Parachute is { } chute)
        {
            b.Vy += (-72 - b.Vy) * Math.Min(1, dt * 6.5);
            b.Vx += (Cfg.WindBias * 44 - b.Vx * .85) * dt;
            var sway = Math.Sin(t * 3.1 + (int)b.Kind) * .14;
            b.Body.ZRotation = sway;
            chute.ZRotation = sway * .55;
        }
        else
        {
            b.Vy -= Cfg.Gravity * dt;
            b.Body.ZRotation = Math.Clamp(-b.Vx * .00085, -.36, .36);
        }
        b.Y += b.Vy * dt;

        double? landed = null;
        if (b.Vy < 0)
        {
            foreach (var (id, _) in order)
            {
                if (!piles.TryGetValue(id, out var pile) || pile.Width <= 60 || b.X < pile.MinX + 16 || b.X > pile.MinX + pile.Width - 16
                    || pile.Col(b.X) is not { } c || pile.Occ[c] || before < pile.TopY - 4 || b.Y > pile.TopY) continue;
                b.WindowPile = pile;
                landed = pile.TopY;
                break;
            }
            if (landed is null && b.Y <= ground.TopY)
            {
                SettleInZone(b);
                landed = ground.TopY;
            }
        }
        if (landed is { } y)
        {
            b.Y = y;
            b.Vx = b.Vy = 0;
            b.Falling = false;
            b.Body.ZRotation = 0;
            b.Wobble = .55;
            RemoveParachute(b, true);
        }
        else if (Math.Abs(b.Vx) > 25 && b.Parachute is null) Face(b, b.Vx >= 0 ? 1 : -1);
    }

    private void StepStandingBuddy(Buddy b, double dt, Pt m, (Pile Pile, double MinX, double MaxX) surface)
    {
        var (pile, minX, maxX) = surface;
        var hasPatch = onTaskbar && pile == ground;
        b.Y = pile.TopY;
        // Friends that end up outside their own patch of the taskbar walk back to it.
        double home = !hasPatch ? 0 : b.X < minX ? 1 : b.X > maxX ? -1 : 0;
        if (!hasPatch) b.X = Math.Max(minX, Math.Min(maxX, b.X));

        if (t < b.CannonUntil)
        {
            b.Node.XScale = b.Dir;
            b.Body.Y = b.Body.ZRotation = 0;
            return;
        }
        // Jump over an approaching snowplow.
        if (sweepers.Exists(s => Math.Abs(s.Node.Y - b.Y) < 24 && Math.Abs(s.Node.X - b.X) < 62))
        {
            b.Vy = 280;
            b.Falling = true;
            SpawnBurstParticles(new(b.X, b.Y + 18), false);
            return;
        }
        // Playfully throw a snowball at a nearby pointer.
        if (Cfg.SnowballsEnabled && t - b.LastThrow > 4.5 && Math.Abs(m.X - b.X) is > 28 and < 135 && Math.Abs(m.Y - b.Y) < 85)
        {
            b.LastThrow = t;
            TossSnowball(b, m.X);
        }

        b.Timer -= dt;
        b.SnowmanCooldown -= dt;
        b.TreeCooldown -= dt;
        b.VisitCooldown -= dt;
        b.PeerCooldown -= dt;
        b.ZoneCooldown -= dt;
        b.CannonCooldown -= dt;
        b.WallCooldown -= dt;
        VisitNeighbours(b);

        var (busy, rushing) = LookForGifts(b, hasPatch ? 28 : minX, hasPatch ? Size.Width - 28 : maxX);
        if (busy) return;
        if (Cfg.SnowballsEnabled && !rushing && b.CannonCooldown <= 0 && b.Action == BuddyAction.Stroll && Rng.Unit() < .025 && PickCannonTarget(b) is { } target)
        {
            b.CannonCooldown = Rng.Range(16, 26);
            Begin(b, BuddyAction.Idle, 2.8);
            FireCannon(b, target);
            return;
        }

        switch (b.Action)
        {
            case BuddyAction.Stroll:
                Stroll(b, dt, surface, home, rushing);
                break;
            case BuddyAction.Idle:
                b.Body.Y = Math.Abs(Math.Sin(t * 3.2 + (int)b.Kind));
                b.Body.ZRotation = 0;
                if (b.Timer <= 0)
                {
                    if (Rng.Flip()) b.Dir = -b.Dir;
                    b.Speed = Rng.Range(36, 58);
                    Begin(b, BuddyAction.Stroll, Rng.Range(2.5, 5.5));
                }
                break;
            case BuddyAction.ThrowBall:
                b.Body.Y = b.Body.ZRotation = 0;
                if (b.Timer > .45 && b.Timer - dt <= .45) TossSnowball(b, b.X + b.Dir * Rng.Range(100, 210));
                if (b.Timer <= 0) Begin(b, BuddyAction.Stroll, Rng.Range(2.5, 4.5));
                break;
            case BuddyAction.BuildSnowman:
                b.Body.Y = Math.Abs(Math.Sin(t * 12)) * 2.5;
                if (b.Timer > .4 && b.Timer - dt <= .4)
                {
                    var x = Math.Max(minX + 20, Math.Min(maxX - 20, b.X + b.Dir * 24));
                    BuildSnowman(pile, x, hasPatch && b.Zone == 0 ? [15, 11, 8] : [19, 14, 10], false);
                    SpawnBurstParticles(new(x, pile.TopY + 34), true);
                }
                if (b.Timer <= 0) Begin(b, BuddyAction.Stroll, Rng.Range(3, 5.5));
                break;
        }
        b.Node.XScale = b.Dir;
    }

    /// <summary>Greets trees, snowmen and other friends nearby.</summary>
    private void VisitNeighbours(Buddy b)
    {
        if (Cfg.ChristmasTreesEnabled && b.TreeCooldown <= 0
            && trees.Find(o => o.IsStanding && Math.Abs(o.Node.X - b.X) < 30 && Math.Abs(o.Node.Y - b.Y) < 35) is { } tree)
        {
            b.TreeCooldown = Rng.Range(9, 15);
            Face(b, tree.Node.X >= b.X ? 1 : -1);
            Hop(b, 150);
            if (tree.OnTaskbar && Rng.Unit() < .22) PushTree(tree, tree.Anchor < .5 ? -1 : 1); else TriggerTreeTap(tree);
        }
        if (Cfg.SnowballsEnabled && b.VisitCooldown <= 0
            && balls.Find(o => o.Decor is not null && !o.Falling && Math.Abs(o.X - b.X) < 34 && Math.Abs(o.Y - b.Y) < 42) is { } snowman)
        {
            b.VisitCooldown = Rng.Range(10, 16);
            Face(b, snowman.X >= b.X ? 1 : -1);
            Hop(b, 170);
            SpawnBurstParticles(new((b.X + snowman.X) * .5, b.Y + 34), true);
            Jiggle(snowman, 4, .10);
        }
        if (b.PeerCooldown <= 0 && buddies.Find(o => o != b && Math.Abs(o.Y - b.Y) < 25 && Math.Abs(o.X - b.X) < 32) is { } other)
        {
            b.PeerCooldown = Rng.Range(10, 16);
            other.PeerCooldown = Rng.Range(10, 16);
            b.Dir = other.X >= b.X ? 1 : -1;
            other.Dir = -b.Dir;
            SpawnBurstParticles(new((b.X + other.X) * .5, b.Y + 32), true);
            if (Cfg.SnowballsEnabled && Rng.Flip()) TossSnowball(b, other.X + b.Dir * 80);
            else
            {
                Hop(b, 140);
                Hop(other, 140);
            }
        }
    }

    private void Jiggle(Snowball snowman, double lift, double tilt)
    {
        foreach (var part in StackFrom(BaseOf(snowman)))
        {
            part.Node.Run(Motion.Sequence(Motion.MoveBy(0, lift, .12), Motion.MoveBy(0, -lift, .12)));
            part.Decor?.Run(Motion.Sequence(Motion.RotateTo(tilt, .10), Motion.RotateTo(-tilt, .12), Motion.RotateTo(0, .10)));
        }
    }

    /// <summary>Runs to a gift within reach, then hangs it on a tree, gives it to a snowman, shows it off or opens it.</summary>
    private (bool Busy, bool Rushing) LookForGifts(Buddy b, double minX, double maxX)
    {
        for (var i = droppedGifts.Count - 1; i >= 0; i--)
        {
            var g = droppedGifts[i];
            if (!g.Resting || g.Claimed || g.Fading || g.Node.IsHidden) continue;
            var from = g.Node.Position;
            var dx = from.X - b.X;
            if (Math.Abs(from.Y - b.Y) >= 44 || Math.Abs(dx) >= 360 || from.X < minX - 28 || from.X > maxX + 28) continue;
            var atEdge = b.X <= minX + 1.5 && dx < 0 || b.X >= maxX - 1.5 && dx > 0;
            if (Math.Abs(dx) >= 34 && !(atEdge && Math.Abs(dx) < 75))
            {
                b.Action = BuddyAction.Stroll;
                b.Dir = dx >= 0 ? 1 : -1;
                return (false, true);
            }

            var tree = !Cfg.ChristmasTreesEnabled ? null
                : trees.Find(o => AcceptsGift(o, g.Wave) && Math.Abs(o.Node.X - b.X) < 420 && Math.Abs(o.Node.Y - b.Y) < 80);
            if (tree is not null && Rng.Unit() < .80)
            {
                g.Claimed = true;
                droppedGifts.RemoveAt(i);
                Pt to = new(tree.Node.X, tree.Node.Y + 38 * tree.CurrentScale);
                var style = Rng.Int(0, 3);
                g.Node.Run(Motion.Sequence(
                    Motion.Group(Motion.Follow(Lob(from, to, 52), .38, Timing.EaseInEaseOut), Motion.ScaleTo(.5, .38)),
                    Motion.Remove(), Motion.Run(() => HangGift(tree, style, g.Wave))));
                Begin(b, BuddyAction.Stroll, .6);
                Hop(b, 165);
                SpawnBurstParticles(new(b.X, b.Y + 28), true);
                return (true, false);
            }
            var snowman = !Cfg.SnowballsEnabled ? null
                : balls.Find(o => o.Decor is not null && !o.Falling && Math.Abs(o.X - b.X) < 280 && Math.Abs(o.Y - b.Y) < 70);
            var roll = Rng.Unit();
            if (snowman is not null && roll < .38)
            {
                g.Claimed = true;
                droppedGifts.RemoveAt(i);
                Pt to = new(snowman.X, snowman.Y + 18);
                g.Node.Run(Motion.Sequence(
                    Motion.Group(Motion.Follow(Lob(from, to, 46), .42), Motion.ScaleTo(.6, .42)),
                    Motion.Run(() => { SpawnBurstParticles(to, true); Jiggle(snowman, 5, .14); }),
                    Motion.FadeOut(.2), Motion.Remove()));
                Begin(b, BuddyAction.Stroll, .8);
                Hop(b, 160);
            }
            else if (roll < .70)
            {
                // Parades about with the gift overhead until it turns to stars.
                g.Claimed = true;
                droppedGifts.RemoveAt(i);
                g.Node.Position = new(0, 40);
                g.Node.SetScale(.75);
                b.Node.AddChild(g.Node);
                b.Node.Run(Motion.Sequence(
                    Motion.MoveBy(0, 12, .14), Motion.MoveBy(0, -12, .14), Motion.ScaleXTo(-b.Dir, .14),
                    Motion.MoveBy(0, 10, .14), Motion.MoveBy(0, -10, .14), Motion.ScaleXTo(b.Dir, .14)));
                g.Node.Run(Motion.Sequence(
                    Motion.Wait(.85), Motion.Run(() => SpawnBurstParticles(new(b.X, b.Y + 44), true)),
                    Motion.Group(Motion.ScaleTo(1.3, .18), Motion.FadeOut(.18)), Motion.Remove()));
                Begin(b, BuddyAction.Stroll, .9);
            }
            else UnwrapGift(g, b);
            return (true, false);
        }
        return (false, false);
    }

    private static VectorPath Lob(Pt from, Pt to, double lift) =>
        new VectorPath().Move(from).Quad(to.X, to.Y, (from.X + to.X) * .5, Math.Max(from.Y, to.Y) + lift);

    private Pt? PickCannonTarget(Buddy b)
    {
        bool InRange(double x) => Math.Abs(x - b.X) is > 75 and < 560;
        List<Pt> targets = [];
        foreach (var o in trees) if (o.IsStanding && InRange(o.Node.X)) targets.Add(new(o.Node.X, o.Node.Y + 34 * o.CurrentScale));
        foreach (var o in balls) if (o.Decor is not null && !o.Falling && InRange(o.X)) targets.Add(new(o.X, o.Y + 12));
        foreach (var o in buddies) if (o != b && InRange(o.X)) targets.Add(new(o.X, o.Y + 18));
        return targets.Count > 0 ? Rng.Pick(targets) : null;
    }

    private void Stroll(Buddy b, double dt, (Pile Pile, double MinX, double MaxX) surface, double home, bool rushing)
    {
        var (pile, minX, maxX) = surface;
        var hasPatch = onTaskbar && pile == ground;
        if (home != 0 && !rushing) b.Dir = home;
        b.X += b.Dir * (rushing ? Math.Max(92, b.Speed * 1.9) : b.Speed) * dt;
        if (hasPatch) b.X = Math.Max(28, Math.Min(Size.Width - 28, b.X));
        if ((b.X <= minX || b.X >= maxX) && home == 0 && !(rushing && hasPatch))
        {
            var left = b.X <= minX;
            b.X = left ? minX : maxX;
            // Now and then, climb the side of the screen.
            if (!rushing && hasPatch && b.WallCooldown <= 0 && (left ? b.X <= 34 : b.X >= Size.Width - 34) && Rng.Unit() < .45)
            {
                AttachToWall(b, left ? -1 : 1);
                b.ClimbDir = 1;
                return;
            }
            // Or wander into the next patch. On the Mac a ladder joins the Dock to the ground here; a taskbar has no step to climb.
            var next = b.Zone == 0 ? left ? -1 : 1 : left == b.Zone > 0 ? 0 : b.Zone;
            if (!rushing && hasPatch && b.ZoneCooldown <= 0 && next != b.Zone && Rng.Unit() < .78)
            {
                b.Zone = next;
                b.ZoneCooldown = Rng.Range(6, 11);
            }
            else b.Dir = left ? 1 : -1;
        }
        double phase = (int)b.Kind * 1.4, beat = t * (rushing ? 16.5 : 10.5) + phase, dance = MusicIsPlaying ? 1.45 : rushing ? 1.55 : 1;
        b.Body.Y = Math.Abs(Math.Sin(beat)) * 3 * dance;
        b.Body.ZRotation = Math.Sin(beat) * .05 * dance;
        if (pile.Col(b.X) is { } c && pile.H[c] > 4 && (int)(t * 60) % 16 == 0)
        {
            var vx = -b.Dir * Rng.Range(20, 45);
            SpawnClump(new(b.X - b.Dir * 6, b.Y + 3), new(vx, Rng.Range(30, 65)), UnderfootId, discardOnLanding: true);
        }
        if (b.Timer > 0) return;
        var roll = Rng.Unit();
        if (roll < .30 && Cfg.SnowballsEnabled) Begin(b, BuddyAction.ThrowBall, .8);
        else if (roll < .44 && Cfg.SnowballsEnabled && b.SnowmanCooldown <= 0)
        {
            Begin(b, BuddyAction.BuildSnowman, 1);
            b.SnowmanCooldown = 34;
        }
        else Begin(b, BuddyAction.Idle, Rng.Range(1, 2.2));
    }
}
