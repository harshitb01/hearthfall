using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Hearthfall;

/// <summary>
/// Draws a scene tree into a surface. Only tiles that were painted in the previous frame are cleared, and work is
/// split into horizontal bands so large screens can use several cores.
/// </summary>
internal sealed class Renderer
{
    private const int Tile = 32, Band = 96;

    private struct Item
    {
        public Node Node;
        public Affine ToPixels;
        public double Z;
        public float Alpha;
        public int Order, X0, Y0, X1, Y1;
    }

    private Item[] items = new Item[1024];
    private int count;
    private int[] order = new int[1024];
    private bool[] painted = [], painting = [];
    private int columns, rows;
    private Surface? target;
    // Goes into every shape's key, so coverage drawn for one surface is never used on another.
    private static int generations;
    private int generation;

    /// <summary>The pixel area that changed in the last frame.</summary>
    public Box Changed { get; private set; }

    /// <summary>
    /// Draws one frame. The stage's top left corner lands on the surface's, so a surface may cover just the top of a stage.
    /// A backdrop is an image of the same size that shows wherever nothing is drawn, and an overlay goes on top of everything.
    /// </summary>
    public void Render(Stage stage, Surface surface, double pixelsPerPoint, uint background = 0, Surface? backdrop = null, Surface? overlay = null)
    {
        if (!ReferenceEquals(surface, target)) Attach(surface);
        count = 0;
        // Points are y-up from the bottom left; pixels are y-down from the top left.
        Collect(stage, new(pixelsPerPoint, 0, 0, -pixelsPerPoint, 0, Math.Round(stage.Size.Height * pixelsPerPoint)), 0, 1);
        if (order.Length < items.Length) order = new int[items.Length];
        for (var i = 0; i < count; i++) order[i] = i;
        var all = items;
        Array.Sort(order, 0, count, Comparer<int>.Create((a, b) =>
        {
            var z = all[a].Z.CompareTo(all[b].Z);
            return z != 0 ? z : all[a].Order.CompareTo(all[b].Order);
        }));

        var busy = count > 200;
        if (busy) Parallel.For(0, count, i => Prepare(ref all[i], surface));
        else for (var i = 0; i < count; i++) Prepare(ref all[i], surface);

        Array.Clear(painting);
        long area = 0;
        for (var i = 0; i < count; i++)
        {
            MarkTiles(in items[i]);
            area += (long)(items[i].X1 - items[i].X0) * (items[i].Y1 - items[i].Y0);
        }
        busy |= area > 250_000;
        MeasureChange();

        var bands = (surface.Height + Band - 1) / Band;
        if (busy) Parallel.For(0, bands, b => Paint(surface, b * Band, Math.Min(surface.Height, (b + 1) * Band), background, backdrop, overlay));
        else for (var b = 0; b < bands; b++) Paint(surface, b * Band, Math.Min(surface.Height, (b + 1) * Band), background, backdrop, overlay);
        (painted, painting) = (painting, painted);
    }

    /// <summary>Has a strip drawn again in the next frame, because the backdrop or overlay changed there.</summary>
    public void Refresh(int top, int bottom)
    {
        if (target is null) return;
        int first = Math.Clamp(top / Tile, 0, rows), last = Math.Clamp((bottom + Tile - 1) / Tile, first, rows);
        painted.AsSpan(first * columns, (last - first) * columns).Fill(true);
    }

    private void Attach(Surface surface)
    {
        target = surface;
        generation = ++generations;
        columns = (surface.Width + Tile - 1) / Tile;
        rows = (surface.Height + Tile - 1) / Tile;
        painted = new bool[columns * rows];
        painting = new bool[columns * rows];
        // Unknown contents, so clear everything once.
        Array.Fill(painted, true);
    }

    private void Collect(Node node, in Affine parent, double z, double alpha)
    {
        if (node.IsHidden) return;
        alpha *= Math.Clamp(node.Alpha, 0, 1);
        if (alpha < .002) return;
        var t = node.Local.Then(parent);
        z += node.ZPosition;
        if (node is SpriteNode || node is ShapeNode { Path: not null })
        {
            if (count == items.Length) Array.Resize(ref items, count * 2);
            items[count] = new() { Node = node, ToPixels = t, Z = z, Alpha = (float)alpha, Order = count };
            count++;
        }
        var children = node.Children;
        for (var i = 0; i < children.Count; i++) Collect(children[i], t, z, alpha);
    }

    // Positions are rounded to a quarter pixel so that shapes which have barely moved keep their coverage.
    private static double Snap(double v) => Math.Round(v * 4) / 4;

    private void Prepare(ref Item item, Surface surface)
    {
        if (item.Node is SpriteNode sprite)
        {
            var b = item.ToPixels.Bounds(Box.Centered(sprite.Size.Width, sprite.Size.Height));
            SetBounds(ref item, b.X - 1, b.Y - 1, b.MaxX + 1, b.MaxY + 1, surface);
            return;
        }
        var shape = (ShapeNode)item.Node;
        var path = shape.Path!;
        double x = Snap(item.ToPixels.X), y = Snap(item.ToPixels.Y), wholeX = Math.Floor(x), wholeY = Math.Floor(y);
        var placed = item.ToPixels with { X = x, Y = y };
        item.ToPixels = placed;
        double scale = placed.Scale;
        item.X0 = item.Y0 = int.MaxValue;
        item.X1 = item.Y1 = int.MinValue;
        if (scale < 1e-4) { item.X0 = item.X1 = item.Y0 = item.Y1 = 0; return; }
        if (shape.Fill.A > 0 || shape.FillRamp is not null)
        {
            var key = new ShapeKey(path, (float)placed.A, (float)placed.B, (float)placed.C, (float)placed.D, (float)(x - wholeX), (float)(y - wholeY), 0, 0, Cap.Butt, generation);
            if (!Reuse(shape.FillMask, ref shape.FillKey, key, wholeX, wholeY)) Raster.Fill(shape.FillMask, path.Flatten(scale), placed, surface.Width, surface.Height);
            Include(ref item, shape.FillMask);
        }
        else shape.FillMask.Forget();
        if (shape.Stroke.A > 0 && shape.LineWidth > 0)
        {
            var (zero, one) = Raster.StrokeFalloff(shape.LineWidth, shape.GlowWidth);
            var key = new ShapeKey(path, (float)placed.A, (float)placed.B, (float)placed.C, (float)placed.D, (float)(x - wholeX), (float)(y - wholeY), (float)shape.LineWidth, (float)shape.GlowWidth, shape.LineCap, generation);
            if (!Reuse(shape.StrokeMask, ref shape.StrokeKey, key, wholeX, wholeY))
                Raster.Stroke(shape.StrokeMask, path.Flatten(scale), placed, zero * scale, one * scale, shape.LineCap, surface.Width, surface.Height);
            Include(ref item, shape.StrokeMask);
        }
        else shape.StrokeMask.Forget();
        if (item.X0 >= item.X1) item.X0 = item.X1 = item.Y0 = item.Y1 = 0;
    }

    /// <summary>
    /// True if the last frame's coverage still fits. A whole-pixel move only shifts the mask, provided none of it was cut off
    /// by the screen edge.
    /// </summary>
    private static bool Reuse(Mask mask, ref ShapeKey stored, in ShapeKey key, double x, double y)
    {
        if (stored == key && mask.OriginX is { } ox && mask.OriginY is { } oy)
        {
            int dx = (int)(x - ox), dy = (int)(y - oy);
            if (dx == 0 && dy == 0) return true;
            int left = mask.X + dx, top = mask.Y + dy;
            if (!mask.Clipped && !mask.IsEmpty && left >= 0 && top >= 0 && left + mask.Width <= mask.SurfaceWidth && top + mask.Height <= mask.SurfaceHeight)
            {
                mask.X = left; mask.Y = top;
                mask.OriginX = x; mask.OriginY = y;
                return true;
            }
        }
        stored = key;
        mask.OriginX = x;
        mask.OriginY = y;
        return false;
    }

    private static void Include(ref Item item, Mask mask)
    {
        if (mask.IsEmpty) return;
        item.X0 = Math.Min(item.X0, mask.X); item.Y0 = Math.Min(item.Y0, mask.Y);
        item.X1 = Math.Max(item.X1, mask.X + mask.Width); item.Y1 = Math.Max(item.Y1, mask.Y + mask.Height);
    }

    private static void SetBounds(ref Item item, double x0, double y0, double x1, double y1, Surface surface)
    {
        item.X0 = (int)Math.Clamp(Math.Floor(x0), 0, surface.Width); item.X1 = (int)Math.Clamp(Math.Ceiling(x1), 0, surface.Width);
        item.Y0 = (int)Math.Clamp(Math.Floor(y0), 0, surface.Height); item.Y1 = (int)Math.Clamp(Math.Ceiling(y1), 0, surface.Height);
    }

    private void MarkTiles(in Item item)
    {
        if (item.X0 >= item.X1 || item.Y0 >= item.Y1) return;
        int x0 = item.X0 / Tile, x1 = (item.X1 - 1) / Tile, y1 = (item.Y1 - 1) / Tile;
        for (var y = item.Y0 / Tile; y <= y1; y++) painting.AsSpan(y * columns + x0, x1 - x0 + 1).Fill(true);
    }

    private void MeasureChange()
    {
        int x0 = columns, y0 = rows, x1 = 0, y1 = 0;
        for (var y = 0; y < rows; y++)
            for (var x = 0; x < columns; x++)
            {
                if (!painted[y * columns + x] && !painting[y * columns + x]) continue;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1);
                y0 = Math.Min(y0, y); y1 = Math.Max(y1, y + 1);
            }
        if (x0 >= x1) { Changed = Box.Zero; return; }
        int right = Math.Min(target!.Width, x1 * Tile), bottom = Math.Min(target.Height, y1 * Tile);
        Changed = new(x0 * Tile, y0 * Tile, right - x0 * Tile, bottom - y0 * Tile);
    }

    private void Paint(Surface surface, int top, int bottom, uint background, Surface? backdrop, Surface? overlay)
    {
        if (overlay is null) Restore(painted, painted); else Restore(painted, painting);

        void Restore(bool[] here, bool[] orHere) => EachRun(here, orHere, top, bottom, surface.Width, (y, x0, x1) =>
        {
            if (backdrop is null) surface.Row(y)[x0..x1].Fill(background);
            else backdrop.Row(y)[x0..x1].CopyTo(surface.Row(y)[x0..x1]);
        });
        for (var i = 0; i < count; i++)
        {
            ref var item = ref items[order[i]];
            if (item.Y1 <= top || item.Y0 >= bottom || item.X0 >= item.X1) continue;
            if (item.Node is SpriteNode sprite) Paint(surface, sprite, in item, top, bottom);
            else Paint(surface, (ShapeNode)item.Node, in item, top, bottom);
        }
        if (overlay is not null) EachRun(painted, painting, top, bottom, surface.Width, (y, x0, x1) => surface.LayRow(overlay, y, x0, x1));
    }

    // Visits the pixel rows of all tiles marked in either list. Bands are a whole number of tiles tall.
    private void EachRun(bool[] marks, bool[] others, int top, int bottom, int width, Action<int, int, int> visit)
    {
        for (int row = top / Tile; row * Tile < bottom; row++)
            for (var column = 0; column < columns;)
            {
                var i = row * columns + column;
                if (!marks[i] && !others[i]) { column++; continue; }
                var first = column;
                while (column < columns && (marks[row * columns + column] || others[row * columns + column])) column++;
                for (var y = row * Tile; y < Math.Min(bottom, (row + 1) * Tile); y++) visit(y, first * Tile, Math.Min(width, column * Tile));
            }
    }

    private static void Paint(Surface surface, ShapeNode shape, in Item item, int top, int bottom)
    {
        if (shape.FillRamp is { } ramp)
        {
            var box = item.ToPixels.Bounds(shape.Path!.Bounds);
            surface.PaintRamp(shape.FillMask, ramp, box.MaxY, box.Y, item.Alpha, top, bottom);
        }
        else if (shape.Fill.A > 0) surface.Paint(shape.FillMask, shape.Fill.Premultiplied(item.Alpha), false, top, bottom);
        if (shape.Stroke.A > 0) surface.Paint(shape.StrokeMask, shape.Stroke.Premultiplied(item.Alpha), false, top, bottom);
    }

    private static void Paint(Surface surface, SpriteNode sprite, in Item item, int top, int bottom)
    {
        double w = sprite.Size.Width, h = sprite.Size.Height;
        var t = item.ToPixels;
        if (sprite.Aligned)
        {
            int left = (int)Math.Round(t.X - w * t.A / 2), upper = (int)Math.Round(t.Y + h * t.D / 2);
            int width = (int)Math.Round(t.X + w * t.A / 2) - left, height = (int)Math.Round(t.Y - h * t.D / 2) - upper;
            surface.Stamp(sprite.Texture.Fitted(width, height), left, upper, item.Alpha, sprite.Additive, top, bottom);
            return;
        }
        // Unit square with v pointing down the image, onto the node's y-up rectangle.
        surface.Draw(sprite.Texture, new Affine(w, 0, 0, -h, -w / 2, h / 2).Then(t), sprite.Tint, item.Alpha * sprite.Tint.A, sprite.Additive, top, bottom);
    }
}
