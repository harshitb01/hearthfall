using System;
using System.Collections.Generic;

namespace Hearthfall;

internal enum Weather { Snow, Rain, Leaves, Fireflies, Clear }

/// <summary>Rain, falling leaves and fireflies. Snow is simulated by the scene itself.</summary>
internal sealed class WeatherEffects : Node
{
    private sealed record Particle(SpriteNode Node, double Speed, double Phase);

    private readonly List<Particle> particles = [];
    private readonly Lazy<Texture> glow = new(SnowTextures.Glow), leaf = new(MakeLeaf), rain = new(MakeRain);
    private static readonly Ink[] leafColours =
        [Ink.Rgb(.86, .23, .11), Ink.Rgb(.97, .45, .13), Ink.Rgb(.97, .68, .20), Ink.Rgb(.64, .30, .14)];

    public void Reset()
    {
        RemoveAllChildren();
        particles.Clear();
    }

    private static int CountFor(Weather weather) => weather switch
    {
        Weather.Rain => 180,
        Weather.Leaves => 36,
        Weather.Fireflies => 44,
        _ => 0,
    };

    public void Step(double dt, double time, Sz size, Weather weather)
    {
        var count = CountFor(weather) / (Cfg.SaveBattery ? 2 : 1);
        if (count == 0 || size.Width <= 0 || size.Height <= 0) return;
        while (particles.Count > count) { particles[^1].Node.RemoveFromParent(); particles.RemoveAt(particles.Count - 1); }
        while (particles.Count < count) AddParticle(weather, size);

        foreach (var (node, speed, phase) in particles)
        {
            double x = node.X, y = node.Y;
            switch (weather)
            {
                case Weather.Rain:
                    var wind = 90 + Cfg.WindBias * 210;
                    x += wind * dt;
                    y -= speed * dt;
                    node.ZRotation = Math.Atan2(wind, speed);
                    break;
                case Weather.Leaves:
                    x += (38 + Cfg.WindBias * 115 + 38 * Math.Sin(time * 1.8 + phase)) * dt;
                    y -= (speed + 16 * Math.Sin(time * 2.1 + phase)) * dt;
                    node.ZRotation += (.65 + 1.25 * Math.Sin(phase)) * dt;
                    node.XScale = .68 + .32 * Math.Cos(time * 2.4 + phase);
                    break;
                case Weather.Fireflies:
                    x += (Cfg.WindBias * 30 + speed * Math.Sin(time * .7 + phase)) * dt;
                    y += speed * Math.Cos(time * .59 + phase * 1.7) * dt;
                    var shine = .5 + .5 * Math.Sin(time * (1 + speed * .045) + phase);
                    node.Alpha = .05 + shine * shine * .85;
                    break;
            }
            if (x < -45) x = size.Width + 45;
            if (x > size.Width + 45) x = -45;
            if (y < -45) { x = Rng.Range(-30, size.Width + 30); y = size.Height + Rng.Range(30, 65); }
            else if (weather == Weather.Fireflies && y > size.Height + 45) y = -45;
            node.Position = new(x, y);
        }
    }

    private void AddParticle(Weather weather, Sz size)
    {
        SpriteNode node;
        double speed;
        switch (weather)
        {
            case Weather.Rain:
                node = new(rain.Value, new(Rng.Range(1.2, 2.8), Rng.Range(21, 47))) { Tint = Ink.Rgb(.65, .81, .96), Alpha = Rng.Range(.34, .72) };
                speed = Rng.Range(600, 1040);
                break;
            case Weather.Leaves:
                var length = Rng.Range(16, 35);
                node = new(leaf.Value, new(length, length)) { Tint = Rng.Pick(leafColours), ZRotation = Rng.Range(0, 2 * Math.PI), Alpha = Rng.Range(.68, .98) };
                speed = Rng.Range(38, 97);
                break;
            default:
                var diameter = Rng.Range(9, 24);
                node = new(glow.Value, new(diameter, diameter)) { Tint = Ink.Rgb(.88, .98, .46) };
                speed = Rng.Range(12, 32);
                break;
        }
        node.Position = new(Rng.Range(0, size.Width), Rng.Range(0, size.Height));
        AddChild(node);
        particles.Add(new(node, speed, Rng.Range(0, 2 * Math.PI)));
    }

    internal static Texture MakeRain() => Texture.Make(4, 40, c => c.Linear(Gradient.Evenly(Ink.White, Ink.Gray(1, 0)), new(0, 0), new(0, 40)));

    internal static Texture MakeLeaf() => Texture.Make(48, 48, c =>
    {
        var leaf = new VectorPath().Move(10, 7).Cubic(42, 43, 4, 28, 23, 39).Cubic(10, 7, 43, 25, 32, 8).Close();
        var box = leaf.Bounds;
        var (sin, cos) = Math.SinCos(42 * Math.PI / 180);
        // The gradient spans the leaf's box corner to corner at this angle.
        var reach = box.Width / 2 * cos + box.Height / 2 * sin;
        c.FillLinear(leaf, Gradient.Evenly(Ink.LightGray, Ink.White), new(box.MidX - cos * reach, box.MidY - sin * reach), new(box.MidX + cos * reach, box.MidY + sin * reach));
        c.Stroke(new VectorPath().Move(5, 3).Cubic(37, 36, 16, 8, 29, 21).Move(19, 16).Line(28, 14).Move(26, 23).Line(24, 31), Ink.Black.WithAlpha(.32), 1.2);
    });
}
