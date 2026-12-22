using System;
using System.Buffers;
using System.Collections.Generic;

namespace Hearthfall;

/// <summary>An item in the scene tree. Position, scale, rotation, opacity and depth all combine with the parent's.</summary>
internal class Node
{
    private readonly List<Node> children = [];
    private List<Running>? running;

    public Pt Position;
    public double ZPosition, ZRotation, XScale = 1, YScale = 1, Alpha = 1;
    public bool IsHidden, IsPaused;

    private sealed class Running(Motion.Playing playing, string? key, Action? completion)
    {
        public readonly Motion.Playing Playing = playing;
        public readonly string? Key = key;
        public readonly Action? Completion = completion;
        public bool Started, Cancelled;
    }

    public Node? Parent { get; private set; }
    public IReadOnlyList<Node> Children => children;

    public double X { get => Position.X; set => Position = Position with { X = value }; }
    public double Y { get => Position.Y; set => Position = Position with { Y = value }; }

    public void AddChild(Node child)
    {
        child.RemoveFromParent();
        child.Parent = this;
        children.Add(child);
    }

    public void RemoveFromParent()
    {
        Parent?.children.Remove(this);
        Parent = null;
    }

    public void RemoveAllChildren()
    {
        foreach (var child in children) child.Parent = null;
        children.Clear();
    }

    public void SetScale(double scale) => XScale = YScale = scale;

    /// <summary>Maps this node's coordinates to its parent's.</summary>
    public Affine Local
    {
        get
        {
            if (ZRotation == 0) return new(XScale, 0, 0, YScale, Position.X, Position.Y);
            var (s, c) = Math.SinCos(ZRotation);
            return new(XScale * c, XScale * s, -YScale * s, YScale * c, Position.X, Position.Y);
        }
    }

    private Affine ToRoot()
    {
        var t = Local;
        for (var n = Parent; n is not null; n = n.Parent) t = t.Then(n.Local);
        return t;
    }

    /// <summary>Converts a point in this node's coordinates to another node's.</summary>
    public Pt Convert(Pt point, Node to) => to.ToRoot().Inverse().Apply(ToRoot().Apply(point));

    public void Run(Motion motion, string? key = null, Action? completion = null)
    {
        if (key is not null) RemoveMotion(key);
        (running ??= []).Add(new(motion.Start(), key, completion));
    }

    public bool HasMotion(string key) => running?.Exists(r => r.Key == key && !r.Cancelled) ?? false;

    public void RemoveMotion(string key)
    {
        if (running is null) return;
        foreach (var r in running) if (r.Key == key) r.Cancelled = true;
        running.RemoveAll(r => r.Cancelled);
    }

    public void RemoveAllMotions()
    {
        if (running is null) return;
        foreach (var r in running) r.Cancelled = true;
        running.Clear();
    }

    internal void CollectMoving(List<Node> into)
    {
        if (IsPaused) return;
        if (running is { Count: > 0 }) into.Add(this);
        foreach (var child in children) child.CollectMoving(into);
    }

    internal bool IsInside(Node root)
    {
        for (var n = this; n is not null; n = n.Parent) if (ReferenceEquals(n, root)) return true;
        return false;
    }

    internal void Advance(double seconds)
    {
        if (running is null) return;
        // Animations can add or remove others while they run, so step through a copy.
        var count = running.Count;
        var current = ArrayPool<Running>.Shared.Rent(count);
        running.CopyTo(current);
        for (var i = 0; i < count; i++)
        {
            var r = current[i];
            if (r.Cancelled) continue;
            // An animation starts on the frame it was added, so it has no time to use yet.
            var time = r.Started ? seconds : 0;
            r.Started = true;
            if (!r.Playing.Advance(this, ref time) || r.Cancelled) continue;
            running.Remove(r);
            r.Completion?.Invoke();
        }
        ArrayPool<Running>.Shared.Return(current, clearArray: true);
    }
}

/// <summary>A filled and stroked path. As in SpriteKit, a new shape has a one-point white outline and no fill.</summary>
internal sealed class ShapeNode : Node
{
    public VectorPath? Path;
    public Ink Fill = Ink.Clear, Stroke = Ink.White;
    public double LineWidth = 1, GlowWidth;
    public Cap LineCap;
    /// <summary>Replaces the fill with colours that run from the bottom of the path to its top.</summary>
    public uint[]? FillRamp;

    // Coverage from the last frame, reused while the shape has not changed on screen.
    internal readonly Mask FillMask = new(), StrokeMask = new();
    internal ShapeKey FillKey, StrokeKey;

    public ShapeNode() { }
    public ShapeNode(VectorPath path) => Path = path;

    /// <summary>A shape with a fill and no outline.</summary>
    public ShapeNode(VectorPath path, Ink fill) { Path = path; Fill = fill; Stroke = Ink.Clear; }

    public static ShapeNode Circle(double radius) => new(VectorPath.Circle(radius));
    public static ShapeNode Ellipse(double width, double height) => new(VectorPath.Ellipse(Box.Centered(width, height)));
    public static ShapeNode Rect(double width, double height, double corner = 0) => new(VectorPath.Rounded(Box.Centered(width, height), corner));
}

/// <summary>Everything that decides a shape's coverage. The offsets are the sub-pixel part of its position.</summary>
internal readonly record struct ShapeKey(VectorPath? Path, float A, float B, float C, float D, float X, float Y, float Width, float Glow, Cap Cap, int Surface);

/// <summary>A textured rectangle centred on its position.</summary>
internal sealed class SpriteNode : Node
{
    public Texture Texture;
    public Sz Size;
    public Ink Tint = Ink.White;
    public bool Additive;
    /// <summary>Snaps to whole pixels. For unrotated tiles and full-screen images, which then draw much faster.</summary>
    public bool Aligned;

    public SpriteNode(Texture texture) { Texture = texture; Size = texture.Size; }
    public SpriteNode(Texture texture, Sz size) { Texture = texture; Size = size; }
}

/// <summary>The root of a scene, advanced once per frame.</summary>
internal class Stage(Sz size) : Node
{
    private readonly List<Node> moving = [];
    private double? last;

    public Sz Size { get; set; } = size;

    protected virtual void Update(double time) { }

    /// <summary>Runs one frame of scene logic, then its animations.</summary>
    public void Tick(double time)
    {
        var elapsed = last is { } l ? Math.Max(0, time - l) : 0;
        last = time;
        if (IsPaused) return;
        Update(time);
        moving.Clear();
        CollectMoving(moving);
        foreach (var node in moving) if (node.IsInside(this)) node.Advance(elapsed);
    }
}
