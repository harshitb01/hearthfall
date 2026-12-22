using System;
using System.Collections.Generic;

namespace Hearthfall;

/// <summary>A panel colour, kept in the Mac's calibrated components because tints are blended before conversion.</summary>
internal readonly record struct Accent(double R, double G, double B)
{
    public static readonly Accent Cyan = new(.36, .84, 1), Mint = new(.22, .82, .54), Amber = new(1, .76, .26),
        Red = new(.95, .30, .36), Gold = new(1, .84, .36), Violet = new(.68, .48, 1);

    public Ink Ink(double alpha = 1) => Hearthfall.Ink.Cal(R, G, B, alpha);
    /// <summary>The Mac tints its symbols with the same numbers, but without converting them.</summary>
    public Ink Tint(double alpha = 1) => Hearthfall.Ink.Rgb(R, G, B, alpha);
    public Accent Lighter(double by) => new(R + (1 - R) * by, G + (1 - G) * by, B + (1 - B) * by);
    public Accent Darker(double by) => new(R * (1 - by), G * (1 - by), B * (1 - by));
}

/// <summary>Something drawn on the panel. It is repainted when <see cref="Look"/> changes.</summary>
internal class Item(Box frame, Action<Canvas> draw)
{
    public Box Frame = frame;
    protected Action<Canvas> Draw = draw;
    public Func<int>? Watch;
    /// <summary>Room around the frame that the drawing may touch.</summary>
    public double Bleed = 1.5;
    /// <summary>Drawn afresh on every frame, over everything that isn't.</summary>
    public bool IsLive;
    public (int Look, Box Area)? Painted;

    public Box Area => Frame.Inset(-Bleed, -Bleed);
    public virtual int Look => HashCode.Combine(Frame, Watch?.Invoke() ?? 0);
    public virtual void Paint(Canvas canvas) => Draw(canvas);
}

internal enum Role { Button, Toggle, Choice, Slider, Stepper, Menu }

/// <summary>A panel item that can be clicked, or worked from the keyboard.</summary>
internal class Control(Box frame, Role role, string name, Action act, Action<Canvas> draw) : Item(frame, draw)
{
    public readonly Role Role = role;
    /// <summary>What a screen reader calls it.</summary>
    public string Name => Detail is null ? name : $"{name}: {Detail()}";
    /// <summary>What it shows at the moment, if that isn't clear from the name.</summary>
    public Func<string>? Detail;
    public Func<bool>? IsOn;
    public string? Tip;
    /// <summary>The standard push buttons act on release; the panel's own act at once.</summary>
    public bool ActsOnRelease;
    protected double Alpha = 1;

    public bool IsLit => IsOn?.Invoke() ?? false;
    public virtual string? Value => null;
    public bool IsPressed { get; private set; }
    public override int Look => HashCode.Combine(base.Look, Alpha, IsLit, IsPressed);
    public override void Paint(Canvas canvas) => canvas.Layer(Area, Alpha, Draw);

    public virtual void Enter() { if (!ActsOnRelease) Alpha = .90; }
    public virtual void Leave() => Alpha = 1;

    public virtual void Press(Pt p)
    {
        IsPressed = true;
        if (ActsOnRelease) return;
        Alpha = .76;
        act();
    }

    public virtual void Drag(Pt p) => IsPressed = !ActsOnRelease || Frame.Contains(p);

    public virtual void Release(Pt p)
    {
        var acts = ActsOnRelease && IsPressed;
        IsPressed = false;
        Alpha = 1;
        if (acts) act();
    }

    public virtual void Reset() { Alpha = 1; IsPressed = false; }
    /// <summary>What Space, Enter or a screen reader does.</summary>
    public virtual void Activate() => act();
    /// <summary>Arrow keys: one step down or up.</summary>
    public virtual void Step(int direction) { }
}

/// <summary>A gradient slider with a glowing round thumb. The snowfall and wind sliders have particles in their track.</summary>
internal sealed class Slider : Control
{
    private const double Thumb = 20;
    private readonly double min, max, height;
    private readonly bool centred;
    private readonly Ink[] colours;
    private readonly Gradient fill;
    private readonly Symbol symbol;
    private readonly Ink tint;
    private readonly Func<double> get;
    private readonly Action<double> set;
    private readonly Drizzle? drizzle;
    private readonly Func<string>? label;

    private static readonly Gradient breeze = Gradient.Evenly(Ink.Cal(.28, .66, .94, .42), Ink.Cal(.34, .86, .74, .24), Ink.Cal(.28, .66, .94, .42));

    public Slider(Box frame, string name, double min, double max, Func<double> get, Action<double> set, Symbol symbol, Ink from, Ink to, Ink tint,
        bool centred = false, bool snowy = false, Func<string>? label = null) : base(frame, Role.Slider, name, static () => { }, static _ => { })
    {
        (this.min, this.max, this.get, this.set, this.symbol, this.tint, this.centred, this.label) = (min, max, get, set, symbol, tint, centred, label);
        colours = [from, to];
        fill = Gradient.Evenly(from, to);
        height = snowy ? 12 : 7;
        Draw = Render;
        Bleed = 12;
        // Core Animation measures a line emitter's direction from the line's normal: these flakes drift left along the
        // top of the track, and the wind's dots drop from its left end.
        if (snowy) drizzle = new(18, 2.6, 11, 6, Math.PI, .3, .24, .14, .88, 0, 0, Ink.White, () => new(Frame.X + 2 + Rng.Unit() * FillWidth, TrackTop - 2));
        if (centred) drizzle = new(12, 2.2, 16, 8, Math.PI / 2, .2, .20, .10, .72, 0, 0, Ink.Cal(.78, .96, 1), () => new(Frame.X + 7.5 + Rng.Unit(), Frame.MidY));
        IsLive = drizzle is not null;
        Watch = () => get().GetHashCode();
    }

    public override string? Value => label?.Invoke().Trim() ?? $"{Fraction * 100:0}%";
    private double Fraction => Math.Clamp((get() - min) / (max - min), 0, 1);
    private double ThumbX => Frame.X + Thumb / 2 + Fraction * (Frame.Width - Thumb);
    private double TrackTop => Frame.Y + (Frame.Height - height) / 2;
    private double FillWidth => Math.Max(height, ThumbX - Frame.X);

    public void Advance(double dt) => drizzle?.Advance(dt);
    public void Prepare() => drizzle?.Prepare();

    private void Render(Canvas c)
    {
        var track = new Box(Frame.X + 2, TrackTop, Frame.Width - 4, height);
        var rim = Ink.White.WithAlpha(.14);
        var shape = VectorPath.Rounded(track, height / 2);
        c.Fill(shape, centred ? Ink.Cal(.16, .34, .38, .55) : Ink.White.WithAlpha(.12));
        if (centred)
        {
            c.FillLinear(shape, breeze, new(track.X, 0), new(track.MaxX, 0));
            c.Save();
            c.Clip(shape);
            drizzle!.Paint(c);
            c.Restore();
        }
        c.Stroke(VectorPath.Rounded(track.Inset(.3, .3), height / 2 - .3), rim, .6);

        double middle = Frame.MidX, thumb = ThumbX;
        var filled = centred ? new Box(Math.Min(middle, thumb), track.Y, Math.Abs(thumb - middle), height) : new(track.X, track.Y, FillWidth, height);
        if (filled.Width > .01)
        {
            shape = VectorPath.Rounded(filled, Math.Min(height, filled.Width) / 2);
            c.FillLinear(shape, fill, new(filled.X, 0), new(filled.X + Frame.Width, 0));
            if (!centred && drizzle is not null)
            {
                c.Save();
                c.Clip(shape);
                drizzle.Paint(c);
                c.Restore();
            }
        }

        var knob = new Box(thumb - Thumb / 2, Frame.MidY - Thumb / 2, Thumb, Thumb);
        c.Shadow(VectorPath.Ellipse(knob), colours[1].WithAlpha(.65), 0, 0, 9);
        c.FillEllipse(knob, Ink.Cal(.94, .97, 1));
        c.Stroke(VectorPath.Ellipse(knob.Inset(.5, .5)), Ink.White, 1);
        Symbols.Draw(c, symbol, thumb, Frame.MidY, 1, tint);
    }

    public override void Enter() { }
    public override void Press(Pt p) => Drag(p);
    public override void Drag(Pt p) => set(min + Math.Clamp((p.X - Frame.X - Thumb / 2) / (Frame.Width - Thumb), 0, 1) * (max - min));
    public override void Release(Pt p) { }
    public override void Activate() { }
    public override void Step(int direction) => set(Math.Clamp(get() + direction * (max - min) / 20, min, max));
}

/// <summary>Minus, one of the friends with its count, plus. Clicking the middle sends all of them away or invites one.</summary>
internal sealed class Stepper : Control
{
    private readonly Icon icon;
    private readonly Func<int> count;
    private readonly Action<int> change;
    private bool hovered;

    public Stepper(Box frame, string name, Icon icon, Func<int> count, Action<int> change) : base(frame, Role.Stepper, name, static () => { }, static _ => { })
    {
        (this.icon, this.count, this.change) = (icon, count, change);
        Draw = Render;
        Watch = () => HashCode.Combine(count(), hovered);
    }

    public override string? Value => count().ToString();

    private void Render(Canvas c)
    {
        int n = count();
        var here = n > 0;
        Panel.Plate(c, Frame, 8, here ? Accent.Gold.Ink(hovered ? .28 : .18) : Ink.White.WithAlpha(hovered ? .09 : .04), here ? Accent.Gold.Ink(.50) : Panel.CardRim);
        Panel.Centre(c, "−", Frame.X + 10, Frame.Y + 16, 11, Face.Bold, here ? Panel.Title.WithAlpha(.82) : Panel.Soft.WithAlpha(.30));
        Panel.Centre(c, "+", Frame.MaxX - 10, Frame.Y + 16, 11, Face.Bold, n < SnowScene.MaxPerBuddy ? Accent.Gold.Ink() : Panel.Soft.WithAlpha(.35));
        var number = here ? n.ToString() : "";
        double width = 15 + Lettering.Width(number, Face.Semibold, 10.5), x = Frame.MidX - width / 2, baseline = Frame.Y + 15.5;
        c.Save();
        c.Fade(here ? 1 : .45);
        Icons.Draw(c, icon, x, baseline, 10.5);
        c.Restore();
        c.Text(number, x + 15, baseline, Face.Semibold, 10.5, Panel.Title);
    }

    public override void Enter() => hovered = true;
    public override void Leave() => hovered = false;
    public override void Reset() => hovered = false;
    public override void Press(Pt p) { }
    public override void Drag(Pt p) { }

    public override void Release(Pt p)
    {
        if (!Frame.Contains(p)) return;
        var at = (p.X - Frame.X) / Frame.Width;
        change(at < .30 ? -1 : at > .70 ? 1 : count() > 0 ? -count() : 1);
    }

    public override void Activate() => change(count() > 0 ? -count() : 1);
    public override void Step(int direction) => change(direction);
}

/// <summary>
/// Small drifting dots that behave like one Core Animation emitter cell: every "spread" is the full width of an even
/// distribution around its middle value, and an emitter that appears has already been running.
/// </summary>
internal sealed class Drizzle(double rate, double life, double speed, double speedSpread, double heading, double cone,
    double scale, double scaleSpread, double alpha, double alphaSpread, double alphaPerSecond, Ink colour, Func<Pt> birthplace)
{
    private struct Dot { public double X, Y, Vx, Vy, Radius, Alpha, Age; }

    private readonly List<Dot> dots = [];
    private double owed;

    private static double Around(double middle, double spread) => middle + (Rng.Unit() - .5) * spread;

    private void Add(double age)
    {
        var start = birthplace();
        var angle = heading + .78 * cone * Math.Sqrt(Rng.Unit()) * Math.Cos(2 * Math.PI * Rng.Unit());
        var pace = Around(speed, speedSpread);
        double vx = Math.Cos(angle) * pace, vy = Math.Sin(angle) * pace;
        dots.Add(new() { X = start.X + vx * age, Y = start.Y + vy * age, Vx = vx, Vy = vy, Radius = 5 * Around(scale, scaleSpread), Alpha = Around(alpha, alphaSpread), Age = age });
    }

    public void Prepare()
    {
        dots.Clear();
        owed = 0;
        for (var i = 0; i < rate * life; i++) Add((i + Rng.Unit()) / rate);
    }

    public void Advance(double dt)
    {
        dots.RemoveAll(d => d.Age + dt >= life);
        foreach (ref var d in System.Runtime.InteropServices.CollectionsMarshal.AsSpan(dots))
        {
            d.X += d.Vx * dt;
            d.Y += d.Vy * dt;
            d.Age += dt;
        }
        for (owed = Math.Min(owed + rate * dt, rate * life); owed >= 1; owed--) Add(0);
    }

    public void Paint(Canvas c)
    {
        foreach (var d in dots)
        {
            var a = d.Alpha + alphaPerSecond * d.Age;
            if (a > .004) c.FillEllipse(new(d.X - d.Radius, d.Y - d.Radius, d.Radius * 2, d.Radius * 2), colour.WithAlpha(Math.Min(1, a)));
        }
    }
}
