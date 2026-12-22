namespace Hearthfall;

/// <summary>Small symbols drawn as shapes, so they look the same whichever fonts are installed. They stand on the baseline, centred.</summary>
internal static class Glyphs
{
    public static VectorPath Star(double size)
    {
        (double X, double Y)[] half = [(0, .869), (.115, .511), (.474, .511), (.185, .292), (.306, -.078), (0, .152)];
        var path = new VectorPath().Move(0, half[0].Y * size);
        for (var i = 1; i < half.Length; i++) path.Line(half[i].X * size, half[i].Y * size);
        for (var i = half.Length - 2; i > 0; i--) path.Line(-half[i].X * size, half[i].Y * size);
        return path.Close();
    }

    public static VectorPath Heart(double size)
    {
        var path = new VectorPath().Move(0, -.065 * size);
        void Curve(double x, double y, double ax, double ay, double bx, double by) =>
            path.Cubic(x * size, y * size, ax * size, ay * size, bx * size, by * size);
        Curve(.419, .552, .21, .146, .419, .335);
        Curve(.209, .8, .419, .721, .314, .8);
        Curve(0, .636, .077, .8, .018, .695);
        Curve(-.209, .8, -.018, .695, -.077, .8);
        Curve(-.419, .552, -.314, .8, -.419, .721);
        Curve(0, -.065, -.419, .335, -.21, .146);
        return path.Close();
    }
}
