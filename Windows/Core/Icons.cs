using System;
using System.Collections.Generic;

namespace Hearthfall;

internal enum Icon
{
    Snowflake, Snowman, Tractor, House, Mountain, Gust, SnowCloud, Notes, Santa, Deer, Bell, Tree, Paws,
    Dog, Penguin, Cupcake, Bear, Elf, Sparkles, Clapper, Magnet, Leaves, Shuffle, Speaker, LoudSpeaker,
}

/// <summary>
/// Colour icons drawn as shapes. They stand in for the Mac panel's emoji, which Windows would show in its own style.
/// Each is designed in a 100 × 100 square with y pointing down.
/// </summary>
internal static class Icons
{
    private static readonly Dictionary<string, VectorPath> shapes = [];

    /// <summary>Where the Mac puts an emoji of a font size, relative to the start of its text and the baseline.</summary>
    public static void Draw(Canvas canvas, Icon icon, double x, double baseline, double fontSize) =>
        DrawIn(canvas, icon, x + fontSize * .075, baseline - fontSize, fontSize * 1.25);

    public static void DrawIn(Canvas canvas, Icon icon, double x, double y, double side)
    {
        canvas.Save();
        canvas.Translate(x, y);
        canvas.Zoom(side / 100, side / 100);
        Paint(new Pen(canvas), icon);
        canvas.Restore();
    }

    private static VectorPath Shape(string svg) => shapes.TryGetValue(svg, out var path) ? path : shapes[svg] = VectorPath.Parse(svg);
    private static Ink Rgb(uint c, double a = 1) => Ink.Rgb((c >> 16 & 255) / 255.0, (c >> 8 & 255) / 255.0, (c & 255) / 255.0, a);

    private readonly struct Pen(Canvas canvas)
    {
        public readonly Canvas Canvas = canvas;

        public void Fill(string svg, uint colour, double alpha = 1) => Canvas.Fill(Shape(svg), Rgb(colour, alpha));

        /// <summary>Shaded from the shape's top to its bottom.</summary>
        public void Shade(string svg, uint top, uint bottom)
        {
            var path = Shape(svg);
            var box = path.Bounds;
            Canvas.FillLinear(path, Gradient.Evenly(Rgb(top), Rgb(bottom)), new(0, box.Y), new(0, box.MaxY));
        }

        public void Oval(double x, double y, double rx, double ry, uint colour) => Canvas.FillEllipse(new(x - rx, y - ry, rx * 2, ry * 2), Rgb(colour));

        /// <summary>A ball lit from the upper left.</summary>
        public void Ball(double x, double y, double rx, double ry, uint light, uint dark)
        {
            Canvas.Save();
            Canvas.Translate(x, y);
            Canvas.Zoom(rx, ry);
            Canvas.FillRadial(VectorPath.Circle(1), Gradient.Evenly(Rgb(light), Rgb(light), Rgb(dark)), new(-.3, -.35), 1.45);
            Canvas.Restore();
        }

        public void Line(string svg, uint colour, double width, double alpha = 1) => Canvas.Stroke(Shape(svg), Rgb(colour, alpha), width, Cap.Round);

        public void Star(double x, double y, double outer, double inner, uint colour) => Canvas.Fill(PropArt.Star(x, y, outer, inner), Rgb(colour));

        /// <summary>A four-pointed twinkle.</summary>
        public void Twinkle(double x, double y, double w, double h)
        {
            double a = w * .16, b = h * .16;
            var path = new VectorPath().Move(x, y - h).Quad(x + w, y, x + a, y - b).Quad(x, y + h, x + a, y + b).Quad(x - w, y, x - a, y + b).Quad(x, y - h, x - a, y - b).Close();
            Canvas.FillLinear(path, Gradient.Evenly(Rgb(0xFFE778), Rgb(0xFFC63A), Rgb(0xF09A1C)), new(0, y - h), new(0, y + h));
        }
    }

    private static void Paint(Pen p, Icon icon)
    {
        var c = p.Canvas;
        switch (icon)
        {
            case Icon.Snowflake:
                foreach (var (colour, width) in new[] { (0x4FA8E2u, 10.0), (0xB9E6FCu, 5.0) })
                    for (var i = 0; i < 6; i++)
                    {
                        c.Save();
                        c.Translate(50, 50);
                        c.Rotate(i * Math.PI / 3);
                        p.Line("M0 0 L0 -44 M0 -17 L-10 -27 M0 -17 L10 -27 M0 -31 L-9 -40 M0 -31 L9 -40", colour, width);
                        c.Restore();
                    }
                break;

            case Icon.Snowman:
                p.Line("M20 64 L4 45 M10 52 L3 55 M8 50 L10 40 M80 64 L96 45 M90 52 L97 55 M92 50 L90 40", 0x6B4426, 4.5);
                p.Ball(50, 76, 34, 23, 0xFFFFFF, 0xA9B9D6);
                p.Ball(50, 38, 22, 21, 0xFFFFFF, 0xB4C3DD);
                p.Shade("M32 20 L35 3 Q50 -2 65 3 L68 20 Z", 0x43434A, 0x121216);
                p.Fill("M33 12 L67 12 L68 19 L32 19 Z", 0xB3262E);
                p.Oval(50, 20, 27, 5, 0x1B1B20);
                p.Oval(42, 34, 3, 3.6, 0x15151A);
                p.Oval(58, 34, 3, 3.6, 0x15151A);
                p.Fill("M49 37 L64 42 L49 44 Z", 0xF08A24);
                foreach (var (x, y) in new[] { (40, 46), (45.5, 49.5), (52, 50), (58, 48) }) p.Oval(x, y, 1.7, 1.7, 0x15151A);
                p.Oval(50, 67, 3.6, 3.6, 0x15151A);
                p.Oval(50, 82, 3.6, 3.6, 0x15151A);
                break;

            case Icon.Tractor:
                p.Shade("M50 15 L76 15 L74 52 L45 52 Z", 0xA9E3F4, 0x58AFD0);
                p.Line("M50 15 L45 50 M76 15 L74 50 M62 15 L61 50", 0x2B2B2E, 3);
                p.Shade("M44 7 Q60 4 79 7 L81 16 L42 16 Z", 0xFFD736, 0xD9960E);
                p.Line("M25 42 L25 25", 0x2B2B2E, 4.5);
                p.Shade("M4 49 Q4 42 12 41 L46 38 L58 49 L88 50 L94 70 L58 80 L4 78 Z", 0xFFD72E, 0xE09E0E);
                p.Fill("M7 52 L42 49 L42 56 L7 59 Z", 0x33333A);
                p.Ball(73, 69, 27, 27, 0x3E3E45, 0x141417);
                p.Ball(73, 69, 16, 16, 0xFFDB45, 0xC98A0C);
                p.Oval(73, 69, 5, 5, 0x26262A);
                p.Ball(20, 79, 17.5, 17.5, 0x3E3E45, 0x141417);
                p.Ball(20, 79, 9.5, 9.5, 0xFFDB45, 0xC98A0C);
                p.Oval(20, 79, 3, 3, 0x26262A);
                break;

            case Icon.House:
                p.Shade("M19 4 L34 4 L34 32 L19 38 Z", 0xC04A40, 0x8E2B28);
                p.Shade("M18 40 L52 9 L86 40 L86 96 L18 96 Z", 0xF9ECD4, 0xE2C99B);
                p.Shade("M52 1 L98 42 L91 50 L52 15 L13 50 L6 42 Z", 0xDD4A40, 0xA02A26);
                p.Shade("M26 53 L44 53 L44 95 L26 95 Z", 0xA25F36, 0x6F3A1E);
                p.Oval(40, 75, 2, 2, 0xF2C14B);
                p.Fill("M52 50 L79 50 L79 72 L52 72 Z", 0xFFFFFF);
                p.Shade("M55 53 L76 53 L76 69 L55 69 Z", 0x96D3F5, 0x4594CC);
                p.Ball(11, 90, 10, 8.5, 0x6DB54C, 0x34702A);
                p.Ball(90, 90, 10, 8.5, 0x6DB54C, 0x34702A);
                break;

            case Icon.Mountain:
                p.Shade("M1 92 L22 56 L34 62 L52 19 L67 48 L75 43 L99 92 Q50 98 1 92 Z", 0xA8957F, 0x6A5D4D);
                p.Shade("M52 19 L67 48 L75 43 L81 56 L74 62 L67 55 L61 68 L54 55 L47 66 L42 53 L37 57 Z", 0xFFFFFF, 0xD3E1F2);
                p.Fill("M52 19 L67 48 L75 43 L99 92 L64 95 L61 68 L56 52 Z", 0x35435C, .24);
                p.Shade("M1 92 L16 68 L33 76 L52 85 L72 77 L99 92 Q50 99 1 92 Z", 0x7DA850, 0x3D632B);
                break;

            case Icon.Gust:
                p.Line("M46 26 Q24 34 10 24 Q4 17 11 13 M36 46 Q20 52 2 45 M42 68 Q26 68 9 83", 0xAFC0E0, 5.5);
                p.Line("M88 22 L99 20 M92 72 L98 76", 0xAFC0E0, 4);
                p.Ball(62, 32, 21, 20, 0xEEF3FC, 0x9FB2D8);
                p.Ball(80, 50, 19, 20, 0xE6EDFA, 0x8FA4CE);
                p.Ball(62, 70, 21, 20, 0xDDE6F6, 0x879CC8);
                p.Ball(47, 50, 21, 21, 0xE9F0FB, 0xA6B8DB);
                break;

            case Icon.SnowCloud:
                p.Ball(25, 44, 23, 20, 0xFFFFFF, 0xC6D1E6);
                p.Ball(78, 42, 21, 21, 0xFFFFFF, 0xC2CEE4);
                p.Ball(51, 25, 24, 23, 0xFFFFFF, 0xD3DCEC);
                p.Shade("M14 40 L88 40 Q99 63 82 64 L20 64 Q2 63 14 40 Z", 0xFFFFFF, 0xCBD6E9);
                foreach (var (x, y) in new[] { (17, 85), (34, 90), (49, 77), (65, 88), (82, 77), (84, 95) })
                {
                    c.Save();
                    c.Translate(x, y);
                    for (var i = 0; i < 3; i++) { p.Line("M0 -6 L0 6", 0x63BDF7, 3.4); c.Rotate(Math.PI / 3); }
                    c.Restore();
                }
                break;

            case Icon.Notes:
                p.Shade("M31 13 L85 1 L85 80 L77 80 L77 24 L39 32 L39 88 L31 88 Z", 0x55555B, 0x121215);
                p.Line("M33 15 L83 4", 0x85858C, 2);
                p.Ball(24, 88, 15, 11, 0x5A5A60, 0x0C0C0E);
                p.Ball(70, 80, 15, 11, 0x5A5A60, 0x0C0C0E);
                break;

            case Icon.Santa:
                p.Shade("M76 12 Q97 28 93 80 L82 80 Q86 48 70 26 Z", 0xD8302A, 0xA51816);
                p.Shade("M15 38 Q12 86 32 95 Q50 103 68 95 Q88 86 85 38 Z", 0xFFD640, 0xF0A21C);
                p.Shade("M12 30 Q16 2 50 0 Q84 0 88 30 Z", 0xF04339, 0xB91D1B);
                for (var i = 0; i < 9; i++) p.Ball(12 + i * 9.5, 30 - 4 * Math.Sin(i * Math.PI / 8), 8.5, 9, 0xFFFFFF, 0xCFD7E6);
                p.Oval(37, 51, 4.4, 5.8, 0x4A2A14);
                p.Oval(63, 51, 4.4, 5.8, 0x4A2A14);
                p.Fill("M50 65 Q39 58 28 71 Q21 77 13 70 Q20 87 38 81 Q47 78 50 72 Q53 78 62 81 Q80 87 87 70 Q79 77 72 71 Q61 58 50 65 Z", 0xDD9217);
                p.Ball(50, 59, 6, 4.8, 0xFFC93C, 0xE29418);
                p.Fill("M42 83 Q50 90 58 83 Z", 0xA4521A);
                p.Ball(87, 86, 10.5, 10.5, 0xFFFFFF, 0xC4CEE0);
                break;

            case Icon.Deer:
                p.Line("M17 24 Q6 14 11 2 M12 12 L3 9 M26 22 Q31 12 25 1 M28 12 L37 6", 0xC69A66, 3.8);
                p.Line("M44 64 L47 97 M86 58 L93 76 L94 97", 0x714322, 6);
                p.Line("M34 62 L12 64 L9 76 M36 64 L37 97 M76 62 L81 78 L79 97", 0x8D5832, 6);
                p.Shade("M28 42 Q50 36 80 40 Q96 42 94 56 Q90 70 72 66 L44 71 Q28 69 28 52 Z", 0xC18250, 0x87522D);
                p.Shade("M16 21 Q28 17 32 30 Q36 40 44 44 L36 64 Q24 56 22 40 L10 39 Q1 37 3 31 Q8 25 16 21 Z", 0xC68855, 0x9A643C);
                p.Fill("M22 42 Q24 56 33 63 L36 55 Q28 49 26 40 Z", 0xEAD2B0);
                p.Fill("M27 24 Q38 16 43 21 Q39 30 30 31 Z", 0x9A633A);
                p.Oval(17, 28, 2.6, 3, 0x1E120A);
                p.Oval(5, 33, 3.4, 2.9, 0x1E120A);
                p.Oval(94, 47, 4, 6, 0xF1E2CC);
                break;

            case Icon.Bell:
                p.Ball(50, 88, 11, 10, 0xE9B83C, 0x855808);
                p.Ball(50, 7, 7, 6.5, 0xFFDF78, 0xA87410);
                c.FillLinear(Shape("M50 9 Q69 9 73 31 Q76 57 93 75 Q98 80 94 83 Q50 95 6 83 Q2 80 7 75 Q24 57 27 31 Q31 9 50 9 Z"),
                    new(new(0, Rgb(0x9A6A0C)), new(.36, Rgb(0xFFE787)), new(.62, Rgb(0xDBA526)), new(1, Rgb(0x8E600A))), new(14, 0), new(86, 0));
                p.Fill("M5 79 Q50 92 95 79 L96 83 Q50 98 4 83 Z", 0x8F640C, .75);
                break;

            case Icon.Tree:
                p.Shade("M43 80 L57 80 L59 99 L41 99 Z", 0x8B5A33, 0x55321A);
                p.Shade("M50 48 L88 82 Q70 90 50 88 Q30 90 12 82 Z", 0x3FA04D, 0x1C6329);
                p.Shade("M50 30 L79 61 Q50 73 21 61 Z", 0x4AAE58, 0x24733A);
                p.Shade("M50 12 L69 39 Q50 50 31 39 Z", 0x5BBF68, 0x2D8740);
                foreach (var (x, y, colour) in new[] {
                    (42, 37, 0xEB4A40u), (58, 33, 0xF7CB48u), (33, 57, 0x55AEF0u), (52, 58, 0xEB4A40u), (68, 57, 0xF7F7F7u),
                    (24, 80, 0xEB4A40u), (44, 80, 0xF7CB48u), (62, 81, 0x55AEF0u), (78, 79, 0xEB4A40u) }) p.Oval(x, y, 4.2, 4.2, colour);
                p.Star(50, 10, 11, 5, 0xFFD84A);
                break;

            case Icon.Paws:
                foreach (var (x, y) in new[] { (32, 32), (74, 74) })
                {
                    c.Save();
                    c.Translate(x, y);
                    c.Rotate(-.35);
                    p.Fill("M-15 9 Q-16 0 -7 -3 Q0 -7 7 -3 Q16 0 15 9 Q12 17 4 13 Q0 11 -4 13 Q-12 17 -15 9 Z", 0x4C4C50);
                    p.Oval(-18, -8, 5.2, 7.2, 0x4C4C50);
                    p.Oval(-7, -18, 5.6, 7.8, 0x4C4C50);
                    p.Oval(7, -18, 5.6, 7.8, 0x4C4C50);
                    p.Oval(18, -8, 5.2, 7.2, 0x4C4C50);
                    c.Restore();
                }
                break;

            case Icon.Dog:
                p.Shade("M27 18 Q8 14 2 42 Q-1 62 12 64 Q23 64 28 42 Z", 0xD28C38, 0x8F5418);
                p.Shade("M73 18 Q92 14 98 42 Q101 62 88 64 Q77 64 72 42 Z", 0xD28C38, 0x8F5418);
                p.Shade("M50 14 Q84 14 86 54 Q86 91 50 92 Q14 91 14 54 Q16 14 50 14 Z", 0xFFFFFF, 0xCBD3E1);
                p.Shade("M65 26 Q82 28 82 50 Q80 68 67 67 Q54 64 54 45 Q55 27 65 26 Z", 0xD08A35, 0xA8651E);
                p.Oval(35, 53, 5.8, 8, 0x1A1512);
                p.Oval(66, 53, 5.8, 8, 0x1A1512);
                p.Oval(33.5, 50, 1.9, 2.5, 0xFFFFFF);
                p.Oval(64.5, 50, 1.9, 2.5, 0xFFFFFF);
                p.Shade("M43 84 L58 84 Q60 100 50.5 100 Q41 100 43 84 Z", 0xF59AAE, 0xD85A78);
                p.Fill("M39 68 Q50 62 61 68 Q59 77 50 80 Q41 77 39 68 Z", 0x1A1512);
                p.Line("M50 80 L50 83 M50 83 Q43 88 37 84 M50 83 Q57 88 63 84", 0x4A3A30, 2.4);
                break;

            case Icon.Penguin:
                p.Shade("M58 14 Q95 14 97 56 Q97 88 66 91 L44 91 Q20 84 23 52 Q28 14 58 14 Z", 0x55555C, 0x17171A);
                p.Shade("M34 38 Q47 31 57 43 Q68 58 59 91 L43 91 Q23 83 25 56 Q26 44 34 38 Z", 0xFFFFFF, 0xC2CADA);
                p.Shade("M75 33 Q90 35 90 54 Q88 68 79 63 Q70 55 70 42 Q70 35 75 33 Z", 0xFFBE3C, 0xEC8412);
                p.Shade("M34 54 Q20 60 2 75 Q8 83 23 82 Q38 81 40 70 Z", 0xFBB04C, 0xC4640F);
                p.Line("M5 76 Q20 74 38 65", 0x8E4709, 2);
                p.Oval(45, 48, 8.5, 9, 0x101013);
                p.Oval(42.5, 45, 2.6, 2.8, 0xFFFFFF);
                break;

            case Icon.Cupcake:
                p.Shade("M12 50 L88 50 L78 97 Q50 102 22 97 Z", 0xFFDB80, 0xD28F24);
                p.Line("M24 58 L31 95 M37 60 L41 97 M50 60 L50 98 M63 60 L59 97 M76 58 L69 95", 0xB0741A, 2.6, .75);
                p.Shade("M8 48 Q3 35 18 31 Q17 19 33 19 Q36 9 49 1 Q51 8 60 11 Q69 14 68 21 Q83 21 82 32 Q97 36 92 49 Q85 62 72 55 Q62 64 50 57 Q38 64 28 55 Q15 62 8 48 Z", 0xFFFFFF, 0xE6D8C0);
                foreach (var (x, y, colour) in new[] {
                    (30, 28, 0xEF5B6Eu), (45, 17, 0x55AEF0u), (57, 25, 0x67C26Bu), (72, 33, 0xEF5B6Eu), (20, 43, 0x55AEF0u),
                    (38, 41, 0xF2B632u), (52, 42, 0xEF5B6Eu), (67, 47, 0x55AEF0u), (82, 45, 0x67C26Bu) })
                {
                    c.Save();
                    c.Translate(x, y);
                    c.Rotate(x * .9);
                    p.Line("M-3 0 L3 0", colour, 3.6);
                    c.Restore();
                }
                break;

            case Icon.Bear:
                p.Ball(19, 25, 15, 15, 0xFFFFFF, 0xA0AABB);
                p.Ball(81, 25, 15, 15, 0xFFFFFF, 0xA0AABB);
                p.Oval(20, 27, 7.5, 7.5, 0x5D6470);
                p.Oval(80, 27, 7.5, 7.5, 0x5D6470);
                p.Shade("M50 15 Q92 15 95 57 Q95 91 50 92 Q5 91 5 57 Q8 15 50 15 Z", 0xFFFFFF, 0xBCC5D4);
                p.Ball(50, 74, 21, 14, 0xFFFFFF, 0xD4DAE5);
                p.Oval(34, 54, 5.6, 7.8, 0x17181C);
                p.Oval(66, 54, 5.6, 7.8, 0x17181C);
                p.Fill("M39 64 Q50 59 61 64 Q59 75 50 78 Q41 75 39 64 Z", 0x17181C);
                p.Line("M50 78 L50 82 Q44 86 39 83 M50 82 Q56 86 61 83", 0x3A3D46, 2.4);
                break;

            case Icon.Elf:
                p.Shade("M9 100 Q11 79 36 75 L64 75 Q89 79 91 100 Z", 0x46B076, 0x1F6B43);
                p.Fill("M37 74 L50 90 L63 74 Z", 0xF0B42A);
                p.Shade("M29 44 L9 31 Q11 53 29 58 Z", 0xFFCF45, 0xDC941A);
                p.Shade("M71 44 L91 31 Q89 53 71 58 Z", 0xFFCF45, 0xDC941A);
                p.Shade("M27 34 Q26 76 50 79 Q74 76 73 34 Q50 12 27 34 Z", 0xFFD84E, 0xEFA422);
                p.Shade("M24 48 Q15 6 50 1 Q85 6 76 48 Q74 35 67 29 Q48 36 33 27 Q26 35 24 48 Z", 0xFFF1BC, 0xD4B55A);
                p.Line("M25 24 Q50 36 75 24", 0x7FC8CE, 2.6);
                p.Oval(40, 47, 3.8, 5, 0x4A2A14);
                p.Oval(60, 47, 3.8, 5, 0x4A2A14);
                p.Line("M43 63 Q50 68 57 63", 0xA0521A, 2.8);
                break;

            case Icon.Sparkles:
                p.Twinkle(62, 52, 37, 47);
                p.Twinkle(17, 25, 16, 23);
                p.Twinkle(31, 80, 16, 20);
                break;

            case Icon.Clapper:
                p.Shade("M9 44 L93 44 L93 92 Q93 97 88 97 L14 97 Q9 97 9 92 Z", 0x46464B, 0x141416);
                p.Line("M19 71 L83 71 M19 83 L83 83", 0xB9BBC2, 2.4);
                p.Fill("M16 45 L30 45 L22 59 L10 59 L10 55 Z M44 45 L58 45 L50 59 L36 59 Z M72 45 L86 45 L78 59 L64 59 Z", 0xF2F3F6);
                c.Save();
                c.Translate(10, 42);
                c.Rotate(-.28);
                p.Shade("M-1 -15 L88 -15 L88 0 L-1 0 Z", 0x4A4A50, 0x1C1C1F);
                p.Fill("M8 -15 L22 -15 L30 0 L16 0 Z M36 -15 L50 -15 L58 0 L44 0 Z M64 -15 L78 -15 L86 0 L72 0 Z", 0xF2F3F6);
                c.Restore();
                p.Oval(14, 43, 5, 5, 0xC9CCD4);
                break;

            case Icon.Magnet:
                p.Shade("M1 50 Q1 1 50 1 Q99 1 99 50 L95 81 L65 81 L70 50 Q70 28 50 28 Q30 28 30 50 L35 81 L5 81 Z", 0xF5483F, 0xB31A1A);
                p.Line("M10 46 Q12 12 46 9", 0xFFA9A2, 4, .8);
                p.Shade("M5 80 L35 80 L37 98 L7 98 Z", 0xEEF0F4, 0x969CA8);
                p.Shade("M65 80 L95 80 L93 98 L63 98 Z", 0xEEF0F4, 0x969CA8);
                break;

            case Icon.Leaves:
                p.Line("M3 40 Q0 66 12 82 M93 3 Q98 26 85 46 M86 6 Q90 22 82 36", 0xB4C0D6, 3.2);
                p.Shade("M12 42 Q8 90 44 97 Q66 100 83 85 Q70 62 48 62 Q22 62 12 42 Z", 0x97D546, 0x397A1B);
                p.Line("M17 53 Q36 80 78 85", 0x2E6616, 2.6);
                p.Shade("M37 54 Q38 25 61 19 Q77 16 84 11 Q89 36 75 50 Q58 63 37 54 Z", 0xA6DF52, 0x468A20);
                p.Line("M41 53 Q60 40 81 16", 0x2E6616, 2.4);
                break;

            case Icon.Shuffle:
                c.FillLinear(VectorPath.Rounded(new(0, 0, 100, 100), 20), Gradient.Evenly(Rgb(0xA9C6E1), Rgb(0x7DA3C7), Rgb(0x4A739E)), new(0, 0), new(0, 100));
                p.Line("M15 34 L28 34 Q38 34 47 47 L53 55 Q62 67 72 67 L75 67 M15 67 L28 67 Q38 67 47 54 L53 46 Q62 34 72 34 L75 34", 0xFFFFFF, 8.5);
                p.Fill("M72 20 L90 34 L72 48 Z M72 53 L90 67 L72 81 Z", 0xFFFFFF);
                break;

            case Icon.Speaker or Icon.LoudSpeaker:
                c.Save();
                if (icon == Icon.LoudSpeaker) { c.Translate(0, 12); c.Zoom(.88, .88); }
                p.Shade("M10 66 L30 46 L58 82 L42 97 Q36 101 30 96 L12 80 Q5 73 10 66 Z", 0x74777F, 0x1B1C20);
                p.Line("M12 70 L36 96", 0xA5A9B4, 3);
                c.Save();
                c.Translate(61, 47);
                c.Rotate(-.76);
                p.Ball(0, 0, 25, 47, 0xF3F5F9, 0x7F8592);
                p.Ball(2.5, 0, 19, 39, 0x5B5F69, 0x101114);
                p.Ball(-5, 1, 11, 14, 0xFBFCFE, 0x9299A6);
                c.Restore();
                c.Restore();
                if (icon == Icon.LoudSpeaker)
                    for (var i = 0; i < 3; i++)
                    {
                        c.Save();
                        c.Translate(68 + i * 7, 36 - i * 7);
                        c.Rotate(-.76);
                        c.Stroke(VectorPath.Ellipse(new(-9 - i, -23 - i * 2, 18 + i * 2, 46 + i * 4)), Rgb(0x6FD6EA, .95 - i * .15), 3);
                        c.Restore();
                    }
                break;
        }
    }
}
