using System;
using System.Collections.Generic;
using System.Numerics;
using System.Windows;
using System.Windows.Media;

namespace Hearthfall.Windows;

internal sealed class WinterCanvas(Scene scene) : FrameworkElement
{
    private static readonly Dictionary<uint, SolidColorBrush> colors = [];
    private static readonly Brush Snow = Frozen(new LinearGradientBrush(Color.FromRgb(250, 254, 255),
        Color.FromRgb(171, 194, 216), 90));
    private static readonly Brush Ball = Frozen(new RadialGradientBrush(Color.FromRgb(255, 255, 255),
        Color.FromRgb(153, 180, 205)) { GradientOrigin = new(.28, .23) });
    private static readonly Brush Night = Frozen(new LinearGradientBrush(Color.FromArgb(104, 21, 43, 98),
        Colors.Transparent, 90));
    private static readonly Pen Wire = Frozen(new Pen(Solid(0xFF254C38), 1.2));
    private static readonly Pen Rain = Frozen(new Pen(Solid(0x919BC9FC), 1.35));
    private static readonly Pen IceLine = Frozen(new Pen(Solid(0x2ADDF4FF), .7));
    private static readonly uint[][] Lights =
    [
        [0xFFFF5852, 0xFFFFCB70, 0xFF60DB93, 0xFFFFE9BD],
        [0xFFFFB25E, 0xFFFFD68A, 0xFFFFF1C6],
        [0xFF8AF2FF, 0xFF689DFF, 0xFFD9EBFF],
        [0xFFFF74AB, 0xFF77FFD4, 0xFFD5A3FC, 0xFFFFE6EF],
    ];
    private static readonly uint[] Leaves = [0xDAEC6844, 0xEAC15729, 0xE8F9BD50, 0xE5D28036];
    private static readonly uint[] GiftColors = [0xFFDD4E69, 0xFF559D8B, 0xFF6A8BD1, 0xFFFFBA6C];
    private static readonly Brush[][] Halos = Array.ConvertAll(Lights,
        palette => Array.ConvertAll(palette, c => Frozen<Brush>(new RadialGradientBrush(
            Color.FromArgb(155, (byte)(c >> 16), (byte)(c >> 8), (byte)c), Colors.Transparent))));
    private Frame? taskbar;
    private Geometry? visibleLights;
    private bool drawLights;
    public bool ShowScene { get; set; } = true;

    public void SetOcclusion(Frame? taskbar, bool canDrawLights)
    {
        this.taskbar = taskbar;
        drawLights = canDrawLights;
        Geometry clip = new RectangleGeometry(new Rect(0, 0, scene.Width, Math.Min(86, scene.Height)));
        foreach (var window in scene.Windows)
        {
            var f = window.Bounds;
            if (f.Y > 86 || f.Bottom <= 0) continue;
            clip = Geometry.Combine(clip, new RectangleGeometry(new Rect(f.X, f.Y, f.Width, f.Height)),
                GeometryCombineMode.Exclude, null);
        }
        visibleLights = Frozen(clip);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (!ShowScene || scene.Width <= 0) return;
        if (taskbar is Frame f)
        {
            var screen = new RectangleGeometry(new Rect(0, 0, scene.Width, scene.Height));
            dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, screen,
                new RectangleGeometry(new Rect(f.X, f.Y, f.Width, f.Height))));
        }
        if (scene.Options.Lights && drawLights && visibleLights != null) DrawLights(dc);
        DrawAir(dc);
        foreach (var bank in scene.Banks) DrawBank(dc, bank);
        foreach (var prop in scene.Props)
            if (!prop.Hidden) DrawProp(dc, prop);
        if (scene.SantaX is float santa) DrawSanta(dc, santa, scene.SantaY);
        if (scene.PlowX is float plow) DrawPlow(dc, plow);
        foreach (var p in scene.Powder)
            Ellipse(dc, Solid(0xDDE8F1F8), p.Position.X, p.Position.Y, p.Size, p.Size * .71);
        if (scene.Options.Frost) DrawFrost(dc);
        if (taskbar.HasValue) dc.Pop();
    }

    private void DrawLights(DrawingContext dc)
    {
        dc.PushClip(visibleLights!);
        dc.DrawRectangle(Night, null, new Rect(0, 0, scene.Width, 86));
        var cycles = Math.Max(1, (int)MathF.Round(scene.Width / 145));
        var spacing = scene.Width / cycles;
        var palette = Math.Clamp(scene.Options.LightPalette, 0, Lights.Length - 1);
        var color = Lights[palette];
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            ctx.BeginFigure(new Point(0, 3), false, false);
            for (var i = 0; i < cycles; i++)
                ctx.QuadraticBezierTo(new((i + .5) * spacing, 32), new((i + 1) * spacing, 3), true, true);
        }
        dc.DrawGeometry(null, Wire, Frozen(path));
        for (var i = 0; i < cycles * 4; i++)
        {
            var phase = (i % 4 + .5) / 4;
            var x = (i / 4 + phase) * spacing;
            var y = 6 + 58 * phase * (1 - phase);
            var index = i % color.Length;
            var glow = .66 + Math.Sin(scene.Time * 2.5 + i * 1.17) * .25;
            dc.PushOpacity(glow);
            Ellipse(dc, Halos[palette][index], x, y + 2, 13, 12);
            dc.Pop();
            Rounded(dc, 0xFFC7AB69, x - 1.5, y - 4, 3, 3, 1);
            Ellipse(dc, Solid(color[index]), x, y + 1.8, 2.7, 3.7);
            Ellipse(dc, Brushes.White, x - .8, y + .25, .7, 1.05);
        }
        dc.Pop();
    }

    private void DrawAir(DrawingContext dc)
    {
        foreach (var p in scene.Air)
        {
            var x = p.Position.X;
            var y = p.Position.Y;
            switch (scene.Options.Weather)
            {
                case Weather.Snow:
                    Ellipse(dc, Solid(p.Size < 3 ? 0xB9F6FBFF : 0x83E7F4FF), x, y,
                        0.7 + p.Size * .31, .9 + p.Size * .43);
                    break;
                case Weather.Rain:
                    dc.DrawLine(Rain, new(x, y), new(x + 3 + scene.Options.Wind * 4, y + 12 + p.Size * 3));
                    break;
                case Weather.Leaves:
                    dc.PushTransform(new RotateTransform(scene.Time * 35 + p.Phase * 60, x, y));
                    Ellipse(dc, Solid(Leaves[(int)(p.Phase * 3) % Leaves.Length]), x, y, 4 + p.Size, 2 + p.Size * .5);
                    dc.DrawLine(Wire, new(x - 4, y), new(x + 6, y));
                    dc.Pop();
                    break;
                case Weather.Fireflies:
                    dc.PushOpacity(.2 + .66 * Math.Pow(.5 + .5 * Math.Sin(scene.Time * 2.1 + p.Phase), 2));
                    Ellipse(dc, Halos[1][1], x, y, 9, 9);
                    Ellipse(dc, Solid(0xFFFFF3A7), x, y, 1.65, 1.65);
                    dc.Pop();
                    break;
            }
        }
    }

    private static void DrawBank(DrawingContext dc, Bank bank)
    {
        var geometry = new StreamGeometry();
        var hasSnow = false;
        using (var ctx = geometry.Open())
        {
            for (var c = 0; c < bank.Depth.Length;)
            {
                if (bank.Covered[c] || bank.Depth[c] < .3f) { c++; continue; }
                hasSnow = true;
                ctx.BeginFigure(new(bank.X + c * Bank.ColumnWidth, bank.Y), true, true);
                while (c < bank.Depth.Length && !bank.Covered[c] && bank.Depth[c] >= .3f)
                {
                    var next = c + 1 < bank.Depth.Length && !bank.Covered[c + 1] && bank.Depth[c + 1] >= .3f;
                    var endX = next ? (bank.ColumnX(c) + bank.ColumnX(c + 1)) * .5f :
                        MathF.Min(bank.X + bank.Width, bank.X + (c + 1) * Bank.ColumnWidth);
                    var endY = next ? bank.Y - (bank.Depth[c] + bank.Depth[c + 1]) * .5f : bank.Y;
                    ctx.QuadraticBezierTo(new(bank.ColumnX(c), bank.Y - bank.Depth[c]), new(endX, endY), true, true);
                    c++;
                }
            }
        }
        if (hasSnow) dc.DrawGeometry(Snow, null, Frozen(geometry));
    }

    private void DrawProp(DrawingContext dc, Prop prop)
    {
        var p = prop.Position;
        dc.PushTransform(new TranslateTransform(p.X, p.Y));
        switch (prop.Kind)
        {
            case PropKind.Ball:
                Ellipse(dc, Ball, 0, 0, prop.Size, prop.Size);
                dc.PushTransform(new RotateTransform(prop.Angle * 57.3));
                for (var i = 0; i < 10; i++)
                {
                    var r = prop.Size * (.35 + (i % 3) * .19);
                    Ellipse(dc, Solid(0x558198B3), Math.Cos(i * 2.4) * r, Math.Sin(i * 2.4) * r,
                        Math.Max(.35, prop.Size * .041), Math.Max(.25, prop.Size * .031));
                }
                dc.Pop();
                if (prop.Below?.Below != null)
                {
                    Ellipse(dc, Solid(0xFF233249), -.24 * prop.Size, -.15 * prop.Size, 1.1, 1.1);
                    Ellipse(dc, Solid(0xFF233249), .24 * prop.Size, -.15 * prop.Size, 1.1, 1.1);
                    Polygon(dc, 0xFFFF9266, new(-.03 * prop.Size, 0), new(.47 * prop.Size, .15 * prop.Size),
                        new(-.02 * prop.Size, .25 * prop.Size));
                }
                else if (prop.Below != null)
                    Rounded(dc, 0xFFBE344E, -prop.Size * .76, -prop.Size * .73, 1.52 * prop.Size, 4, 2);
                break;
            case PropKind.Gift:
                DrawBox(dc, 0, 0, prop.Size * 2, GiftColors[prop.Style % GiftColors.Length]);
                break;
            case PropKind.Buddy:
                dc.PushTransform(new ScaleTransform(prop.Direction, 1));
                DrawBuddy(dc, prop.Style, Math.Sin(scene.Time * 9 + prop.Style) * (prop.Reaction > 0 ? 2.5 : 1.2));
                dc.Pop();
                break;
            case PropKind.Tree:
                DrawTree(dc);
                break;
        }
        dc.Pop();
    }

    private static void DrawBuddy(DrawingContext dc, int style, double hop)
    {
        var outfit = style switch
        {
            0 => 0xFFBC8053u, 1 => 0xFF27374Du, 2 => 0xFF9D5C42u,
            3 => 0xFFD28A4Cu, 4 => 0xFFF0F6FCu, _ => 0xFF328B63u
        };
        var head = style == 5 ? 0xFFFFD1ADu : outfit;
        var y = -Math.Abs(hop);
        Ellipse(dc, Solid(0x420C1725), 0, 16, 15, 2.3);
        Ellipse(dc, Solid(outfit), 0, y + 7, 12, 10);
        Ellipse(dc, Solid(style == 1 ? 0xFFFFAE62 : outfit), -7, y + 15, 5, 2.8);
        Ellipse(dc, Solid(style == 1 ? 0xFFFFAE62 : outfit), 7, y + 15, 5, 2.8);
        if (style is 0 or 2 or 4)
        {
            Ellipse(dc, Solid(outfit), -8, y - 9, 5, style == 0 ? 8 : 4);
            Ellipse(dc, Solid(outfit), 8, y - 9, 5, style == 0 ? 8 : 4);
        }
        if (style == 2)
        {
            var antler = Frozen(new Pen(Solid(0xFFDAB48B), 2));
            dc.DrawLine(antler, new(-7, y - 10), new(-11, y - 22));
            dc.DrawLine(antler, new(7, y - 10), new(11, y - 22));
            dc.DrawLine(antler, new(10, y - 18), new(14, y - 22));
            dc.DrawLine(antler, new(-10, y - 18), new(-14, y - 22));
        }
        if (style == 1) Ellipse(dc, Solid(0xFFEDF7FF), 1, y + 6, 8.5, 9.4);
        Ellipse(dc, Solid(head), 0, y - 4, 11, 9.5);
        if (style == 1) Ellipse(dc, Solid(0xFFEDF7FF), 1, y - 3, 8, 6.7);
        Ellipse(dc, Solid(0xFF172439), -3.7, y - 6, 1.25, 1.45);
        Ellipse(dc, Solid(0xFF172439), 4.9, y - 6, 1.25, 1.45);
        Ellipse(dc, Solid(style is 1 or 2 ? 0xFFFF785E : 0xFF633F45), 2, y - .4, 2.6, 1.8);
        Rounded(dc, 0xFFD74358, -10, y + 2.5, 20, 3.5, 1.6);
        Rounded(dc, 0xFFD74358, 5, y + 4, 3.7, 10, 1.5);
        if (style == 3)
        {
            Ellipse(dc, Solid(0xFFFFE3C1), -1, y + 9, 1.5, 1.5);
            Ellipse(dc, Solid(0xFFFFE3C1), -1, y + 13, 1.5, 1.5);
        }
        if (style == 5) Polygon(dc, 0xFFBD405A, new(-12, y - 10), new(2, y - 25), new(12, y - 10));
    }

    private void DrawTree(DrawingContext dc)
    {
        Rounded(dc, 0xFF996244, -4, 20, 8, 13, 1);
        Polygon(dc, 0xFF235F55, new(-24, 25), new(0, -19), new(24, 25));
        Polygon(dc, 0xFF2B8268, new(-19, 12), new(0, -29), new(19, 12));
        Polygon(dc, 0xFF39A382, new(-13, -2), new(0, -33), new(13, -2));
        Ellipse(dc, Solid(0xFFFFDB80), 0, -34, 3.4, 3.4);
        for (var i = 0; i < 9; i++)
        {
            var y = i * 4.8 - 21;
            var x = Math.Sin(i * 5.3) * (y + 31) * .38;
            var light = Lights[0][i % 4];
            if ((i + (int)scene.Time) % 3 == 0) Ellipse(dc, Halos[0][i % 4], x, y, 6, 6);
            Ellipse(dc, Solid(light), x, y, 1.8, 1.9);
        }
        DrawBox(dc, -13, 28, 10, 0xFFDB5B76);
        DrawBox(dc, 13, 29, 9, 0xFF6695C7);
    }

    private static void DrawBox(DrawingContext dc, double x, double y, double size, uint color)
    {
        Rounded(dc, color, x - size / 2, y - size / 2, size, size, 2);
        Rounded(dc, 0xFFFFDB89, x - size * .085, y - size / 2, size * .17, size, .6);
        Rounded(dc, 0xFFFFDB89, x - size / 2, y - size * .08, size, size * .16, .6);
        Ellipse(dc, Solid(0xFFFFDB89), x - size * .10, y - size * .52, size * .13, size * .12);
        Ellipse(dc, Solid(0xFFFFDB89), x + size * .10, y - size * .52, size * .13, size * .12);
    }

    private void DrawSanta(DrawingContext dc, double x, double y)
    {
        dc.PushTransform(new TranslateTransform(x, y));
        var tether = Frozen(new Pen(Solid(0xFFF2BC75), 1.2));
        dc.DrawLine(tether, new(-10, -3), new(142, -12));
        Rounded(dc, 0xFFBC2948, -36, -2, 59, 18, 8);
        Rounded(dc, 0xFFF9C474, -34, 12, 63, 3, 1.5);
        dc.DrawLine(tether, new(-33, 22), new(33, 22));
        dc.DrawLine(tether, new(-22, 13), new(-16, 22));
        dc.DrawLine(tether, new(17, 13), new(23, 22));
        Ellipse(dc, Solid(0xFFE44B5E), -4, -8, 12, 14);
        Ellipse(dc, Solid(0xFFFFCAAD), 3, -19, 8, 8);
        Ellipse(dc, Brushes.White, 6, -13, 7.2, 6.4);
        Polygon(dc, 0xFFD53D57, new(-8, -21), new(3, -36), new(12, -22));
        Rounded(dc, 0xFFF8FBFF, -8, -24, 20, 4, 2);
        DrawBox(dc, -22, -5, 11, 0xFF5FA88C);
        for (var i = 0; i < 3; i++)
        {
            dc.PushTransform(new TranslateTransform(53 + 38 * i, Math.Sin(scene.Time * 11 + i) * 4 - i * 4));
            var leg = Frozen(new Pen(Solid(0xFFAD7452), 2.2));
            dc.DrawLine(leg, new(-7, 4), new(-10, 11));
            dc.DrawLine(leg, new(7, 4), new(12, 10));
            dc.DrawLine(leg, new(6, -9), new(3, -19));
            dc.DrawLine(leg, new(11, -9), new(13, -20));
            Ellipse(dc, Solid(0xFFC78A61), 0, 0, 13, 5.9);
            Ellipse(dc, Solid(0xFFD9A47C), 11, -6, 6.6, 5);
            Ellipse(dc, Solid(i == 2 ? 0xFFFF5A57 : 0xFF673C3C), 17, -5, 2.1, 1.9);
            dc.Pop();
        }
        dc.Pop();
    }

    private void DrawPlow(DrawingContext dc, double x)
    {
        var y = scene.Height - 13;
        Rounded(dc, 0xFFB63951, x - 24, y - 8, 41, 18, 5);
        Rounded(dc, 0xFFDB5566, x - 3, y - 20, 17, 19, 4);
        Rounded(dc, 0xFFA0D3EE, x + 1, y - 17, 10, 9, 2);
        Ellipse(dc, Solid(0xFFFFD074), x + 4, y - 22, 3.2, 2);
        Polygon(dc, 0xFFFFC577, new(x + 21, y), new(x + 34, y + 9), new(x + 15, y + 11));
        Ellipse(dc, Solid(0xFF243044), x - 16, y + 8, 6, 6);
        Ellipse(dc, Solid(0xFF243044), x + 10, y + 8, 6, 6);
    }

    private void DrawFrost(DrawingContext dc)
    {
        var columns = (int)Math.Ceiling(scene.Width / Scene.FrostCell);
        for (var i = 0; i < scene.Ice.Length; i++)
        {
            var ice = scene.Ice[i];
            if (ice == 0) continue;
            var x = i % columns * Scene.FrostCell;
            var y = i / columns * Scene.FrostCell;
            var edge = Math.Min(Math.Min(x, y), Math.Min(scene.Width - x, scene.Height - y)) < 62;
            var tint = ((uint)(ice * (edge ? 9 : 4)) << 24) | 0xCCEAFF;
            Rounded(dc, tint, x, y, Scene.FrostCell + .4, Scene.FrostCell + .4, 0);
            if (ice >= 4 && (edge || i % 5 == 0))
            {
                var center = new Point(x + 14, y + 16);
                dc.DrawLine(IceLine, new(x + 4, y + 4), new(x + 23, y + 24));
                dc.DrawLine(IceLine, center, new(x + 27, y + 11));
                dc.DrawLine(IceLine, center, new(x + 9, y + 28));
            }
        }
    }

    internal static SolidColorBrush Solid(uint argb)
    {
        if (colors.TryGetValue(argb, out var existing)) return existing;
        var brush = Frozen(new SolidColorBrush(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16),
            (byte)(argb >> 8), (byte)argb)));
        colors.Add(argb, brush);
        return brush;
    }

    private static T Frozen<T>(T item) where T : Freezable
    {
        if (item.CanFreeze) item.Freeze();
        return item;
    }

    private static void Ellipse(DrawingContext dc, Brush brush, double x, double y, double rx, double ry)
        => dc.DrawEllipse(brush, null, new Point(x, y), rx, ry);

    private static void Rounded(DrawingContext dc, uint color, double x, double y, double w, double h, double r)
        => dc.DrawRoundedRectangle(Solid(color), null, new Rect(x, y, w, h), r, r);

    private static void Polygon(DrawingContext dc, uint color, Point from, Point middle, Point to)
    {
        var path = new StreamGeometry();
        using (var ctx = path.Open())
        {
            ctx.BeginFigure(from, true, true);
            ctx.LineTo(middle, true, false);
            ctx.LineTo(to, true, false);
        }
        dc.DrawGeometry(Solid(color), null, Frozen(path));
    }
}
