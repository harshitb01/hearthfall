using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearthfall;

/// <summary>An open window in scene coordinates. <paramref name="Host"/> is the size of the screen it mostly sits on.</summary>
internal readonly record struct DesktopWindow(nint Id, Box Frame, Sz Host, bool Maximized = false);

/// <summary>
/// What the desktop looks like right now, front window first. <paramref name="TaskbarTop"/> is how far the taskbar rises above
/// the bottom of the screen: 0 when it is hidden or at another edge.
/// </summary>
internal sealed record DesktopSnapshot(IReadOnlyList<DesktopWindow> Windows, double TaskbarTop);

/// <summary>
/// The falling snow, drifts, snowballs and snowmen. This is a direct port of the Mac scene; the Festive, Buddies and
/// Props files hold the other parts of the same class.
///
/// On the Mac, snow lands on the Dock and on the ground around it. A Windows taskbar covers the whole bottom edge, so there
/// is a single ground here: the taskbar's top edge while it shows, and the bottom of the screen otherwise.
/// </summary>
internal sealed partial class SnowScene : Stage
{
    // Window handles are never negative on Windows, so these cannot clash with one.
    private const nint GroundId = -4, LooseId = -3;
    /// <summary>Snow kicked up by friends and trees. On a taskbar it starts out clear of the drift.</summary>
    private nint UnderfootId => onTaskbar ? GroundId : LooseId;

    private readonly List<Flake> flakes = [];
    private readonly Stack<Flake> pool = [];
    private int activeClumps;
    private readonly Dictionary<nint, Pile> piles = [];
    private List<(nint Id, Box Rect)> order = [];
    private Pile ground;
    /// <summary>The ground is currently the top of the taskbar.</summary>
    private bool onTaskbar;
    /// <summary>Average depth that would have fallen on bare ground since the last sweep.</summary>
    private double snowSinceSweep;
    private readonly Texture flakeTexture = SnowTextures.Flake(), softSnowTexture = SnowTextures.Flake(true), clumpTexture = SnowTextures.Clump();
    private readonly Texture ballTexture = SnowTextures.Snowball(), speckTexture = SnowTextures.Specks(), glowTexture = SnowTextures.Glow();
    private double lastTime, pollElapsed, t;
    private readonly Node world = new();
    private readonly WeatherEffects weatherEffects = new() { ZPosition = 3 };
    private readonly List<Snowball> balls = [];
    private Snowball? activeBall, dragBall;
    private Pt? lastRollMouse;
    private Pt dragTarget, dragOffset;
    private Vec dragVel;
    private double spaceGraceUntil, cleanupCheckElapsed;
    private bool hasFullscreenApp;

    public readonly FrostEffect Frost = new();
    public bool SnowfallEnabled = true;
    public Weather Weather { get; private set; }

    // Supplied by the app.
    public Func<DesktopSnapshot>? ReadDesktop;
    public Func<Pt>? ReadPointer;
    public Func<bool>? PointerIsPressed, PointerIsOverPanel;
    public Action<bool>? FullscreenChanged;
    public Action? RingBells, PlayArrival;
    public bool MusicIsPlaying;
    public double DoubleClickSeconds = .5;
    /// <summary>Space kept clear above the string lights, for a taskbar at the top of the screen.</summary>
    public double TopInset;

    /// <summary>True while the pointer is over something in the scene that can be clicked or dragged.</summary>
    public bool WantsPointer { get; private set; }

    public SnowScene(Sz size, Weather weather = Weather.Snow) : base(size)
    {
        Weather = weather;
        GarlandStage = new(size);
        GarlandStage.AddChild(garland);
        NightSky = new(size);
        NightSky.AddChild(nightSky);
        LayoutNightSky();
        AddChild(world);
        AddChild(weatherEffects);
        world.AddChild(treeRoot);
        AddChild(Frost);
        Frost.Layout(size);
        ground = MakeGround(0);
        RebuildGarlands();
        SetupBuddiesIfNeeded();
        RebuildTrees();
        if (weather == Weather.Snow)
            for (var i = 0; i < Cfg.EffectiveTargetFlakes; i++) SpawnFlake(Rng.Range(0, size.Height));
    }

    public void Resize(Sz size)
    {
        if (size == Size) return;
        Size = GarlandStage.Size = NightSky.Size = size;
        Frost.Layout(size);
        LayoutNightSky();
        foreach (var b in balls) if (b.Pile == ground) b.Drop(Vec.Zero);
        ground.Remove();
        ground = MakeGround(ground.TopY);
        RebuildGarlands();
        RebuildTrees();
        weatherEffects.Reset();
    }

    /// <summary>
    /// Every window changes at once when switching virtual desktops. That must not look like windows closing or being dragged.
    /// </summary>
    public void NoteDesktopSwitch()
    {
        spaceGraceUntil = t + 1;
        pollElapsed = Cfg.PollInterval;
    }

    public void SetWeather(Weather selection)
    {
        if (Weather == selection) return;
        Weather = selection;
        weatherEffects.Reset();
        if (selection == Weather.Snow) return;
        for (var i = flakes.Count - 1; i >= 0; i--) if (!flakes[i].IsClump) Recycle(i);
    }

    private Pile MakeGround(double top) => new(0, top, Size.Width, Cfg.GroundPileMax, world) { AllowMoundGrowth = true };

    public void ClearAll()
    {
        while (flakes.Count > 0) Recycle(flakes.Count - 1);
        weatherEffects.Reset();
        foreach (var sweeper in sweepers)
        {
            sweeper.Node.RemoveAllMotions();
            sweeper.Node.RemoveFromParent();
        }
        sweepers.Clear();
        cleanupActive = false;
        cleanupGraceUntil = t;
        reindeer?.RemoveAllMotions();
        reindeer?.RemoveFromParent();
        reindeer = null;
        foreach (var gift in droppedGifts)
        {
            gift.Node.RemoveAllMotions();
            gift.Node.RemoveFromParent();
        }
        droppedGifts.Clear();
        activeBall = null;
        lastRollMouse = null;
        dragBall = null;
        pressedProp = null;
        lastPropClick = null;
        foreach (var b in balls)
        {
            RemoveDecor(b);
            b.Node.RemoveFromParent();
        }
        balls.Clear();
        foreach (var p in AllPiles()) { p.Clear(); p.Redraw(); }
    }

    private IEnumerable<Pile> AllPiles() => piles.Values.Append(ground);

    /// <summary>With taskbar snow turned off, flakes fall behind the bar. Everything else can still stand on it.</summary>
    private bool GroundIsBare => onTaskbar && !Cfg.SnowOnTaskbar;

    // ---- Flakes ----

    private Flake Obtain()
    {
        var f = pool.Count > 0 ? pool.Pop() : new Flake(flakeTexture);
        world.AddChild(f.Node);
        flakes.Add(f);
        return f;
    }

    private void Recycle(int i)
    {
        var f = flakes[i];
        if (f.IsClump) activeClumps--;
        f.Node.RemoveFromParent();
        flakes[i] = flakes[^1];
        flakes.RemoveAt(flakes.Count - 1);
        pool.Push(f);
    }

    private void SpawnFlake(double? y = null, bool burst = false)
    {
        var f = Obtain();
        var r = Rng.Unit();
        var li = r < .44 ? 0 : r < .91 ? 1 : 2;
        var layer = SnowLayer.All[li];
        f.InFront = li == 2 || li == 0 && Rng.Unit() < Cfg.InFrontFraction;
        f.IsClump = false;
        f.IgnoreId = -1;
        f.CanSettle = false;
        f.SettleBelowY = double.MaxValue;
        f.DiscardOnLanding = false;
        f.Size = Rng.Range(layer.Size);
        var speedUp = burst ? Rng.Range(1.15, 1.55) : 1;
        var vx = burst ? Rng.Range(-35, 35) : 0;
        f.Vel = new(vx, -Rng.Range(layer.Speed) * Cfg.FallSpeed * speedUp);
        f.SwayAmp = Rng.Range(layer.Sway);
        f.SwayFreq = Rng.Range(.6, 1.6);
        f.Phase = Rng.Range(0, 6.28);
        f.WindFactor = layer.Wind;
        f.NearCamera = li == 2;
        f.Node.Texture = li switch { 0 => flakeTexture, 1 => clumpTexture, _ => softSnowTexture };
        f.Node.ZRotation = Rng.Range(0, 2 * Math.PI);
        f.Spin = Rng.Range(-1.9, 1.9);
        f.BaseAlpha = Rng.Range(layer.Alpha);
        f.BaseVisualSize = f.Size * Rng.Range(layer.VisualScale);
        f.Node.ZPosition = layer.Z;
        var top = y ?? Size.Height + Rng.Range(2, 30);
        f.Node.Position = new(Rng.Range(-40, Size.Width + 40), top);
        StyleSnowflake(f);
    }

    private int ClumpBudget => Math.Max(0, (Cfg.SaveBattery ? 320 : Cfg.MaxClumps) - activeClumps);

    private void SpawnClump(Pt at, Vec vel, nint source, bool canSettle = false, double settleBelowY = double.MaxValue,
                            bool discardOnLanding = false, double snowLoad = 3.6)
    {
        if (ClumpBudget <= 0) return;
        var f = Obtain();
        activeClumps++;
        f.IsClump = true;
        f.Node.Texture = clumpTexture;
        f.Node.ZRotation = Rng.Range(0, 2 * Math.PI);
        f.Spin = Rng.Range(-8, 8);
        f.SnowLoad = snowLoad;
        f.Rebounds = 0;
        f.InFront = false;
        f.Size = discardOnLanding ? Rng.Range(1.8, 5) : Math.Min(13, 4 + Math.Sqrt(snowLoad) * Rng.Range(.85, 1.6));
        f.Vel = vel;
        f.IgnoreId = source;
        f.IgnoreUntil = t + .35;
        f.CanSettle = canSettle;
        f.SettleBelowY = settleBelowY;
        f.DiscardOnLanding = discardOnLanding;
        f.Node.Alpha = discardOnLanding ? Rng.Range(.32, .74) : Rng.Range(.85, 1);
        var width = f.Size * Rng.Range(.68, 1.26);
        f.Node.Size = new(width, f.Size * Rng.Range(.55, 1.03));
        f.Node.ZPosition = 6;
        f.Node.Position = at;
    }

    /// <summary>Throws some or all of a drift into the air as clumps.</summary>
    private void Release(Pile p, Vec vel, nint id, double fraction = 1)
    {
        Vec fling = new(Math.Clamp(vel.X * .65, -540, 540), Math.Clamp(vel.Y * .6, -240, 400));
        foreach (var b in balls)
        {
            if (b.Pile != p || fraction < .6 && !(b.R < 12 && Math.Abs(fling.X) > 145)) continue;
            var x = fling.X * .62 + Rng.Range(-25, 25);
            b.Drop(new(x, fling.Y * .45 + Rng.Range(16, 48)), keepStack: true);
        }
        var budget = Math.Min(Cfg.SaveBattery ? 64 : 150, ClumpBudget);
        if (budget > 0)
        {
            var span = Math.Max(2, (p.Count + budget - 1) / budget);
            for (var start = 0; start < p.Count; start += span)
            {
                var end = Math.Min(p.Count, start + span);
                var share = Math.Min(1, fraction * (fraction == 1 ? 1 : Rng.Range(.45, 1.50)));
                double load = 0, weightedX = 0, weightedY = 0;
                for (var c = start; c < end; c++)
                {
                    if (p.Occ[c]) continue;
                    var take = p.H[c] * share;
                    load += take;
                    weightedX += p.ColX(c) * take;
                    weightedY += (p.H[c] - take * .5) * take;
                }
                if (load <= .36) continue;
                for (var c = start; c < end; c++) if (!p.Occ[c]) p.H[c] *= 1 - share;
                p.Dirty = true;
                Pt origin = new(weightedX / load, p.TopY + weightedY / load);
                var dx = fling.X + Rng.Range(-65, 65);
                SpawnClump(origin, new(dx, fling.Y + Rng.Range(-28, 77)), id, true, p.TopY, snowLoad: load);
            }
        }
        if (fraction == 1) p.Clear();
    }

    // ---- Per-frame update ----

    protected override void Update(double currentTime)
    {
        if (lastTime == 0) lastTime = currentTime;
        var dt = Math.Min(currentTime - lastTime, 1 / 20.0);
        lastTime = currentTime;
        t += dt;
        pollElapsed += dt;
        if (pollElapsed >= Cfg.PollInterval)
        {
            PollDesktop(pollElapsed);
            pollElapsed = 0;
        }
        var mouse = ReadPointer?.Invoke() ?? new(-1000, -1000);
        if (Frost.IsEnabled) Frost.Brush(mouse);
        if (SnowfallEnabled) weatherEffects.Step(dt, t, Size, Weather);
        StepGarlands(dt, mouse);
        StepFlakes(dt);
        StepSantaGifts(dt);
        StepTrees(dt);
        StepBuddies(dt, mouse);
        StepMeteor(dt);
        StepTaskbarHoverShake(mouse);
        var overPanel = PointerIsOverPanel?.Invoke() ?? false;
        if (Cfg.SnowballsEnabled)
        {
            if (dragBall is { } b)
            {
                lastRollMouse = null;
                StepDrag(b, dt);
            }
            else UpdateRolling(dt, mouse, !overPanel && !(PointerIsPressed?.Invoke() ?? false));
        }
        else
        {
            dragBall = null;
            activeBall = null;
            lastRollMouse = null;
        }
        StepBalls(dt);
        UpdatePointerCapture(mouse, overPanel, currentTime);
        if (cleanupActive) { StepCleanup(dt); return; }
        cleanupCheckElapsed += dt;
        if (cleanupCheckElapsed < 1) return;
        cleanupCheckElapsed = 0;
        // Sweep when the ground fills up, or a fixed time after the last sweep.
        if (Cfg.AutoClear && (IsGroundFull || t - lastSweepTime >= Cfg.SweepInterval)) StartCleanup();
        if (!cleanupActive && reindeer is null && t - lastReindeerTime >= Cfg.ReindeerInterval) StartReindeer();
    }

    // ---- Snowmen ----

    /// <summary>The visible, resting snowball under a point, top of a stack first.</summary>
    private Snowball? BallAt(Pt m)
    {
        Snowball? best = null;
        foreach (var b in balls)
        {
            if (b.Falling || b.Node.IsHidden) continue;
            double dx = m.X - b.X, dy = m.Y - b.Y, reach = b.R + 2;
            if (dx * dx + dy * dy <= reach * reach && (best is null || b.Y > best.Y)) best = b;
        }
        return best;
    }

    private Snowball? Above(Snowball b) => balls.Find(x => x.Below == b);

    private static Snowball BaseOf(Snowball b)
    {
        while (b.Below is { } under) b = under;
        return b;
    }

    /// <summary>Balls in a stack from the bottom up.</summary>
    private List<Snowball> StackFrom(Snowball bottom)
    {
        List<Snowball> stack = [bottom];
        while (stack.Count < 10 && Above(stack[^1]) is { } next) stack.Add(next);
        return stack;
    }

    private void OrderStack(Snowball from, double z = 6.5)
    {
        var i = 0;
        foreach (var x in StackFrom(from)) x.Node.ZPosition = z + i++ * .3;
    }

    private void StepDrag(Snowball b, double dt)
    {
        var target = dragTarget + dragOffset;
        if (dt > 0)
        {
            double vx = (target.X - b.X) / dt, vy = (target.Y - b.Y) / dt;
            // Smoothing that feels the same at any frame rate.
            var blend = 1 - Math.Pow(.7, dt * 60);
            dragVel = new(dragVel.X * (1 - blend) + vx * blend, dragVel.Y * (1 - blend) + vy * blend);
        }
        b.Specks.ZRotation -= (target.X - b.X) / b.R;
        b.X = target.X;
        b.Y = target.Y;
    }

    /// <summary>A ball let go just above another one is stacked on it, unless that is already a full snowman.</summary>
    private Snowball? StackTarget(Snowball b)
    {
        Snowball? best = null;
        var bestDistance = double.MaxValue;
        foreach (var c in balls)
        {
            if (c == b || c.Falling || c.Dragging || c.Node.IsHidden) continue;
            if (Above(c) is not null || StackFrom(BaseOf(c)).Count >= 3) continue;
            double dx = Math.Abs(b.X - c.X), dy = b.Y - c.Y;
            if (dx >= c.R * .9 + b.R * .3 || dy <= 0 || dy >= c.R + b.R + 30) continue;
            if (dx < bestDistance) { best = c; bestDistance = dx; }
        }
        return best;
    }

    private void RemoveDecor(Snowball stackOf)
    {
        foreach (var x in StackFrom(BaseOf(stackOf)))
        {
            x.Decor?.RemoveFromParent();
            x.Decor = null;
        }
    }

    /// <summary>Three stacked balls become a snowman: face, scarf and hat on the head, buttons and stick arms on the body.</summary>
    private void MakeSnowman(List<Snowball> stack)
    {
        Snowball body = stack[1], head = stack[2];
        RemoveDecor(head);
        var decor = MakeSnowmanHead(head.R);
        head.Node.AddChild(decor);
        head.Decor = decor;
        Stats.AddSnowman();
        decor = MakeSnowmanBody(body.R);
        body.Node.AddChild(decor);
        body.Decor = decor;
    }

    internal static Node MakeSnowmanHead(double r)
    {
        var h = new Node { ZPosition = .5 };
        foreach (var sx in new[] { -1, 1 })
            h.AddChild(new ShapeNode(VectorPath.Circle(Math.Max(1, r * .09)), Ink.CalGray(.08)) { Position = new(sx * r * .3, r * .22) });
        h.AddChild(new ShapeNode(new VectorPath().Move(r * .02, r * .06).Line(r * .75, -r * .04).Line(r * .02, -r * .12).Close(), Ink.Cal(.96, .52, .13)));
        for (var k = 0; k < 5; k++)
        {
            var a = Math.PI * (1.2 + .15 * k);
            h.AddChild(new ShapeNode(VectorPath.Circle(Math.Max(.7, r * .05)), Ink.CalGray(.1)) { Position = new(Math.Cos(a) * r * .42, Math.Sin(a) * r * .42 - r * .05) });
        }
        var red = Ink.Cal(.82, .16, .18);
        h.AddChild(new ShapeNode(VectorPath.Rounded(new(-r * .85, -r * .98, r * 1.7, r * .3), r * .12), red));
        h.AddChild(new ShapeNode(VectorPath.Rounded(new(r * .3, -r * 1.55, r * .28, r * .7), r * .08), red) { ZRotation = -.15 });

        // Cute little top hat
        var dark = Ink.CalGray(.14);
        h.AddChild(new ShapeNode(VectorPath.Rounded(Box.Centered(r * 1.55, Math.Max(2.2, r * .22)), r * .08), dark) { Y = r * .88 });
        h.AddChild(new ShapeNode(VectorPath.Rounded(Box.Centered(r, r * .85), r * .1), dark) { Y = r * 1.32 });
        h.AddChild(new ShapeNode(VectorPath.Rect(Box.Centered(r * 1.02, Math.Max(1.6, r * .18))), red) { Y = r * 1.03 });
        return h;
    }

    internal static Node MakeSnowmanBody(double r)
    {
        var decor = new Node { ZPosition = .5 };
        for (var k = 0; k < 3; k++)
            decor.AddChild(new ShapeNode(VectorPath.Circle(Math.Max(.8, r * .07)), Ink.CalGray(.08)) { Y = r * (.35 - .33 * k) });
        foreach (var sx in new[] { -1, 1 })
            decor.AddChild(new ShapeNode(new VectorPath()
                .Move(sx * r * .85, r * .15).Line(sx * r * 1.75, r * .65)
                .Move(sx * r * 1.4, r * .45).Line(sx * r * 1.55, r * .85))
            { Stroke = Ink.Cal(.42, .28, .16), LineWidth = Math.Max(1.2, r * .09), LineCap = Cap.Round });
        return decor;
    }

    // ---- Rolling snowballs ----

    private static bool IsOverSnow(Pile p, Pt m) =>
        p.Col(m.X) is { } c && !p.Occ[c] && m.Y >= p.TopY - 6 && m.Y <= p.TopY + p.H[c] + 14;

    /// <summary>The snow under the pointer: the taskbar first, then windows front to back, then the ground.</summary>
    private Pile? SurfaceUnderPointer(Pt m)
    {
        // Hovering over a ball counts as hovering over its snow. Otherwise a big ball stops rolling as soon as the
        // pointer rises above the thin snow band.
        foreach (var b in balls)
        {
            if (b.Falling || b.Dragging || b.Node.IsHidden || b.Below is not null) continue;
            if (b.Pile is not { } p || Math.Abs(m.X - b.X) >= b.R + 8) continue;
            if (m.Y >= p.TopY - 6 && m.Y <= b.Y + b.R + 8) return p;
        }
        if (onTaskbar)
        {
            if (IsOverSnow(ground, m)) return ground;
            if (m.Y < ground.TopY) return null;
        }
        foreach (var (id, rect) in order)
        {
            if (piles.TryGetValue(id, out var p) && IsOverSnow(p, m)) return p;
            if (rect.Contains(m)) return null;
        }
        return IsOverSnow(ground, m) ? ground : null;
    }

    private void UpdateRolling(double dt, Pt m, bool engaged)
    {
        if (!engaged)
        {
            activeBall = null;
            lastRollMouse = null;
            return;
        }
        var previous = lastRollMouse ?? m;
        lastRollMouse = m;
        if (dt <= 0) return;

        if (activeBall is { Falling: false, Pile: { } resting } rolling && !rolling.Node.IsHidden && Above(rolling) is null
            && Math.Abs(m.Y - resting.TopY) < Math.Max(42, rolling.Y - resting.TopY + rolling.R + 14))
        {
            // Keep pushing past the rim so the ball can roll off the ledge.
            RollTowardPointer(rolling, resting, m.X, dt);
            return;
        }
        activeBall = null;

        double dx = m.X - previous.X, dy = m.Y - previous.Y;
        if (Math.Abs(dx) < Math.Max(.1, Math.Abs(dy))) return;

        // A fast sweep can cross a snow patch between two pointer samples.
        var steps = Math.Clamp((int)Math.Ceiling(Math.Abs(dx) / Cfg.ColW), 1, 32);
        for (var step = 0; step <= steps; step++)
        {
            var progress = (double)step / steps;
            Pt point = new(previous.X + dx * progress, previous.Y + dy * progress);
            if (SurfaceUnderPointer(point) is not { } pile) continue;
            if (balls.Find(b => !b.Falling && !b.Dragging && !b.Node.IsHidden && b.Pile == pile && Math.Abs(b.X - point.X) < b.R + 10) is { } found)
            {
                if (Above(found) is not null) return;
                activeBall = found;
                RollTowardPointer(found, pile, m.X, dt);
                return;
            }
            if (pile.Col(point.X) is not { } column || pile.Occ[column] || pile.H[column] <= .5) continue;
            var ball = new Snowball(ballTexture, speckTexture) { X = point.X, Pile = pile };
            ball.Y = pile.Surface(column) + ball.R;
            ball.Layout();
            world.AddChild(ball.Node);
            balls.Add(ball);
            activeBall = ball;
            TrimBalls();
            RollTowardPointer(ball, pile, m.X, dt);
            return;
        }
    }

    private void RollTowardPointer(Snowball b, Pile p, double x, double dt)
    {
        var oldX = b.X;
        var margin = p == ground ? b.R : -2;
        var target = Math.Min(Math.Max(x, p.MinX + margin), p.MinX + p.Width - margin);
        var rollX = oldX + (target - oldX) * (1 - Math.Exp(-42 * dt));
        var moved = rollX - oldX;
        var speed = Math.Clamp(moved / dt, -320, 320);
        b.SlideVx += (speed - b.SlideVx) * (1 - Math.Exp(-24 * dt));
        if (Math.Abs(moved) > .01)
        {
            Roll(b, p, rollX);
            if (b.Falling) return;
            if (Math.Abs(b.X - oldX) > .01) Push(b, oldX, moved > 0 ? 1 : -1, p);
        }
        if (p != ground && p.Col(b.X) is null)
        {
            activeBall = null;
            b.Drop(new(b.SlideVx + (b.X < p.MinX ? -35 : 35), 8), keepStack: true);
        }
    }

    /// <summary>Rolls across the snow, growing the ball up to its maximum radius.</summary>
    private void Roll(Snowball b, Pile p, double targetX)
    {
        var travel = targetX - b.X;
        if (Math.Abs(travel) <= .01) return;
        var contact = RollingBuddyContact(b, p, travel);
        var newX = contact?.X ?? targetX;
        var moved = newX - b.X;
        double collected = 0, from = Math.Min(b.X, newX) - b.R * .8, to = Math.Max(b.X, newX) + b.R * .8;
        var share = 1 - Math.Exp(-.42 * Math.Abs(moved) / b.R);
        if (p.Col(Math.Max(from, p.MinX)) is { } c0 && p.Col(Math.Min(to, p.MinX + p.Width - .01)) is { } c1)
            for (var c = c0; c <= c1; c++)
            {
                if (p.Occ[c]) continue;
                var take = p.H[c] * share;
                p.H[c] -= take;
                collected += take;
            }
        if (collected > 0)
        {
            p.Dirty = true;
            // The ball's area grows by the area of snow it picked up.
            var area = Math.PI * b.R * b.R + collected * Cfg.ColW;
            b.R = Math.Min(Cfg.BallMaxRadius, Math.Sqrt(area / Math.PI));
        }
        if (collected > .7 && Math.Abs(moved) > 2 && p.Col(newX) is { } landed)
        {
            var vx = Rng.Range(-24, 24);
            SpawnClump(new(newX, p.Surface(landed)), new(vx, Rng.Range(32, 69)), LooseId, discardOnLanding: true);
        }
        b.X = newX;
        b.Specks.ZRotation -= moved / b.R;
        if (contact is { } hit) ReactToRolledSnowball(hit.Buddy, b, p, travel > 0 ? 1 : -1);
    }

    /// <summary>
    /// A moving ball pushes any ball it touches, which can push the next one. A ball pushed past the end of a surface falls off.
    /// </summary>
    private void Push(Snowball b, double oldX, double dir, Pile p)
    {
        // Look ahead of where the pusher was: after a fast move it may already have jumped past a ball.
        var ahead = balls.Where(o => o != b && !o.Falling && !o.Dragging && o.Below is null && o.Pile == p && (o.X - oldX) * dir > 0)
            .OrderBy(o => Math.Abs(o.X - oldX)).ToList();
        var pusher = b;
        foreach (var o in ahead)
        {
            var need = pusher.X + dir * (pusher.R + o.R);
            if ((need - o.X) * dir <= 0) break;
            var margin = p == ground ? o.R : 0;
            if (need < p.MinX + margin || need > p.MinX + p.Width - margin)
            {
                o.X = need;
                o.Drop(new(dir * 140, 25), keepStack: true);
            }
            else
            {
                Roll(o, p, need);
                if (o.Falling) break;
            }
            pusher = o;
        }
    }

    private void TrimBalls()
    {
        while (balls.Count > Cfg.MaxBalls)
        {
            var i = balls.FindIndex(b => !b.Falling && !b.Dragging && b.Decor is null && b != activeBall);
            if (i < 0) return;
            balls[i].Node.RemoveFromParent();
            balls.RemoveAt(i);
        }
    }

    private void ShatterStack(Snowball baseBall, Pile p)
    {
        var stack = StackFrom(BaseOf(baseBall));
        RemoveDecor(baseBall);
        for (var i = 0; i < stack.Count; i++)
        {
            var part = stack[i];
            if (i == 0) Splat(part, p); else Poof(part);
            part.Below = null;
            part.Pile = null;
            if (part != baseBall) part.MarkedForRemoval = true;
        }
    }

    private void StepBalls(double dt)
    {
        var settle = 1 - Math.Exp(-32 * dt);
        for (var i = balls.Count - 1; i >= 0; i--)
        {
            if (i >= balls.Count) continue;
            var b = balls[i];
            if (b.MarkedForRemoval)
            {
                b.Node.RemoveFromParent();
                balls.RemoveAt(i);
                continue;
            }
            var gone = false;
            if (b.Falling)
            {
                if (StepFallingBall(b, dt, ref gone)) { b.Layout(); continue; }
            }
            else if (b.Dragging) { /* StepDrag sets the position. */ }
            else if (b.Below is { } under)
            {
                if (!balls.Contains(under)) b.Drop(Vec.Zero);
                else
                {
                    b.X = under.X;
                    b.Y = under.Y + under.R + b.R * .82;
                    b.Node.IsHidden = under.Node.IsHidden;
                }
            }
            else if (b.Pile is { } p) StepRestingBall(b, p, dt, settle);
            else b.Drop(Vec.Zero);   // lost its support
            if (gone)
            {
                b.Node.RemoveFromParent();
                balls.Remove(b);
            }
            else b.Layout();
        }
        // Upper snowman balls whose base shattered this frame.
        for (var j = balls.Count - 1; j >= 0; j--)
        {
            if (!balls[j].MarkedForRemoval) continue;
            balls[j].Node.RemoveFromParent();
            balls.RemoveAt(j);
        }
        // Place upper tiers from the bottom up so they never trail a moving base by a frame.
        foreach (var bottom in balls)
        {
            if (bottom.Below is not null) continue;
            var current = bottom;
            while (Above(current) is { } next)
            {
                next.X = current.X;
                next.Y = current.Y + current.R + next.R * .82;
                next.Node.IsHidden = current.Node.IsHidden;
                next.Layout();
                current = next;
            }
        }
    }

    /// <summary>Returns true when a buddy caught or deflected the ball, which ends its step.</summary>
    private bool StepFallingBall(Snowball b, double dt, ref bool gone)
    {
        if ((b.BurstOnLand || b.Shooter is not null) && b.Decor is not null)
        {
            b.Decor.RemoveFromParent();
            b.Decor = null;
        }
        b.Node.ZPosition = 6.5;
        Pt previous = new(b.X, b.Y);
        b.Vel = b.Vel with { Y = b.Vel.Y - Cfg.Gravity * dt };
        b.X += b.Vel.X * dt;
        b.Y += b.Vel.Y * dt;
        if (b.Decor is null && Above(b) is null) b.Specks.ZRotation -= b.Vel.X * dt / b.R;
        var landing = b.Vel.Y < 0 ? SnowContact(new(previous.X, previous.Y - b.R), new(b.X, b.Y - b.R)) : null;
        if (b.ThrownByPlayer && b.Vel.Y < 0 && b.Decor is null && Above(b) is null)
        {
            var end = landing is { } l ? new Pt(l.X, l.Pile.Surface(l.Col) + b.R) : new(b.X, b.Y);
            if (ThrownBuddyContact(previous, end, b.R) is { } contact && ReactToThrownSnowball(contact.Buddy, b, contact.Point)) return true;
        }
        if (landing is { } hit)
        {
            var p = hit.Pile;
            b.ThrownByPlayer = false;
            var surface = p.Surface(hit.Col);
            var fall = b.DropStartY - (surface + b.R);
            b.X = hit.X;
            b.Y = surface + b.R;
            var shatter = b.BurstOnLand || b.Shooter is not null
                || p == ground && (onTaskbar ? fall > 95 || Math.Abs(b.Vel.Y) > 250 : fall > 150 || Math.Abs(b.Vel.Y) > 550);
            if (shatter)
            {
                ShatterStack(b, p);
                gone = true;
            }
            else if (Above(b) is null && b.Decor is null && StackTarget(b) is { } target && Math.Abs(target.Y - (p.TopY + target.R)) < 60)
            {
                // Rolled off a higher window straight onto another resting ball.
                b.Falling = false;
                b.Pile = null;
                b.Below = target;
                b.Vel = Vec.Zero;
                OrderStack(BaseOf(b));
                var stack = StackFrom(BaseOf(b));
                if (stack.Count == 3) MakeSnowman(stack);
            }
            else
            {
                b.Falling = false;
                b.Pile = p;
                b.SlideVx = Math.Clamp(b.Vel.X * .42, -170, 170);
                b.Vel = Vec.Zero;
                b.Y = surface + b.R - .5;
                OrderStack(b);
                for (var k = 0; k < 5; k++)
                {
                    Pt at = new(b.X + Rng.Range(-b.R, b.R), p.TopY + 2);
                    var vx = Rng.Range(-70, 70);
                    SpawnClump(at, new(vx, Rng.Range(30, 100)), LooseId, discardOnLanding: true);
                }
            }
        }
        else if (b.Shooter is not null && Cfg.ChristmasTreesEnabled && TreeAt(new(b.X, b.Y)) is { } tree)
        {
            TriggerTreeTap(tree);
            Poof(b);
            gone = true;
        }
        else if (b.Shooter is not null && balls.Find(o => o != b && !o.Falling && o.Decor is not null && Hypot(b.X - o.X, b.Y - o.Y) < o.R + b.R + 4) is { } snowman)
        {
            foreach (var part in StackFrom(BaseOf(snowman)))
            {
                RemoveDecor(part);
                var vx = Rng.Range(-120, 120);
                part.Drop(new(vx, Rng.Range(90, 210)), burst: true);
            }
            Poof(b);
            gone = true;
        }
        else if (b.Shooter is not null && buddies.Find(o => o != b.Shooter && !o.Falling && o.WallSide == 0 && t - o.LastShotTime > .7
            && Math.Abs(b.X - o.X) < 22 && Math.Abs(b.Y - (o.Y + 18)) < 26) is { } buddy)
        {
            buddy.Vy = 200;
            buddy.Falling = true;
            SpawnBurstParticles(new(buddy.X, buddy.Y + 30), false);
            Poof(b);
            gone = true;
        }
        else if (b.Y < -b.R * 2 || b.X < -100 || b.X > Size.Width + 100) gone = true;
        return false;
    }

    private void StepRestingBall(Snowball b, Pile p, double dt, double settle)
    {
        if (b != activeBall)
        {
            if (Math.Abs(b.SlideVx) > 2)
            {
                double oldX = b.X, nextX = oldX + b.SlideVx * dt;
                if (Above(b) is null)
                {
                    Roll(b, p, nextX);
                    if (!b.Falling && Math.Abs(b.X - oldX) > .01) Push(b, oldX, b.SlideVx > 0 ? 1 : -1, p);
                }
                else b.X = nextX;
                b.SlideVx *= Math.Exp(-5.6 * dt);
            }
            else b.SlideVx = 0;
        }
        if (b.Falling) return;
        if (p != ground && p.Col(b.X) is null)
        {
            // Rolled past the edge of a window or the taskbar onto whatever is below.
            b.Drop(new(b.SlideVx, 5), keepStack: true);
            return;
        }
        if (p == ground) b.X = Math.Min(Math.Max(b.X, p.MinX + b.R), p.MinX + p.Width - b.R);
        if (p.Col(b.X) is { } c)
        {
            b.Node.IsHidden = p.Occ[c];
            var contactY = p.Surface(c) + b.R - Math.Min(p.H[c], b.R * .36) - .5;
            b.Y += (contactY - b.Y) * settle;
        }
        else b.Node.IsHidden = true;
    }

    internal static double Hypot(double x, double y) => Math.Sqrt(x * x + y * y);

    private Pile? LandingSurface(double x, double top, double bottom) => SnowContact(new(x, top), new(x, bottom))?.Pile;

    /// <summary>The first surface crossed while moving down from one point to another.</summary>
    private (Pile Pile, int Col, double X)? SnowContact(Pt start, Pt end, bool includeWindows = true, nint? ignoring = null, double below = double.MaxValue)
    {
        var drop = start.Y - end.Y;
        if (drop <= 0) return null;
        double dx = end.X - start.X, minX = Math.Min(start.X, end.X), maxX = Math.Max(start.X, end.X), highest = end.Y;
        (Pile, int, double)? hit = null;

        void Check(Pile p, nint id)
        {
            if (ignoring == id || p.TopY >= below - .5 || p.TopY > start.Y) return;
            if (p.Col(Math.Max(minX, p.MinX)) is not { } first || p.Col(Math.Min(maxX, Math.BitDecrement(p.MinX + p.Width))) is not { } last) return;
            for (var c = first; c <= last; c++)
            {
                if (p.Occ[c]) continue;
                var surface = p.Surface(c);
                if (surface <= highest || surface > start.Y) continue;
                var x = start.X + dx * ((start.Y - surface) / drop);
                if (p.Col(x) != c) continue;
                highest = surface;
                hit = (p, c, x);
            }
        }

        if (includeWindows)
            foreach (var (id, _) in order)
                if (piles.TryGetValue(id, out var p)) Check(p, id);
        Check(ground, GroundId);
        // The floor also catches things that start inside a bank or behind a window.
        if (hit is null && ignoring != GroundId && ground.TopY < below - .5 && ground.Col(end.X) is { } floor && end.Y < ground.Surface(floor))
            return (ground, floor, end.X);
        return hit;
    }

    /// <summary>A falling ball bursts where it lands: its snow becomes a mound plus a puff of powder.</summary>
    private void Splat(Snowball b, Pile p)
    {
        if (p.Col(b.X) is { } c0 && !(p == ground && GroundIsBare))
        {
            var snow = Math.PI * b.R * b.R * .7 / Cfg.ColW;
            var half = Math.Max(2, (int)(b.R * 1.4 / Cfg.ColW));
            double sum = 0;
            for (var o = -half; o <= half; o++) sum += 1 - Math.Abs(o) / (double)(half + 1);
            for (var o = -half; o <= half; o++)
            {
                var i = c0 + o;
                if (i < 0 || i >= p.Count || p.Occ[i]) continue;
                p.H[i] = Math.Min(p.Caps[i], p.H[i] + snow * (1 - Math.Abs(o) / (double)(half + 1)) / sum);
            }
            p.Dirty = true;
        }
        for (var i = Math.Min(14, (int)(b.R * .6) + 2); i > 0; i--)
        {
            var x = b.X + Rng.Range(-b.R, b.R);
            Pt at = new(x, b.Y - b.R * .5 + Rng.Range(0, b.R * .5));
            var vx = b.Vel.X * .2 + Rng.Range(-90, 90);
            SpawnClump(at, new(vx, Rng.Range(60, 180)), LooseId, discardOnLanding: true);
        }
    }

    /// <summary>Bursts a ball into loose snow.</summary>
    private void Poof(Snowball b)
    {
        for (var i = Math.Min(40, (int)(b.R * 1.6)); i > 0; i--)
        {
            var x = b.X + Rng.Range(-b.R, b.R);
            Pt at = new(x, b.Y + Rng.Range(-b.R * .5, b.R * .5));
            var vx = b.Vel.X * .3 + Rng.Range(-90, 90);
            SpawnClump(at, new(vx, Rng.Range(40, 170)), LooseId, discardOnLanding: true);
        }
    }

    // ---- Following the desktop ----

    private void PollDesktop(double dt)
    {
        var snapshot = ReadDesktop?.Invoke();
        List<(nint Id, Box Rect)> windows = [];
        var foundFullscreen = false;
        if (snapshot is not null && Cfg.UseWindowPositions)
            foreach (var w in snapshot.Windows)
            {
                if (w.Frame.Width < 80 || w.Frame.Height < 40) continue;
                if (!w.Maximized && w.Frame.Width >= w.Host.Width * .99 && w.Frame.Height >= w.Host.Height * .99) { foundFullscreen = true; continue; }
                // Maximised windows are the backdrop: snow falls through them and collects at the bottom.
                if (w.Maximized || w.Frame.Width >= w.Host.Width * .92 && w.Frame.Height >= w.Host.Height * .85) continue;
                windows.Add((w.Id, w.Frame));
            }
        if (foundFullscreen != hasFullscreenApp)
        {
            hasFullscreenApp = foundFullscreen;
            spaceGraceUntil = t + 1;
            FullscreenChanged?.Invoke(foundFullscreen);
        }

        // While switching desktops, departing windows vanish without a burst and arriving ones do not count as dragged.
        var switching = t < spaceGraceUntil;
        foreach (var id in piles.Keys.Where(id => !Cfg.SnowOnWindows || !windows.Exists(w => w.Id == id)).ToList())
        {
            if (!switching) Release(piles[id], Vec.Zero, id);
            piles[id].Remove();
            piles.Remove(id);
        }

        if (Cfg.SnowOnWindows)
            foreach (var (id, r) in windows)
            {
                // Keep snow off the rounded corners.
                const double inset = 10;
                double minX = r.MinX + inset, width = Math.Max(24, r.Width - inset * 2);
                if (piles.TryGetValue(id, out var pile)) MoveWindowPile(pile, id, minX, r.MaxY, width, dt, !switching);
                else piles[id] = new(minX, r.MaxY, width, Cfg.WindowPileMax, world);
            }
        order = Cfg.SnowOnWindows ? windows : [];

        if (snapshot is not null) FollowTaskbar(snapshot.TaskbarTop);
        ComputeOcclusion();
        foreach (var p in AllPiles()) p.Redraw();
    }

    private void MoveWindowPile(Pile pile, nint id, double minX, double topY, double width, double dt, bool canShake)
    {
        double oldMinX = pile.MinX, oldWidth = pile.Width;
        var resizing = Math.Abs(width - oldWidth) > .5;
        double dx = resizing ? 0 : minX - oldMinX, dy = topY - pile.TopY;
        var moving = resizing || dx != 0 || dy != 0;
        var velocity = canShake && !resizing && dt > 0 ? new Vec(dx / dt, dy / dt) : Vec.Zero;
        var shake = pile.Shake(velocity, t, canShake && !resizing);
        if (!moving && shake is null) return;
        if (resizing) pile.Resize(minX, width); else pile.MinX = minX;
        pile.TopY = topY;

        foreach (var b in balls)
        {
            if (b.Pile != pile) continue;
            b.X += dx;
            b.Y += dy;
            if (pile.Col(b.X) is null) b.Drop(Vec.Zero, keepStack: true);
        }
        if (shake is { } s) Release(pile, s.Fling, id, s.Fraction);

        var flingX = shake is { } f ? Math.Clamp(f.Fling.X * .3, -220, 220) : 0;
        var hard = (shake?.Fraction ?? 0) > .46;
        foreach (var buddy in buddies)
        {
            if (buddy.WindowPile != pile || buddy.Falling) continue;
            buddy.X += dx;
            buddy.Y += dy;
            if (!hard && pile.Col(buddy.X) is not null) continue;
            buddy.WindowPile = null;
            buddy.Falling = true;
            buddy.Vx = flingX;
            buddy.Vy = 30;
        }
        foreach (var gift in droppedGifts)
        {
            if (!gift.Resting || gift.RestingPile != pile) continue;
            // Keep the gift at the same place along the ledge when either edge moves.
            var along = (gift.Node.X - oldMinX) / oldWidth;
            gift.Node.Position = new(pile.MinX + along * pile.Width, gift.Node.Y + dy);
            if (hard || pile.Col(gift.Node.X) is null) gift.ResumeFalling(new(flingX, 20));
        }
        if (!hard) return;
        foreach (var tree in trees)
        {
            if (tree.Falling || tree.Removing || tree.WindowPile != pile) continue;
            tree.WindowPile = null;
            tree.Node.IsHidden = false;
            tree.Falling = true;
            tree.Vx = flingX;
            tree.Vy = 40;
        }
    }

    /// <summary>
    /// Raises or lowers the ground with the taskbar. Snow and everything standing on it rides along, so an auto-hiding
    /// taskbar does not shake anything off.
    /// </summary>
    private void FollowTaskbar(double top)
    {
        onTaskbar = top > 8;
        ground.TopY = onTaskbar ? top + Cfg.TaskbarTopOffset : 0;
    }

    /// <summary>
    /// Snow builds up faster on the taskbar, so its depth says little about how long it has been snowing. On the Mac the thin
    /// gap under the Dock fills first, which makes the ground count as full after rather less snow than elsewhere.
    /// </summary>
    private bool IsGroundFull => snowSinceSweep >= Cfg.GroundPileMax * Cfg.CleanupThreshold * (onTaskbar ? .7 : 1);

    /// <summary>Parts of a window's top that sit behind another window get no snow and are not drawn.</summary>
    private void ComputeOcclusion()
    {
        for (var i = 0; i < order.Count; i++)
        {
            if (!piles.TryGetValue(order[i].Id, out var p)) continue;
            for (var c = 0; c < p.Count; c++)
            {
                Pt point = new(p.ColX(c), p.TopY + 1);
                var hidden = point.X < 0 || point.X > Size.Width || point.Y > Size.Height;
                for (var j = 0; j < i && !hidden; j++) hidden = order[j].Rect.Contains(point);
                if (hidden == p.Occ[c]) continue;
                p.Occ[c] = hidden;
                p.Dirty = true;
            }
        }
        // The taskbar and its snow sit in front of every window.
        for (var c = 0; c < ground.Count; c++)
        {
            Pt point = new(ground.ColX(c), 1);
            var hidden = !onTaskbar && order.Exists(w => w.Rect.Contains(point));
            if (hidden == ground.Occ[c]) continue;
            ground.Occ[c] = hidden;
            ground.Dirty = true;
        }
    }

    // ---- Falling snow ----

    private void StyleSnowflake(Flake f)
    {
        var diameter = f.BaseVisualSize * Cfg.FlakeSizeScale;
        if (f.NearCamera)
        {
            var smear = Math.Min(5, Hypot(f.Vel.X, f.Vel.Y) * .024);
            f.Node.ZRotation = Math.Atan2(f.Vel.X, -f.Vel.Y);
            f.Node.Size = new(diameter, diameter + smear);
            f.Node.Alpha = f.BaseAlpha;
        }
        else
        {
            var flutter = .88 + .12 * Math.Sin(t * 2.5 * f.SwayFreq + f.Phase);
            f.Node.Size = new(diameter * flutter, diameter);
            f.Node.Alpha = f.BaseAlpha * flutter;
        }
    }

    public void RescaleFlakeSpeeds(double oldSpeed, double newSpeed)
    {
        if (oldSpeed <= .01) return;
        foreach (var f in flakes) if (!f.IsClump) f.Vel = f.Vel with { Y = f.Vel.Y * newSpeed / oldSpeed };
    }

    private void StepFlakes(double dt)
    {
        // A few sines at unrelated frequencies add up to gusty wind.
        var gust = (14 * Math.Sin(t * .11) + 9 * Math.Sin(t * .37 + 1.3) + 6 * Math.Sin(t * .9 + .4)) * Cfg.GustScale;
        var wind = Cfg.WindBias * 150 + gust;
        var normal = 0;
        for (var i = flakes.Count - 1; i >= 0; i--)
        {
            var f = flakes[i];
            Pt p = f.Node.Position, previous = p;
            if (f.IsClump)
            {
                var vy = Math.Max(-920, f.Vel.Y - Cfg.Gravity * (f.DiscardOnLanding ? .42 : 1) * dt);
                var vx = f.Vel.X * Math.Exp(-(f.DiscardOnLanding ? 2.2 : .95) * dt);
                f.Vel = new(vx, vy);
                p = new(p.X + (vx + wind * (f.DiscardOnLanding ? .50 : .18)) * dt, p.Y + vy * dt);
                f.Node.ZRotation += f.Spin * dt;
                if (f.DiscardOnLanding) f.Node.Alpha *= Math.Exp(-3.4 * dt);
            }
            else
            {
                var flutter = Math.Sin(t * f.SwayFreq + f.Phase);
                var eddy = 12 * Math.Sin(t * .78 + p.Y * .011 + p.X * .003);
                var air = (wind + eddy) * f.WindFactor + flutter * f.SwayAmp;
                f.Vel = f.Vel with { X = f.Vel.X + (air - f.Vel.X) * (1 - Math.Exp(-3.5 * dt)) };
                p = new(p.X + f.Vel.X * dt, p.Y + f.Vel.Y * (1 + .12 * flutter) * dt);
                if (p.X < -40 || p.X > Size.Width + 40)
                {
                    p = p with { X = p.X + (p.X < -40 ? Size.Width + 80 : -Size.Width - 80) };
                    previous = previous with { X = p.X };
                }
                f.Node.ZRotation += dt * f.Spin;
            }

            var gone = false;
            nint? source = f.IsClump && (f.CanSettle || t < f.IgnoreUntil) ? f.IgnoreId : null;
            if (SnowContact(previous, p, !f.InFront, source, f.SettleBelowY) is var (pile, c, x) && !(pile == ground && GroundIsBare))
            {
                var surface = pile.Surface(c);
                var deposit = !f.DiscardOnLanding && !pile.Occ[c] && (f.CanSettle || !cleanupActive && t >= cleanupGraceUntil);
                if (deposit && f.CanSettle && f.Rebounds == 0 && f.Vel.Y < -180 && f.SnowLoad > 2.5)
                {
                    f.Rebounds = 1;
                    f.Vel = new(f.Vel.X * .52, f.Vel.Y * -.24);
                    p = new(x, surface + .65);
                    f.Spin *= .6;
                }
                else
                {
                    if (deposit)
                    {
                        var load = f.IsClump ? f.SnowLoad : f.Size * .58;
                        if (!f.IsClump && pile == ground)
                        {
                            snowSinceSweep += load / ground.Count;
                            // Builds up quickly to the depth of snow on a Dock, then at the usual rate.
                            if (onTaskbar && ground.H[c] < Cfg.TaskbarPileMax) load *= Cfg.TaskbarGain;
                        }
                        pile.Add(c, load);
                    }
                    if (!f.IsClump) Stats.AddFlakeLanded();
                    gone = true;
                }
            }
            if (!gone)
            {
                // Flakes that fall behind a window disappear.
                if (!f.InFront && !f.IsClump) foreach (var (_, rect) in order) if (rect.Contains(p)) { gone = true; break; }
                if (p.Y < -20 || f.IsClump && (p.X < -80 || p.X > Size.Width + 80) || f.DiscardOnLanding && f.Node.Alpha < .025) gone = true;
            }
            if (gone) { Recycle(i); continue; }
            if (!f.IsClump)
            {
                StyleSnowflake(f);
                normal++;
            }
            f.Node.Position = p;
        }

        if (!SnowfallEnabled || Weather != Weather.Snow) return;
        // At most 14 per frame, which still fills the sky quickly.
        for (var missing = Math.Min(14, Cfg.EffectiveTargetFlakes - normal); missing > 0; missing--) SpawnFlake();
    }
}
