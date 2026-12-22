using System;

namespace Hearthfall;

internal enum Timing { Linear, EaseIn, EaseOut, EaseInEaseOut }

/// <summary>
/// A reusable animation, matching SpriteKit's actions: steps in a sequence pass their leftover time on,
/// so timings do not drift with the frame rate.
/// </summary>
internal abstract class Motion
{
    public double Duration { get; protected init; }
    public Timing Timing { get; init; }

    /// <summary>Playback state for one node.</summary>
    internal abstract class Playing
    {
        /// <summary>Uses up to <paramref name="time"/> seconds and leaves the rest. Returns true once finished.</summary>
        public abstract bool Advance(Node node, ref double time);
    }

    internal abstract Playing Start();

    public static Motion MoveTo(double x, double y, double duration, Timing timing = Timing.Linear) => new Tween(duration, timing, n =>
    {
        var from = n.Position;
        return t => n.Position = new(from.X + (x - from.X) * t, from.Y + (y - from.Y) * t);
    });

    public static Motion MoveTo(Pt to, double duration, Timing timing = Timing.Linear) => MoveTo(to.X, to.Y, duration, timing);

    public static Motion MoveToX(double x, double duration, Timing timing = Timing.Linear) => new Tween(duration, timing, n =>
    {
        var from = n.Position.X;
        return t => n.Position = n.Position with { X = from + (x - from) * t };
    });

    public static Motion MoveBy(double dx, double dy, double duration, Timing timing = Timing.Linear) => new Tween(duration, timing, n =>
    {
        double done = 0;
        return t => { n.Position = new(n.Position.X + dx * (t - done), n.Position.Y + dy * (t - done)); done = t; };
    });

    public static Motion RotateTo(double angle, double duration, Timing timing = Timing.Linear) => new Tween(duration, timing, n =>
    {
        var from = n.ZRotation;
        return t => n.ZRotation = from + (angle - from) * t;
    });

    public static Motion RotateBy(double angle, double duration) => new Tween(duration, Timing.Linear, n =>
    {
        double done = 0;
        return t => { n.ZRotation += angle * (t - done); done = t; };
    });

    public static Motion ScaleTo(double scale, double duration) => new Tween(duration, Timing.Linear, n =>
    {
        double x = n.XScale, y = n.YScale;
        return t => { n.XScale = x + (scale - x) * t; n.YScale = y + (scale - y) * t; };
    });

    public static Motion ScaleXTo(double scale, double duration) => new Tween(duration, Timing.Linear, n =>
    {
        var x = n.XScale;
        return t => n.XScale = x + (scale - x) * t;
    });

    public static Motion ScaleYTo(double scale, double duration) => new Tween(duration, Timing.Linear, n =>
    {
        var y = n.YScale;
        return t => n.YScale = y + (scale - y) * t;
    });

    public static Motion FadeTo(double alpha, double duration) => new Tween(duration, Timing.Linear, n =>
    {
        var from = n.Alpha;
        return t => n.Alpha = from + (alpha - from) * t;
    });

    public static Motion FadeIn(double duration) => FadeTo(1, duration);
    public static Motion FadeOut(double duration) => FadeTo(0, duration);

    /// <summary>Moves along a path at an even speed.</summary>
    public static Motion Follow(VectorPath path, double duration, Timing timing = Timing.Linear) =>
        new Tween(duration, timing, n => t => n.Position = path.PointAt(t));

    public static Motion Custom(double duration, Action<Node, double> step) =>
        new Tween(duration, Timing.Linear, n => t => step(n, t * duration));

    public static Motion Wait(double duration) => new Tween(duration, Timing.Linear, _ => _ => { });
    public static Motion Run(Action block) => new Instant(_ => block());
    public static Motion Remove() => new Instant(n => n.RemoveFromParent());
    public static Motion Hide() => new Instant(n => n.IsHidden = true);
    public static Motion Unhide() => new Instant(n => n.IsHidden = false);
    public static Motion Sequence(params Motion[] steps) => new Chain(steps);
    public static Motion Group(params Motion[] together) => new Bundle(together);
    public static Motion Repeat(Motion motion, int count) => new Loop(motion, count);
    public static Motion Forever(Motion motion) => new Loop(motion, int.MaxValue);

    // SpriteKit's easing curves, recovered from its own playback.
    private static double Ease(Timing timing, double t) => timing switch
    {
        Timing.EaseIn => t * t * (2 - t),
        Timing.EaseOut => 1 - (1 - t) * (1 - t) * (1 + t),
        Timing.EaseInEaseOut => t * t * (3 - 2 * t),
        _ => t,
    };

    private sealed class Tween : Motion
    {
        private readonly Func<Node, Action<double>> begin;
        public Tween(double duration, Timing timing, Func<Node, Action<double>> begin) { Duration = Math.Max(0, duration); Timing = timing; this.begin = begin; }
        internal override Playing Start() => new State(this);

        private sealed class State(Tween motion) : Playing
        {
            private double elapsed;
            private Action<double>? step;

            public override bool Advance(Node node, ref double time)
            {
                step ??= motion.begin(node);
                elapsed += time;
                // As in SpriteKit, even a step of no length waits for some time to pass.
                var done = elapsed > 0 && elapsed >= motion.Duration - 1e-9;
                time = done ? Math.Max(0, elapsed - motion.Duration) : 0;
                step(done ? 1 : motion.Duration > 0 ? Ease(motion.Timing, elapsed / motion.Duration) : 0);
                return done;
            }
        }
    }

    private sealed class Instant(Action<Node> act) : Motion
    {
        internal override Playing Start() => new State(act);

        private sealed class State(Action<Node> act) : Playing
        {
            public override bool Advance(Node node, ref double time) { act(node); return true; }
        }
    }

    private sealed class Chain : Motion
    {
        private readonly Motion[] steps;
        public Chain(Motion[] steps) { this.steps = steps; foreach (var s in steps) Duration += s.Duration; }
        internal override Playing Start() => new State(steps);

        private sealed class State(Motion[] steps) : Playing
        {
            private int index;
            private Playing? current;

            public override bool Advance(Node node, ref double time)
            {
                while (index < steps.Length)
                {
                    current ??= steps[index].Start();
                    if (!current.Advance(node, ref time)) return false;
                    current = null;
                    index++;
                }
                return true;
            }
        }
    }

    private sealed class Bundle : Motion
    {
        private readonly Motion[] together;
        public Bundle(Motion[] together) { this.together = together; foreach (var m in together) Duration = Math.Max(Duration, m.Duration); }
        internal override Playing Start() => new State(together);

        private sealed class State : Playing
        {
            private readonly Playing?[] playing;
            public State(Motion[] together) => playing = Array.ConvertAll(together, m => (Playing?)m.Start());

            public override bool Advance(Node node, ref double time)
            {
                double available = time, left = time;
                var done = true;
                for (var i = 0; i < playing.Length; i++)
                {
                    if (playing[i] is not { } p) continue;
                    var own = available;
                    if (p.Advance(node, ref own)) { playing[i] = null; left = Math.Min(left, own); } else done = false;
                }
                time = done ? left : 0;
                return done;
            }
        }
    }

    private sealed class Loop : Motion
    {
        private readonly Motion body;
        private readonly int count;
        public Loop(Motion body, int count) { this.body = body; this.count = count; Duration = count == int.MaxValue ? double.PositiveInfinity : body.Duration * count; }
        internal override Playing Start() => new State(this);

        private sealed class State(Loop loop) : Playing
        {
            private int finished;
            private Playing? current;

            public override bool Advance(Node node, ref double time)
            {
                while (finished < loop.count)
                {
                    current ??= loop.body.Start();
                    if (!current.Advance(node, ref time)) return false;
                    current = null;
                    if (loop.count != int.MaxValue) finished++;
                    // A repeat with no duration of its own would otherwise never yield.
                    else if (loop.body.Duration <= 0) return false;
                }
                return true;
            }
        }
    }
}
