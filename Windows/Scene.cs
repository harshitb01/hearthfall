using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Hearthfall.Windows;

internal enum Weather { Snow, Rain, Leaves, Fireflies, Clear }
internal enum PropKind { Ball, Buddy, Tree, Gift }

internal readonly record struct Frame(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;
    public float Bottom => Y + Height;
    public bool Contains(Vector2 p) => p.X >= X && p.X < Right && p.Y >= Y && p.Y < Bottom;
}

internal readonly record struct DesktopWindow(nint Handle, Frame Bounds);

internal sealed class Options
{
    public Weather Weather { get; set; } = Weather.Snow;
    public bool TrackWindows { get; set; } = true;
    public bool Lights { get; set; } = true;
    public bool Buddies { get; set; } = true;
    public bool Trees { get; set; } = true;
    public bool AutoPlow { get; set; } = true;
    public bool LowPower { get; set; }
    public bool Frost { get; set; }
    public int Snowfall { get; set; } = 310;
    public int Depth { get; set; } = 24;
    public int LightPalette { get; set; }
    public float Wind { get; set; }
    public double Volume { get; set; } = .55;
}

internal sealed class Bank(float x, float y, float width)
{
    public const int ColumnWidth = 4;
    public float X = x, Y = y, Width = width, LastShake = -10;
    public float[] Depth = new float[ColumnCount(width)];
    public bool[] Covered = new bool[ColumnCount(width)];

    private static int ColumnCount(float width) => Math.Max(1, (int)MathF.Ceiling(width / ColumnWidth));

    public int Column(float x) => x >= X && x < X + Width ? (int)((x - X) / ColumnWidth) : -1;
    public float ColumnX(int index) => X + MathF.Min(Width - .01f, (index + .5f) * ColumnWidth);
    public float Surface(float x) => Column(x) is int c and >= 0 ? Y - Depth[c] : Y;

    public bool IsCovered(float x) => Column(x) is int c and >= 0 && Covered[c];

    public void Move(float x, float y, float width)
    {
        if (MathF.Abs(width - Width) > .1f)
        {
            var depth = new float[ColumnCount(width)];
            for (var i = 0; i < depth.Length; i++)
            {
                var oldX = (i + .5f) * ColumnWidth * Width / width;
                depth[i] = Depth[Math.Clamp((int)(oldX / ColumnWidth), 0, Depth.Length - 1)];
            }
            Depth = depth;
            Covered = new bool[depth.Length];
        }
        X = x;
        Y = y;
        Width = width;
    }

    public void Deposit(float x, float mass, float limit)
    {
        var c = Column(x);
        if (c < 0 || Covered[c]) return;
        for (var i = Math.Max(0, c - 2); i <= Math.Min(Depth.Length - 1, c + 2); i++)
        {
            if (!Covered[i]) Depth[i] = MathF.Min(limit, Depth[i] + mass * (3 - Math.Abs(i - c)) / 9);
        }
    }
}

internal sealed class Prop(PropKind kind, Vector2 point, float size, int style = 0)
{
    public readonly PropKind Kind = kind;
    public readonly int Style = style;
    public Vector2 Position = point, Velocity;
    public float Size = size, Direction = 1, Angle, Life, Reaction;
    public Bank? Support;
    public Prop? Below;
    public bool Hidden;
    public float HalfHeight => Kind is PropKind.Ball or PropKind.Gift ? Size : Size * .5f;
}

internal sealed class Particle(Vector2 point, Vector2 velocity, float size, float phase, float life = 0)
{
    public Vector2 Position = point, Velocity = velocity;
    public readonly float Size = size, Phase = phase;
    public float Life = life;
}

internal sealed class Scene(Options options, Random? random = null)
{
    private const float BallLimit = 28;
    private const float Gravity = 850;
    private readonly Random random = random ?? new();
    private readonly Dictionary<nint, Bank> ledges = [];
    private readonly List<Bank> banks = [];
    private readonly List<Prop> props = [];
    private readonly List<Particle> air = [], powder = [];
    private Bank floor = new(0, 0, 0);
    private Weather currentWeather;
    private Vector2? lastPointer;
    private Prop? rolling, pressed, dragged, lastTapped;
    private Vector2 pressPoint, dragOffset, dragVelocity;
    private double pressTime, lastTapTime;
    private float frostTimer, santaTime = -1, giftTimer, nextSanta = 300, nextPlow = 180;
    private int frostCols, frostRows;

    public Options Options { get; } = options;
    public float Width { get; private set; }
    public float Height { get; private set; }
    public float Time { get; private set; }
    public float? PlowX { get; private set; }
    public float? SantaX => santaTime < 0 ? null : -190 + santaTime / 10 * (Width + 365);
    public float SantaY => MathF.Max(70, Height * .16f + MathF.Sin(Time * 2.7f) * 7);
    public byte[] Ice { get; private set; } = [];
    public const int FrostCell = 30;
    public IReadOnlyList<Bank> Banks => banks;
    public IReadOnlyList<Prop> Props => props;
    public IReadOnlyList<Particle> Air => air;
    public IReadOnlyList<Particle> Powder => powder;
    public IReadOnlyList<DesktopWindow> Windows { get; private set; } = [];
    public bool HasPress => pressed != null;
    public int FlakesLanded { get; private set; }
    public int SnowmenBuilt { get; private set; }

    public void Resize(float width, float height)
    {
        if (width < 30 || height < 30 || (width == Width && height == Height)) return;
        Width = width;
        Height = height;
        floor.Move(0, height - 1, width);
        if (banks.Count == 0) banks.Add(floor);
        foreach (var p in props.Where(p => p.Support == floor))
        {
            p.Position.X = Math.Clamp(p.Position.X, 2, width - 2);
            p.Position.Y = floor.Surface(p.Position.X) - p.HalfHeight;
        }
        frostCols = (int)MathF.Ceiling(width / FrostCell);
        frostRows = (int)MathF.Ceiling(height / FrostCell);
        ResetFrost();
    }

    public void ResetFrost()
    {
        Ice = new byte[frostCols * frostRows];
        Array.Fill(Ice, (byte)6);
    }

    public void SyncWindows(IReadOnlyList<DesktopWindow> windows, float elapsed)
    {
        Windows = windows;
        var active = new HashSet<nint>();
        banks.Clear();
        foreach (var window in windows)
        {
            var f = window.Bounds;
            if (f.Y < 12 || f.Y >= Height || f.Width < 100 || f.Height < 45) continue;
            var x = MathF.Max(0, f.X + 5);
            var width = MathF.Min(Width, f.Right - 5) - x;
            if (width < 35) continue;
            active.Add(window.Handle);
            if (!ledges.TryGetValue(window.Handle, out var bank))
            {
                bank = new Bank(x, f.Y, width);
                ledges.Add(window.Handle, bank);
            }
            var dx = x - bank.X;
            var dy = f.Y - bank.Y;
            var previousX = bank.X;
            var previousWidth = bank.Width;
            var resized = MathF.Abs(width - previousWidth) > .1f;
            bank.Move(x, f.Y, width);
            if (dx != 0 || dy != 0 || resized)
            {
                var sideSpeed = dx / MathF.Max(elapsed, .016f);
                var shake = !resized && MathF.Abs(sideSpeed) > 630 && Time - bank.LastShake > .22f;
                foreach (var p in props.Where(p => p.Support == bank))
                {
                    p.Position.X = x + (p.Position.X - previousX) * width / previousWidth;
                    p.Position.Y += dy;
                    if (shake && p.Kind != PropKind.Tree)
                        Release(p, new(Math.Clamp(sideSpeed * .23f, -200, 200), -75));
                }
                if (shake)
                {
                    bank.LastShake = Time;
                    Shed(bank, sideSpeed, .55f);
                }
            }
            banks.Add(bank);
        }
        foreach (var key in ledges.Keys.Where(key => !active.Contains(key)).ToArray())
        {
            var bank = ledges[key];
            foreach (var p in props.Where(p => p.Support == bank)) Release(p, Vector2.Zero);
            ledges.Remove(key);
        }
        banks.Add(floor);
        foreach (var bank in banks)
        {
            for (var i = 0; i < bank.Depth.Length; i++)
            {
                var sample = new Vector2(bank.ColumnX(i), bank.Y - 2);
                var covered = false;
                foreach (var window in windows)
                {
                    if (ledges.TryGetValue(window.Handle, out var owner) && owner == bank) break;
                    if (!window.Bounds.Contains(sample)) continue;
                    covered = true;
                    break;
                }
                bank.Covered[i] = covered;
            }
        }
    }

    public void Clear()
    {
        props.RemoveAll(p => p.Kind is PropKind.Ball or PropKind.Gift);
        foreach (var bank in banks) Array.Clear(bank.Depth);
        pressed = dragged = rolling = lastTapped = null;
        powder.Clear();
    }

    public void ShakeWindows()
    {
        foreach (var bank in banks.Where(bank => bank != floor)) Shed(bank, 0, .8f);
    }

    public void FlySanta()
    {
        if (santaTime >= 0) return;
        santaTime = 0;
        giftTimer = 0;
    }

    public void Plow()
    {
        PlowX ??= -58;
        nextPlow = Time + 180;
    }

    public void BuildSnowman()
    {
        foreach (var bank in banks.OrderByDescending(bank => bank.Width))
        {
            if (bank.Width < 115) continue;
            var x = bank.ColumnX(bank.Depth.Length / 2);
            if (bank.IsCovered(x) || props.Any(p => MathF.Abs(p.Position.X - x) < 53 &&
                MathF.Abs(p.Position.Y - bank.Y) < 100)) continue;
            Prop? below = null;
            foreach (var size in new[] { 20, 15, 10 })
            {
                var point = new Vector2(x, below == null
                    ? bank.Surface(x) - size
                    : below.Position.Y - below.Size - size * .86f);
                var ball = new Prop(PropKind.Ball, point, size) { Support = below == null ? bank : null, Below = below };
                props.Add(ball);
                below = ball;
            }
            SnowmenBuilt++;
            return;
        }
    }

    public void ClampDrifts()
    {
        foreach (var bank in banks)
            for (var i = 0; i < bank.Depth.Length; i++)
                bank.Depth[i] = MathF.Min(bank.Depth[i], DepthLimit(bank));
    }

    public void Step(float dt, Vector2? pointer = null, bool buttonDown = false)
    {
        if (Width < 30 || Height < 30) return;
        dt = Math.Clamp(dt, 0, .06f);
        Time += dt;
        MaintainDecorations();
        StepWeather(dt);
        StepGiftsAndPlow(dt);
        StepFrost(dt, pointer);

        if (pointer is Vector2 p && !buttonDown && !HasPress) RollAt(p, dt);
        else { lastPointer = null; rolling = null; }

        foreach (var prop in props)
        {
            if (prop == dragged) continue;
            prop.Reaction = MathF.Max(0, prop.Reaction - dt);
            if (prop.Below is Prop below)
            {
                prop.Hidden = below.Hidden;
                continue;
            }
            if (prop.Support is Bank bank)
            {
                prop.Hidden = bank.IsCovered(prop.Position.X);
                if (prop.Kind == PropKind.Buddy)
                {
                    if (prop.Position.X > bank.X + bank.Width - 17) prop.Direction = -1;
                    if (prop.Position.X < bank.X + 17) prop.Direction = 1;
                    prop.Position.X += prop.Direction * (28 + prop.Style * 3) * dt;
                }
                if (prop.Kind == PropKind.Ball && prop != rolling && MathF.Abs(prop.Velocity.X) > 5)
                {
                    var target = prop.Position.X + prop.Velocity.X * dt;
                    Roll(prop, bank, target);
                    prop.Velocity.X *= MathF.Exp(-5 * dt);
                    if (prop.Support == null) continue;
                }
                if (bank.Column(prop.Position.X) < 0)
                {
                    Release(prop, new(prop.Velocity.X, 0));
                    continue;
                }
                var y = bank.Surface(prop.Position.X) - prop.HalfHeight;
                prop.Position.Y += (y - prop.Position.Y) * (1 - MathF.Exp(-30 * dt));
                if (prop.Kind == PropKind.Gift) prop.Life += dt;
                continue;
            }

            var from = prop.Position;
            prop.Velocity.Y += Gravity * (prop.Kind == PropKind.Gift ? .45f : 1) * dt;
            var to = from + prop.Velocity * dt;
            if (prop.Kind == PropKind.Ball && prop.Velocity.Y > 0)
            {
                var landing = Contact(from, to, prop.HalfHeight);
                var end = landing is { } hit ? hit.Point : to;
                var buddy = FirstBuddy(from, end, prop.Size);
                if (buddy is { } contact && !props.Any(part => part.Below == prop))
                {
                    prop.Position = contact.Point;
                    if (React(contact.Buddy, prop, to.X >= from.X ? 1 : -1, true)) continue;
                }
            }
            if (prop.Velocity.Y > 0 && Contact(from, to, prop.HalfHeight) is { } support)
            {
                prop.Position = support.Point;
                prop.Support = support.Bank;
                prop.Velocity = new(prop.Kind == PropKind.Ball ? prop.Velocity.X * .38f : 0, 0);
            }
            else prop.Position = to;
            prop.Hidden = false;
        }

        for (var pass = 0; pass < 3; pass++)
            foreach (var prop in props)
                if (prop.Below is Prop below)
                    prop.Position = new(below.Position.X, below.Position.Y - below.Size - prop.Size * .86f);

        props.RemoveAll(p => p != dragged && (p.Position.Y > Height + 120 || p.Position.X < -150 ||
             p.Position.X > Width + 150 || (p.Kind == PropKind.Gift && p.Life > 36)));
    }

    private void MaintainDecorations()
    {
        if (!Options.Buddies) props.RemoveAll(p => p.Kind == PropKind.Buddy);
        else if (!props.Any(p => p.Kind == PropKind.Buddy))
            for (var i = 0; i < 6; i++)
                props.Add(new(PropKind.Buddy, new(Width * (.12f + i * .15f), Height - 19), 34, i)
                { Support = floor, Direction = i % 2 == 0 ? 1 : -1 });

        if (!Options.Trees) props.RemoveAll(p => p.Kind == PropKind.Tree);
        else if (!props.Any(p => p.Kind == PropKind.Tree))
            foreach (var x in new[] { MathF.Min(64, Width * .22f), Width - MathF.Min(64, Width * .22f) })
                props.Add(new(PropKind.Tree, new(x, Height - 34), 66) { Support = floor });
        if (pressed != null && !props.Contains(pressed)) CancelPress();
    }

    private void StepWeather(float dt)
    {
        if (currentWeather != Options.Weather)
        {
            air.Clear();
            currentWeather = Options.Weather;
        }
        var count = currentWeather switch
        {
            Weather.Snow => Math.Clamp(Options.Snowfall, 40, 950),
            Weather.Rain => 150, Weather.Leaves => 36, Weather.Fireflies => 43, _ => 0
        };
        if (Options.LowPower) count = currentWeather == Weather.Snow ? Math.Min(140, count) : count / 2;
        var fill = air.Count == 0;
        while (air.Count > count) air.RemoveAt(air.Count - 1);
        while (air.Count < count) air.Add(NewWeather(fill));
        for (var i = 0; i < air.Count; i++)
        {
            var p = air[i];
            var from = p.Position;
            var wind = Math.Clamp(Options.Wind, -1, 1) * 115;
            p.Position += currentWeather switch
            {
                Weather.Snow => new Vector2(wind + MathF.Sin(Time * 1.5f + p.Phase) * 20, p.Velocity.Y) * dt,
                Weather.Rain => new Vector2(75 + wind, p.Velocity.Y) * dt,
                Weather.Leaves => new Vector2(34 + wind + MathF.Sin(Time * 2 + p.Phase) * 40, p.Velocity.Y) * dt,
                Weather.Fireflies => new Vector2(MathF.Sin(Time + p.Phase), MathF.Cos(Time * .8f + p.Phase)) * (dt * p.Velocity.Y),
                _ => Vector2.Zero
            };
            if (currentWeather == Weather.Snow && Contact(from, p.Position, 0) is { } hit)
            {
                hit.Bank.Deposit(hit.Point.X, .8f + p.Size * .23f, DepthLimit(hit.Bank));
                FlakesLanded++;
                air[i] = NewWeather(false);
            }
            else
            {
                if (p.Position.X < -30) p.Position.X = Width + 29;
                if (p.Position.X > Width + 30) p.Position.X = -29;
                if (p.Position.Y > Height + 32) air[i] = NewWeather(currentWeather == Weather.Fireflies);
                if (currentWeather == Weather.Fireflies && p.Position.Y < -32) p.Position.Y = Height + 29;
            }
        }

        for (var i = powder.Count - 1; i >= 0; i--)
        {
            var p = powder[i];
            p.Life -= dt;
            p.Velocity.Y += 440 * dt;
            p.Velocity.X *= MathF.Exp(-2 * dt);
            p.Position += p.Velocity * dt;
            if (p.Life <= 0 || p.Position.Y > Height + 20) powder.RemoveAt(i);
        }
    }

    private Particle NewWeather(bool fill)
    {
        var speed = currentWeather switch
        {
            Weather.Rain => Between(550, 990), Weather.Leaves => Between(35, 83),
            Weather.Fireflies => Between(12, 33), _ => Between(45, 130)
        };
        return new(new(Between(0, Width), fill ? Between(0, Height) : Between(-32, -3)),
            new(0, speed), Between(1, 5), Between(0, 6.28f));
    }

    private void StepGiftsAndPlow(float dt)
    {
        if (Time >= nextSanta) { FlySanta(); nextSanta = Time + 300; }
        if (PlowX is float x)
        {
            x += dt * 170;
            for (var c = Math.Max(0, (int)(x / Bank.ColumnWidth) - 7);
                 c < floor.Depth.Length && floor.ColumnX(c) <= x + 18; c++)
            {
                if (floor.Covered[c] || floor.Depth[c] < .2f) continue;
                if (c % 3 == 0) Puff(new(floor.ColumnX(c), floor.Y - floor.Depth[c]), 2);
                floor.Depth[c] = 0;
            }
            PlowX = x < Width + 70 ? x : null;
        }
        else if (Options.AutoPlow && Time >= nextPlow && floor.Depth.Average() > 5) Plow();

        if (santaTime < 0) return;
        santaTime += dt;
        if (santaTime >= 10) { santaTime = -1; return; }
        giftTimer += dt;
        if (SantaX is float sx && sx > 35 && sx < Width && giftTimer >= .35f)
        {
            giftTimer = 0;
            props.Add(new(PropKind.Gift, new(sx - 28, SantaY + 10), 8, random.Next(4))
            { Velocity = new(Between(-28, 64), Between(-50, 25)) });
        }
    }

    private void StepFrost(float dt, Vector2? pointer)
    {
        if (!Options.Frost) return;
        frostTimer += dt;
        if (frostTimer >= .23f)
        {
            frostTimer = 0;
            var cell = random.Next(Ice.Length);
            if (Ice[cell] < 6) Ice[cell]++;
        }
        if (pointer is not Vector2 p || p.X < 0 || p.X >= Width || p.Y < 0 || p.Y >= Height) return;
        var xcell = (int)p.X / FrostCell;
        var ycell = (int)p.Y / FrostCell;
        for (var y = Math.Max(0, ycell - 2); y <= Math.Min(frostRows - 1, ycell + 2); y++)
            for (var x = Math.Max(0, xcell - 2); x <= Math.Min(frostCols - 1, xcell + 2); x++)
                if (Vector2.DistanceSquared(p, new((x + .5f) * FrostCell, (y + .5f) * FrostCell)) < 58 * 58)
                    Ice[y * frostCols + x] = 0;
    }

    private (Bank Bank, Vector2 Point)? Contact(Vector2 from, Vector2 to, float radius)
    {
        if (from.Y >= to.Y) return null;
        Bank? best = null;
        var bestPoint = to;
        var earliest = 1f;
        foreach (var bank in banks)
        {
            if (from.Y + radius > bank.Y + 2 || to.Y + radius < bank.Y - DepthLimit(bank)) continue;
            var c = bank.Column(to.X);
            if (c < 0 || bank.Covered[c]) continue;
            var level = bank.Y - bank.Depth[c] - radius;
            if (to.Y < level) continue;
            var fraction = MathF.Max(0, (level - from.Y) / (to.Y - from.Y));
            var x = from.X + (to.X - from.X) * fraction;
            if (fraction > earliest || bank.Column(x) < 0 || bank.IsCovered(x)) continue;
            best = bank;
            earliest = fraction;
            bestPoint = new(x, level);
        }
        return best != null ? (best, bestPoint) : null;
    }

    private float DepthLimit(Bank bank) => Math.Clamp(Options.Depth, 10, 48) * (bank == floor ? 1 : .67f);

    private void Shed(Bank bank, float speed, float share)
    {
        for (var i = 0; i < bank.Depth.Length; i += 2)
        {
            if (bank.Depth[i] < .5f || bank.Covered[i]) continue;
            Puff(new(bank.ColumnX(i), bank.Y - bank.Depth[i] * .55f), 1, speed * .26f);
            bank.Depth[i] *= 1 - share;
            if (i + 1 < bank.Depth.Length && !bank.Covered[i + 1]) bank.Depth[i + 1] *= 1 - share;
        }
    }

    private void Puff(Vector2 position, int count, float drift = 0)
    {
        for (var i = 0; i < count && powder.Count < 360; i++)
            powder.Add(new(position + new Vector2(Between(-4, 4), Between(-3, 3)),
                new(Between(-90, 90) + Math.Clamp(drift, -230, 230), Between(-152, -32)),
                Between(1.4f, 4.2f), Between(0, 7), Between(.22f, .82f)));
    }

    private (Prop Buddy, Vector2 Point)? FirstBuddy(Vector2 from, Vector2 to, float radius, Bank? support = null)
    {
        var travel = to - from;
        var distance = travel.LengthSquared();
        if (distance < .001f || !Options.Buddies) return null;
        Prop? nearest = null;
        var first = 1f;
        foreach (var buddy in props)
        {
            if (buddy.Kind != PropKind.Buddy || buddy.Hidden || buddy.Reaction > 0 ||
                buddy.Support == null || buddy == dragged || (support != null && buddy.Support != support)) continue;
            var center = buddy.Position + new Vector2(0, 4);
            var offset = from - center;
            var projection = Vector2.Dot(offset, travel);
            var reach = radius + 13;
            var discriminant = projection * projection - distance * (offset.LengthSquared() - reach * reach);
            if (projection >= 0 || discriminant < 0) continue;
            var fraction = MathF.Max(0, (-projection - MathF.Sqrt(discriminant)) / distance);
            if (fraction > first) continue;
            first = fraction;
            nearest = buddy;
        }
        return nearest == null ? null : (nearest, from + first * travel);
    }

    private bool React(Prop buddy, Prop ball, float direction, bool fromAbove)
    {
        buddy.Reaction = 1.35f;
        buddy.Direction = -direction;
        Puff(buddy.Position + new Vector2(0, 8), 8);
        if (buddy.Style is 2 or 3)
        {
            Release(buddy, new(fromAbove ? -direction * 145 : direction * 25, -245 - ball.Size * 2));
            return false;
        }
        ball.Position.Y -= 3;
        Release(ball, buddy.Style < 2
            ? new(-direction * 145, fromAbove ? -195 : -120)
            : new(direction * 157, -240));
        if (ball == rolling) rolling = null;
        return true;
    }

    private void RollAt(Vector2 position, float dt)
    {
        var previous = lastPointer;
        lastPointer = position;
        if (previous == null || dt <= 0) return;

        if (rolling?.Support is Bank current && MathF.Abs(position.Y - current.Y) < 78)
        {
            Follow(rolling, current, position.X, dt);
            return;
        }
        rolling = null;
        var delta = position - previous.Value;
        if (MathF.Abs(delta.X) < MathF.Max(.25f, MathF.Abs(delta.Y))) return;
        var samples = Math.Clamp((int)MathF.Ceiling(MathF.Abs(delta.X) / Bank.ColumnWidth), 1, 32);
        for (var i = 0; i <= samples; i++)
        {
            var sample = previous.Value + delta * i / samples;
            if (Hit(sample) is { Kind: PropKind.Ball, Support: Bank picked } ball &&
                !props.Any(p => p.Below == ball))
            {
                rolling = ball;
                Follow(ball, picked, position.X, dt);
                return;
            }
            foreach (var bank in banks)
            {
                var col = bank.Column(sample.X);
                if (col < 0 || bank.Covered[col] || bank.Depth[col] <= .5f ||
                    sample.Y > bank.Y + 7 || sample.Y < bank.Y - bank.Depth[col] - 16) continue;
                if (props.Count(p => p.Kind == PropKind.Ball) >= 24)
                {
                    var oldest = props.FirstOrDefault(p => p.Kind == PropKind.Ball && p != dragged &&
                        p.Below == null && !props.Any(child => child.Below == p));
                    if (oldest == null) return;
                    props.Remove(oldest);
                }
                var seed = new Prop(PropKind.Ball, new(sample.X, bank.Surface(sample.X) - 3), 3) { Support = bank };
                props.Add(seed);
                rolling = seed;
                Follow(seed, bank, position.X, dt);
                return;
            }
        }
    }

    private void Follow(Prop prop, Bank bank, float x, float dt)
    {
        var goal = Math.Clamp(x, bank.X + (bank == floor ? prop.Size : -3),
            bank.X + bank.Width - (bank == floor ? prop.Size : -3));
        var target = prop.Position.X + (goal - prop.Position.X) * (1 - MathF.Exp(-38 * dt));
        prop.Velocity.X += (Math.Clamp((target - prop.Position.X) / dt, -305, 305) - prop.Velocity.X) *
            (1 - MathF.Exp(-20 * dt));
        Roll(prop, bank, target);
    }

    private void Roll(Prop ball, Bank bank, float target)
    {
        var from = ball.Position;
        var distance = target - from.X;
        if (MathF.Abs(distance) < .01f) return;
        var direction = MathF.Sign(distance);
        var destination = new Vector2(target, from.Y);
        var buddy = FirstBuddy(from, destination, ball.Size, bank);
        if (buddy is { } hit && React(hit.Buddy, ball, direction, false))
        {
            ball.Position = hit.Point - new Vector2(0, 3);
            return;
        }

        var fraction = 1 - MathF.Exp(-.42f * MathF.Abs(distance) / ball.Size);
        var pickup = 0f;
        var first = Math.Max(0, (int)((MathF.Min(from.X, target) - bank.X - ball.Size * .8f) / Bank.ColumnWidth));
        var last = Math.Min(bank.Depth.Length - 1, (int)((MathF.Max(from.X, target) - bank.X + ball.Size * .8f) / Bank.ColumnWidth));
        for (var c = first; c <= last; c++)
        {
            if (bank.Covered[c]) continue;
            var amount = bank.Depth[c] * fraction;
            bank.Depth[c] -= amount;
            pickup += amount;
        }
        ball.Size = MathF.Min(BallLimit, MathF.Sqrt(ball.Size * ball.Size + pickup * Bank.ColumnWidth / MathF.PI));
        ball.Angle += distance / ball.Size;
        ball.Position.X = target;
        if (bank.Column(target) < 0) Release(ball, new(ball.Velocity.X, -10));
    }

    public Prop? Hit(Vector2 point)
    {
        for (var i = props.Count - 1; i >= 0; i--)
        {
            var p = props[i];
            if (p.Hidden) continue;
            var x = p.Kind is PropKind.Tree or PropKind.Buddy ? p.Size * .48f : p.Size + 4;
            if (MathF.Abs(point.X - p.Position.X) <= x &&
                MathF.Abs(point.Y - p.Position.Y) <= p.HalfHeight + 4) return p;
        }
        return null;
    }

    public bool CanPress(Vector2 point, double time, double interval)
    {
        return Hit(point) != null || (lastTapped != null && time - lastTapTime <= interval &&
            Vector2.DistanceSquared(point, pressPoint) < 12 * 12 && props.Contains(lastTapped) && !lastTapped.Hidden);
    }

    public bool Press(Vector2 point, double time, double interval)
    {
        pressed = lastTapped != null && time - lastTapTime <= interval &&
            Vector2.DistanceSquared(point, pressPoint) < 12 * 12 && props.Contains(lastTapped) && !lastTapped.Hidden
            ? lastTapped : Hit(point);
        pressPoint = point;
        pressTime = time;
        rolling = null;
        return pressed != null;
    }

    public void Drag(Vector2 point, float dt)
    {
        if (pressed == null || pressed.Kind == PropKind.Gift) return;
        if (dragged == null)
        {
            if (Vector2.DistanceSquared(point, pressPoint) < 8 * 8) return;
            dragged = pressed;
            lastTapped = null;
            dragOffset = dragged.Position - pressPoint;
            dragVelocity = Vector2.Zero;
            dragged.Below = null;
            Release(dragged, Vector2.Zero);
        }
        var target = point + dragOffset;
        if (dt > 0)
            dragVelocity = Vector2.Lerp(dragVelocity, (target - dragged.Position) / dt, 1 - MathF.Exp(-24 * dt));
        dragged.Position = target;
    }

    public void LetGo(Vector2 point, double time, double interval)
    {
        var prop = pressed;
        pressed = null;
        if (prop == null) return;

        if (dragged != null)
        {
            dragged = null;
            prop.Position = point + dragOffset;
            if (prop.Kind == PropKind.Ball && !props.Any(p => p.Below == prop))
            {
                var target = props.Where(p => p != prop && p.Kind == PropKind.Ball && !p.Hidden &&
                        (p.Below != null || p.Support != null) && !props.Any(child => child.Below == p) &&
                        StackDepth(p) < 3 && MathF.Abs(p.Position.X - prop.Position.X) < p.Size + 6 &&
                        p.Position.Y > prop.Position.Y && p.Position.Y - prop.Position.Y < p.Size + prop.Size + 20)
                    .MinBy(p => Vector2.DistanceSquared(p.Position, prop.Position));
                if (target != null)
                {
                    prop.Below = target;
                    if (StackDepth(prop) == 3) SnowmenBuilt++;
                    return;
                }
            }
            Release(prop, Vector2.Clamp(dragVelocity * .52f, new(-480, -450), new(480, 450)));
            return;
        }

        if (Vector2.DistanceSquared(point, pressPoint) >= 8 * 8) return;
        if (prop.Kind == PropKind.Gift)
        {
            Puff(prop.Position, 18);
            props.Remove(prop);
            lastTapped = null;
            return;
        }
        if (prop == lastTapped && pressTime - lastTapTime <= interval)
        {
            Dismiss(prop);
            lastTapped = null;
            return;
        }
        lastTapped = prop;
        lastTapTime = time;
        if (prop.Kind == PropKind.Buddy || prop.Kind == PropKind.Tree)
        {
            prop.Reaction = .4f;
            Puff(prop.Position, 4);
        }
    }

    public void CancelPress()
    {
        if (dragged != null) Release(dragged, Vector2.Zero);
        pressed = dragged = lastTapped = null;
    }

    private void Dismiss(Prop prop)
    {
        if (prop.Kind == PropKind.Ball)
        {
            var root = StackBase(prop);
            foreach (var part in props.Where(p => StackBase(p) == root).ToArray())
            {
                Puff(part.Position, 16);
                props.Remove(part);
            }
            return;
        }
        var bank = prop.Support;
        var center = bank == null ? Width / 2 : bank.X + bank.Width / 2;
        var direction = prop.Position.X < center ? 1 : -1;
        prop.Direction = direction;
        Release(prop, new(direction * 238, -250));
        Puff(prop.Position, 10);
    }

    private static Prop StackBase(Prop p)
    {
        while (p.Below is Prop lower) p = lower;
        return p;
    }

    private static int StackDepth(Prop p)
    {
        var depth = 1;
        while (p.Below is Prop lower) { depth++; p = lower; }
        return depth;
    }

    private static void Release(Prop prop, Vector2 velocity)
    {
        prop.Support = null;
        prop.Hidden = false;
        prop.Velocity = velocity;
    }

    private float Between(float min, float max) => min + random.NextSingle() * (max - min);
}
