using System;
using System.Collections.Generic;

namespace Hearthfall;

/// <summary>A layer of ice crystals over the screen that the pointer scrapes away. It stays clear until frost is turned on again.</summary>
internal sealed class FrostEffect : Node
{
    private const double Step = 40;
    private readonly List<SpriteNode> tiles = [];
    private int columns;
    private Sz canvas;
    private Pt? lastBrush;
    private Texture[]? textures;

    public FrostEffect()
    {
        ZPosition = 24;
        IsHidden = true;
    }

    public bool IsEnabled
    {
        get => !IsHidden;
        set
        {
            IsHidden = !value;
            lastBrush = null;
            if (value) MakeFrost();
            else { RemoveAllChildren(); tiles.Clear(); }
        }
    }

    public void Layout(Sz size)
    {
        if (size == canvas) return;
        canvas = size;
        if (IsEnabled) MakeFrost();
    }

    private void MakeFrost()
    {
        lastBrush = null;
        RemoveAllChildren();
        tiles.Clear();
        if (canvas.Width <= 0 || canvas.Height <= 0) return;
        columns = (int)Math.Ceiling(canvas.Width / Step);
        var rows = (int)Math.Ceiling(canvas.Height / Step);
        if (textures is null)
        {
            var texture = MakeTexture();
            textures = [texture, texture.Turned(1), texture.Turned(2), texture.Turned(3)];
        }
        for (var row = 0; row < rows; row++)
            for (var column = 0; column < columns; column++)
            {
                var tile = new SpriteNode(textures[(row + column * 3) % 4], new(Step, Step))
                {
                    Position = new((column + .5) * Step, (row + .5) * Step),
                    Alpha = .47 + (row * 7 + column * 13) % 9 * .035,
                    Aligned = true,
                };
                tiles.Add(tile);
                AddChild(tile);
            }
    }

    public void Brush(Pt point)
    {
        if (tiles.Count == 0 || !new Box(0, 0, canvas.Width, canvas.Height).Contains(point)) { lastBrush = null; return; }
        var previous = lastBrush ?? point;
        var distance = (point - previous).Length;
        if (lastBrush is not null && distance < 4) return;
        var samples = Math.Max(1, (int)Math.Ceiling(distance / 24));
        for (var sample = 0; sample <= samples; sample++)
        {
            var centre = previous + (point - previous) * ((double)sample / samples);
            int column = (int)(centre.X / Step), row = (int)(centre.Y / Step);
            for (var y = Math.Max(0, row - 2); y <= row + 2; y++)
                for (var x = Math.Max(0, column - 2); x <= Math.Min(columns - 1, column + 2); x++)
                {
                    var index = y * columns + x;
                    if (index >= tiles.Count) continue;
                    var tile = tiles[index];
                    if (tile.Alpha > 0 && !tile.HasMotion("scrape") && (tile.Position - centre).Length < 66)
                        tile.Run(Motion.FadeOut(.15), "scrape");
                }
        }
        lastBrush = point;
    }

    internal static Texture MakeTexture() => Texture.Make(80, 80, c =>
    {
        c.Fill(new Box(0, 0, 80, 80), Ink.Rgb(.67, .88, 1, .40));
        var branches = new VectorPath();
        foreach (var start in new Pt[] { new(18, 28), new(54, 53) })
            for (var i = 0; i < 6; i++)
            {
                var angle = i * Math.PI / 3;
                var direction = new Pt(Math.Cos(angle), Math.Sin(angle));
                branches.Move(start).Line(start + direction * 24);
                foreach (var sign in new[] { -1, 1 })
                {
                    var fork = start + direction * 16;
                    var turn = angle + sign * Math.PI * .64;
                    branches.Move(fork).Line(fork.X + Math.Cos(turn) * 7, fork.Y + Math.Sin(turn) * 7);
                }
            }
        c.Stroke(branches, Ink.Gray(1, .48), 1);
    });
}
