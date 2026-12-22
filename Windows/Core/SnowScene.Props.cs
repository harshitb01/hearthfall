using System;

namespace Hearthfall;

/// <summary>Something on the desktop that can be clicked, double-clicked or dragged.</summary>
internal interface IProp
{
    Node Node { get; }
}

// Clicking and dragging friends, trees, snowballs and gifts.
internal sealed partial class SnowScene
{
    private (IProp Target, Pt Point, bool Repeated)? pressedProp;
    private (IProp Target, Pt Point, double Time)? lastPropClick;
    private double clock;

    /// <summary>
    /// Clicks normally pass through to whatever is underneath. The scene only takes the pointer while it is over something
    /// that reacts, or while that is being dragged.
    /// </summary>
    private void UpdatePointerCapture(Pt m, bool overPanel, double time)
    {
        clock = time;
        WantsPointer = pressedProp is not null || dragBall is not null || draggedBuddy is not null || draggedTree is not null
            || !overPanel && (Cfg.SnowballsEnabled && BallAt(m) is not null || BuddyAt(m) is not null || GiftAt(m) is not null
                || TreeAt(m) is not null || RecentProp(m, time) is not null);
    }

    private DroppedGift? GiftAt(Pt m)
    {
        for (var i = droppedGifts.Count - 1; i >= 0; i--)
        {
            var g = droppedGifts[i];
            if (!g.Claimed && !g.Fading && !g.Node.IsHidden && (m - g.Node.Position).Length <= 22) return g;
        }
        return null;
    }

    public void PressProp(Pt m) => PressProp(m, clock);

    internal void PressProp(Pt m, double time)
    {
        pressedProp = null;
        if (RecentProp(m, time) is { } again) { pressedProp = (again, m, true); return; }
        lastPropClick = null;
        if (BuddyAt(m) is { } buddy) pressedProp = (buddy, m, false);
        else if (GiftAt(m) is { } gift)
        {
            gift.Claimed = true;
            droppedGifts.Remove(gift);
            var at = gift.Node.Position;
            gift.Node.Run(Motion.Sequence(Motion.Group(Motion.ScaleTo(1.5, .14), Motion.FadeOut(.22)), Motion.Remove()));
            SpawnBurstParticles(new(at.X, at.Y + 10), true);
            ShowPrize(at, 42, 1.2, Motion.Wait(.9));
        }
        else if (TreeAt(m) is { } tree) pressedProp = (tree, m, false);
        else if (Cfg.SnowballsEnabled && BallAt(m) is { } ball) pressedProp = (ball, m, false);
    }

    /// <summary>The prop clicked a moment ago, even if it has hopped away from the pointer since.</summary>
    private IProp? RecentProp(Pt m, double time)
    {
        if (lastPropClick is not { } click) return null;
        if (time - click.Time > DoubleClickSeconds || !IsAvailable(click.Target)) { lastPropClick = null; return null; }
        return (m - click.Point).Length <= 12 ? click.Target : null;
    }

    private bool IsAvailable(IProp prop)
    {
        if (prop.Node.Parent is null || prop.Node.IsHidden) return false;
        return prop switch
        {
            Buddy b => Cfg.BuddiesEnabled && buddies.Contains(b),
            ChristmasTree tree => Cfg.ChristmasTreesEnabled && !tree.Removing && !tree.Falling && trees.Contains(tree),
            Snowball ball => Cfg.SnowballsEnabled && !ball.Falling && !ball.MarkedForRemoval && balls.Contains(ball),
            _ => false,
        };
    }

    private void StartDragging(IProp prop, Pt m)
    {
        switch (prop)
        {
            case Buddy b:
                RemoveParachute(b, false);
                b.WallSide = 0;
                b.WindowPile = null;
                b.Falling = false;
                b.Vx = b.Vy = 0;
                b.Wobble = .50;
                draggedBuddy = b;
                buddyDragTarget = m;
                buddyDragVel = Vec.Zero;
                buddyDragOffset = new Pt(b.X, b.Y) - m;
                break;
            case ChristmasTree tree:
                draggedTree = tree;
                tree.Falling = false;
                treeDragOffset = tree.Node.Position - m;
                break;
            case Snowball ball:
                StartDraggingBall(ball, m);
                break;
        }
    }

    private void StartDraggingBall(Snowball b, Pt m)
    {
        if (b.Below is null && Above(b) is not null) OrderStack(b, 8);   // the base carries the whole snowman
        else
        {
            // Taking an upper ball unstacks everything above it.
            var next = Above(b);
            while (next is { } loose)
            {
                next = Above(loose);
                var vx = Rng.Range(-50, 50);
                loose.Drop(new(vx, Rng.Range(40, 100)));
            }
            RemoveDecor(b);
            b.Below = null;
            b.Node.ZPosition = 8;
        }
        b.Pile = null;
        b.SlideVx = 0;
        b.Dragging = true;
        dragBall = b;
        activeBall = null;
        dragOffset = new Pt(b.X, b.Y) - m;
        dragTarget = m;
        dragVel = Vec.Zero;
    }

    /// <summary>Double-clicking knocks a prop off its perch.</summary>
    private void ClearProp(IProp prop)
    {
        switch (prop)
        {
            case Buddy b:
                var (_, minX, maxX) = SurfaceOf(b);
                RemoveParachute(b, false);
                b.WallSide = 0;
                Face(b, maxX - b.X >= b.X - minX ? 1 : -1);
                Begin(b, BuddyAction.Stroll, 1.3);
                b.LastThrow = t;
                b.Vx = b.Dir * 245;
                b.Vy = 235;
                b.Falling = true;
                b.Wobble = .58;
                SpawnBurstParticles(new(b.X, b.Y + 16), true);
                break;
            case ChristmasTree tree:
                var at = tree.Node.Position;
                double direction = at.X < Size.Width / 2 ? 1 : -1;
                tree.Node.RemoveMotion("treeTap");
                tree.OnTaskbar = false;
                tree.WindowPile = null;
                tree.Falling = true;
                tree.Vx = direction * 235;
                tree.Vy = 155;
                tree.Spin = -direction * 1.4;
                SpawnBurstParticles(new(at.X, at.Y + 8), false);
                break;
            case Snowball ball:
                foreach (var part in StackFrom(BaseOf(ball)))
                {
                    Poof(part);
                    part.Node.Run(Motion.Sequence(Motion.Group(Motion.ScaleTo(.15, .24), Motion.FadeOut(.24)), Motion.Remove()));
                    balls.Remove(part);
                    if (activeBall == part) activeBall = null;
                }
                lastRollMouse = null;
                break;
        }
    }

    public void MovePropPress(Pt m)
    {
        if (pressedProp is { } press)
        {
            if ((m - press.Point).Length < 8) return;
            pressedProp = null;
            lastPropClick = null;
            if (!IsAvailable(press.Target)) return;
            StartDragging(press.Target, press.Point);
        }
        if (draggedBuddy is not null) buddyDragTarget = m;
        else if (draggedTree is { } tree) tree.Node.Position = m + treeDragOffset;
        else dragTarget = m;
    }

    public void ReleaseProp(Pt m) => ReleaseProp(m, clock);

    internal void ReleaseProp(Pt m, double time)
    {
        if (pressedProp is { } press)
        {
            pressedProp = null;
            lastPropClick = null;
            if ((m - press.Point).Length >= 8 || !IsAvailable(press.Target)) return;
            if (press.Repeated) { ClearProp(press.Target); return; }
            lastPropClick = (press.Target, press.Point, time);
            if (press.Target is Buddy b) TriggerBuddyReaction(b);
            else if (press.Target is ChristmasTree tapped) TriggerTreeTap(tapped);
        }
        else if (draggedTree is { } tree)
        {
            draggedTree = null;
            DropTree(tree);
        }
        else if (draggedBuddy is { } b)
        {
            draggedBuddy = null;
            b.Body.ZRotation = 0;
            if ((b.X <= 68 || b.X >= Size.Width - 68) && b.Y > ground.TopY + 60) { AttachToWall(b, b.X < Size.Width * .5 ? -1 : 1); return; }
            // Thrown: it keeps its speed and opens a parachute on the way down.
            b.WindowPile = null;
            b.Falling = true;
            b.Vx = Math.Clamp(buddyDragVel.X * .62, -950, 950);
            b.Vy = Math.Clamp(buddyDragVel.Y * .62, -550, 880);
            b.Wobble = .58;
        }
        else if (dragBall is { } ball)
        {
            dragBall = null;
            ball.Dragging = false;
            if (Above(ball) is null && StackTarget(ball) is { } target)
            {
                ball.Below = target;
                ball.Vel = Vec.Zero;
                OrderStack(BaseOf(ball));
                var stack = StackFrom(BaseOf(ball));
                if (stack.Count == 3) MakeSnowman(stack);
                return;
            }
            OrderStack(ball);
            ball.Drop(new(Math.Clamp(dragVel.X * .5, -600, 600), Math.Clamp(dragVel.Y * .5, -400, 400)), keepStack: true, thrownByPlayer: true);
        }
    }

    private void DropTree(ChristmasTree tree)
    {
        var p = tree.Node.Position;
        if (p.Y <= ground.TopY + 42) { StandOnGround(tree, p.X); return; }
        foreach (var (id, _) in order)
        {
            if (!piles.TryGetValue(id, out var pile) || pile.Width <= 70 || p.X < pile.MinX + 16 || p.X > pile.MinX + pile.Width - 16
                || Math.Abs(p.Y - pile.TopY) >= 28 || pile.Col(p.X) is not { } c || pile.Occ[c]) continue;
            StandOnWindow(tree, pile, p.X);
            return;
        }
        StandOnGround(tree, p.X);
        tree.Falling = true;
        tree.Vx = tree.Vy = tree.Spin = 0;
    }

    /// <summary>Lets go of whatever is held, for example when Windows takes the mouse away mid-drag.</summary>
    public void CancelPress()
    {
        pressedProp = null;
        ReleaseProp(Pt.Zero);
    }
}
