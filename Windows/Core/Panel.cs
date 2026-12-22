using System;
using System.Collections.Generic;
using System.Linq;

namespace Hearthfall;

/// <summary>What the control panel asks of the app around it.</summary>
internal interface IPanelHost
{
    SnowScene Scene { get; }
    Jukebox Music { get; }
    /// <summary>The user pressed Pause.</summary>
    bool IsPaused { get; }
    bool IsHiddenForFullscreen { get; }
    bool OpensAtLogin { get; }
    void TogglePause();
    void ToggleOpensAtLogin();
    void Quit();
    // These close the panel before they open something else.
    void ShowPrivacy();
    void ShowCredits();
    void ChooseMusic();
    void StartCabinScene();
}

internal enum PanelKey { Next, Previous, Activate, Up, Down, Left, Right, Cancel }

/// <summary>
/// The control panel: 538 × 851 points with the origin at the top left. Positions are the ones the Mac's layout arrives at.
/// </summary>
internal sealed class Panel : IDisposable
{
    public const double Width = 538, Height = 851;
    public static readonly string[] WeatherNames = ["Snow", "Rain", "Leaves", "Fireflies", "Clear Skies"];
    internal static readonly Ink Title = Ink.CalGray(.99), Soft = Ink.Cal(.80, .86, .98, .78), CardRim = Ink.Cal(.72, .82, 1, .16);
    private static readonly Ink card = Ink.Cal(.13, .17, .33, .82);
    internal static readonly int[] ReindeerMinutes = [1, 5, 10, 30], PlowMinutes = [1, 3, 5, 10], IdleSeconds = [0, 30, 60, 180, 300, 600];
    private const int TracksShown = 5;

    private readonly IPanelHost host;
    private readonly List<Item> items = [];
    private readonly List<Control> controls = [];
    private readonly Item[] chips = new Item[3];
    private readonly Control[] rows = new Control[TracksShown];
    private Control popup = null!, pause = null!, play = null!, next = null!, shuffle = null!, idle = null!;
    private Item tip = null!;
    private string[] stats = ["0", "0", "0"];
    private double now, statsAt, showPlowAt = double.PositiveInfinity;

    private SnowScene Scene => host.Scene;
    private Jukebox Music => host.Music;
    private bool IsRunning => !host.IsPaused && !host.IsHiddenForFullscreen;

    public Panel(IPanelHost host)
    {
        this.host = host;
        BuildHeader();
        BuildToggles();
        BuildMusic();
        BuildChristmas();
        BuildSnowSettings();
        BuildSnowplow();
        BuildLights();
        BuildFooter();
        MakeSpecks();
    }

    /// <summary>Everything that can be clicked, in reading order.</summary>
    public IReadOnlyList<Control> Controls => controls;
    public Control? Focus { get; private set; }

    // ---- Drawing helpers ----

    private static Ink Glass(double alpha) => Ink.White.WithAlpha(alpha);

    /// <summary>A rounded box with its border just inside the edge.</summary>
    internal static void Plate(Canvas c, Box box, double radius, Ink fill, Ink rim, double width = 1)
    {
        c.FillRounded(box, radius, fill);
        c.Stroke(VectorPath.Rounded(box.Inset(width / 2, width / 2), radius - width / 2), rim, width);
    }

    internal static void Centre(Canvas c, string text, double x, double baseline, double size, Face face, Ink colour) =>
        c.Text(text, x - Lettering.Width(text, face, size) / 2, baseline, face, size, colour);

    /// <summary>A line of text that may start with an icon or a symbol.</summary>
    private readonly record struct Caption(string Text, Icon? Icon = null, Symbol? Symbol = null)
    {
        public static implicit operator Caption(string text) => new(text);
        private double Lead(double size) => Icon is not null ? size switch { 10 => 14, 10.5 => 15, 11 => 16, _ => 19 } : Symbol is { } s ? Symbols.Advance(s) * size : 0;
        public double Measure(double size, Face face) => Lead(size) + Lettering.Width(Text, face, size);

        public void Draw(Canvas c, double x, double baseline, double size, Face face, Ink colour)
        {
            if (Icon is { } icon) Icons.Draw(c, icon, x, baseline, size);
            if (Symbol is { } symbol) Symbols.DrawInText(c, symbol, x, baseline, size, colour);
            if (Text.Length > 0) c.Text(Text, x + Lead(size), baseline, face, size, colour);
        }
    }

    private T Add<T>(T item) where T : Item
    {
        items.Add(item);
        if (item is Control control) controls.Add(control);
        return item;
    }

    private Item Say(Caption caption, double x, double baseline, double size, Face face = Face.Regular, Ink? colour = null)
    {
        var ink = colour ?? Title;
        return Add(new Item(new(x, baseline - size * 1.1, caption.Measure(size, face), size * 1.5), c => caption.Draw(c, x, baseline, size, face, ink)));
    }

    private Item SayLive(Func<string> text, double x, double baseline, double size, Face face, Ink colour, double width) =>
        Add(new Item(new(x, baseline - size * 1.1, width, size * 1.5), c => c.Text(Lettering.Fit(text(), face, size, width), x, baseline, face, size, colour)) { Watch = () => text().GetHashCode() });

    private sealed record Style(double Size, Face Face, double Radius, double Baseline)
    {
        public Ink Fill = Glass(.08);
        public Ink? Lit;
        public Ink Ink = Title;
        public bool Dot, Left;
    }

    private Control Pill(Box frame, string name, Func<Caption> caption, Style s, Action act, Func<bool>? on = null, Role role = Role.Button, string? tip = null)
    {
        Control pill = null!;
        pill = new(frame, role, name, act, c =>
        {
            var box = pill.Frame;
            var lit = pill.IsLit;
            var words = caption();
            double room = box.Width - (s.Dot ? 29 : 18), width = words.Measure(s.Size, s.Face);
            if (width > room && words.Text.Length > 12) { words = words with { Text = Lettering.Fit(words.Text, s.Face, s.Size, room) }; width = room; }
            Plate(c, box, s.Radius, lit ? s.Lit ?? Accent.Cyan.Ink(.32) : s.Fill, Glass(.13));
            words.Draw(c, box.X + 9 + (s.Left ? 0 : (room - width) / 2), box.Y + s.Baseline, s.Size, s.Face, s.Ink);
            if (s.Dot) c.FillEllipse(new(s.Left ? box.X + 14 + Math.Ceiling(width * 2) / 2 : box.MaxX - 15, box.MidY - 3, 6, 6), lit ? Accent.Mint.Ink() : Glass(.28));
        }) { IsOn = on, Watch = () => caption().GetHashCode(), Tip = tip };
        return Add(pill);
    }

    private Control Pill(Box frame, string name, Caption caption, Style s, Action act, Func<bool>? on = null, Role role = Role.Button) =>
        Pill(frame, name, () => caption, s, act, on, role);

    private void Switch(double x, double y, string name, Accent accent, Func<bool> on, Action act)
    {
        Control control = null!;
        control = Add(new Control(new(x, y, 40, 22), Role.Toggle, name, act, c =>
        {
            var lit = control.IsLit;
            var knob = new Box(x + (lit ? 20 : 2), y + 2, 18, 18);
            c.FillRounded(control.Frame, 11, lit ? accent.Ink() : Glass(.20));
            c.Shadow(VectorPath.Ellipse(knob), Ink.Black.WithAlpha(.25), 0, 0, 4);
            c.FillEllipse(knob, Ink.Cal(.96, .98, 1));
            Symbols.Draw(c, Symbol.Flake, knob.MidX + .25, knob.MidY, .905, lit ? accent.Darker(.35).Tint() : Ink.Rgb(.32, .44, .64, .85));
        }) { IsOn = on });
    }

    /// <summary>A choice with coloured dots over its name.</summary>
    private void Preset(double x, double y, string group, string name, Ink[] dots, Accent accent, Func<bool> on, Action act)
    {
        Control control = null!;
        control = Add(new Control(new(x, y, 54.5, 32), Role.Choice, $"{group}: {name}", act, c =>
        {
            var lit = control.IsLit;
            Plate(c, control.Frame, 9, lit ? accent.Ink(.20) : Glass(.04), lit ? accent.Ink() : Glass(.11), 1.2);
            var left = x + 27.25 - (dots.Length * 8.5 - 3) / 2;
            for (var i = 0; i < dots.Length; i++) c.FillEllipse(new(left + i * 8.5, y + 5.5, 5.5, 5.5), dots[i]);
            Centre(c, name, x + 27.25, y + 23.5, Math.Min(10, 10 * 51 / Lettering.Width(name, Face.Medium, 10)), Face.Medium, Title);
        }) { IsOn = on });
    }

    private void Row(string title, double y, double min, double max, Func<double> get, Action<double> set, Func<string> badge, string low, string high,
        Symbol symbol, Ink from, Ink to, Ink tint, bool centred = false, bool snowy = false)
    {
        Say(title, 280, y - 5.5, 11, Face.Semibold);
        Add(new Item(new(440, y - 15.5, 75, 12), c =>
        {
            var text = $" {badge()} ";
            var width = Lettering.Width(text, Face.Semibold, 9.5) + 4;
            c.FillRounded(new(515 - width, y - 15.5, width, 12), 5, to.WithAlpha(.18));
            c.Text(badge(), 513 - Lettering.Width(badge(), Face.Semibold, 9.5), y - 6.5, Face.Semibold, 9.5, to);
        }) { Watch = () => badge().GetHashCode() });
        var live = Add(new Slider(new(280, y, 233, 22), title, min, max, get, set, symbol, from, to, tint, centred, snowy, badge)).IsLive;
        Say(low, 280, y + 32.5, 8.5, Face.Regular, Soft).IsLive = live;
        Say(high, 512.7 - Lettering.Width(high, Face.Regular, 8.5), y + 32.5, 8.5, Face.Regular, Soft).IsLive = live;
    }

    // ---- Sections ----

    private string Status => host.IsPaused ? "Paused" : host.IsHiddenForFullscreen ? "Paused in Full Screen"
        : Scene.Weather == Weather.Snow ? "Snowing" : WeatherNames[(int)Scene.Weather];

    private void BuildHeader()
    {
        Say("Hearthfall", 24, 43.5, 15.5, Face.Bold);
        Add(new Item(new(24, 52, 7, 7), c => c.FillEllipse(new(24, 52, 7, 7),
            host.IsPaused ? Ink.Rgb(152 / 255.0, 152 / 255.0, 157 / 255.0) : host.IsHiddenForFullscreen ? Accent.Gold.Ink() : Accent.Mint.Ink())) { Watch = () => Status.GetHashCode() });
        SayLive(() => Status, 36, 59, 10, Face.Medium, Soft, 120);

        Icon[] icons = [Icon.Snowflake, Icon.Snowman, Icon.Tractor];
        for (var i = 0; i < 3; i++)
        {
            var n = i;
            chips[n] = Add(new Item(default, c =>
            {
                var box = chips[n].Frame;
                Plate(c, box, 9, Glass(.06), Accent.Gold.Ink(.18));
                Icons.Draw(c, icons[n], box.X + 6.5, 49, 10);
                c.Text(stats[n], box.X + 24.5, 49, Face.Bold, 10, Title);
            }) { Watch = () => stats[n].GetHashCode() });
        }

        // The three standard Mac controls, in the look they have on this dark panel.
        static void Push(Canvas c, Control control, bool lit)
        {
            c.FillRounded(control.Frame, 5.5, lit ? Ink.Rgb(.02, .486, 1) : Glass(control.IsPressed ? .16 : .072));
            if (lit && control.IsPressed) c.FillRounded(control.Frame, 5.5, Ink.Black.WithAlpha(.15));
        }
        popup = Add(new Control(new(304, 35.5, 107.5, 20), Role.Menu, "Desktop weather", OpenMenu, c =>
        {
            Push(c, popup, false);
            c.Text(WeatherNames[(int)Scene.Weather], popup.Frame.X + 10, 50.5, Face.Regular, 13, Glass(.85), -.004);
            Symbols.Draw(c, Symbol.Chevrons, popup.Frame.MaxX - 11.5, 45, 1, Glass(.85));
        }) { Watch = () => (int)Scene.Weather, Detail = () => WeatherNames[(int)Scene.Weather] });
        pause = Pill(new(419.5, 32.5, 61, 26), "Pause", () => host.IsPaused ? new(" Resume", Symbol: Symbol.Play) : new(" Pause", Symbol: Symbol.Pause),
            new(11, Face.Semibold, 13, 17) { Fill = Accent.Red.Ink(.92), Lit = Accent.Mint.Ink(.92), Ink = Ink.White }, host.TogglePause, () => host.IsPaused, Role.Toggle);
        Pill(new(488.5, 32.5, 26.5, 26), "Quit Hearthfall", new Caption("", Symbol: Symbol.Cross), new(11, Face.Bold, 13, 17) { Fill = Glass(.09) }, host.Quit);

        Control frost = null!, privacy = null!;
        frost = Add(new Control(new(13, 75, 47, 20), Role.Toggle, "Frost", () => Scene.Frost.IsEnabled = !Scene.Frost.IsEnabled, c =>
        {
            Push(c, frost, frost.IsLit);
            Centre(c, "Frost", 36.5, 89, 11, Face.Regular, frost.IsLit ? Ink.White : Glass(.85));
        }) { IsOn = () => Scene.Frost.IsEnabled, ActsOnRelease = true, Tip = "Move your pointer across the frost to clear it." });
        privacy = Add(new Control(new(64, 75, 66.5, 20), Role.Button, "Privacy…", host.ShowPrivacy, c =>
        {
            Push(c, privacy, false);
            Centre(c, "Privacy…", 97.25, 89, 11, Face.Regular, Glass(.85));
        }) { ActsOnRelease = true });
    }

    private void BuildToggles()
    {
        void Column(double x, double width, Accent accent, Icon icon, string name, double iconX, double textX, double dotX, Func<bool> on, Action toggle,
            Icon actIcon, string actName, Action act, string? tip = null)
        {
            Control strip = null!;
            strip = Add(new Control(new(x, 103, width, 32), Role.Toggle, name, toggle, c =>
            {
                var lit = strip.IsLit;
                Plate(c, strip.Frame, 10, lit ? accent.Ink(.22) : card, lit ? accent.Ink(.68) : CardRim);
                Icons.Draw(c, icon, iconX, 124, 13);
                c.Text(name, textX, 123, Face.Semibold, 11, Title);
                c.FillEllipse(new(dotX, 116, 6, 6), lit ? accent.Ink() : Glass(.22));
            }) { IsOn = on, Tip = tip });
            Control button = null!;
            Caption words = new(" " + actName, actIcon);
            button = Add(new Control(new(x, 140, width, 28), Role.Button, actName, act, c =>
            {
                Plate(c, button.Frame, 9, accent.Ink(.20), accent.Ink(.55));
                words.Draw(c, button.Frame.MidX - words.Measure(11, Face.Semibold) / 2, 158, 11, Face.Semibold, accent.Lighter(.65).Ink());
            }));
        }

        Column(13, 123.5, Accent.Cyan, Icon.House, "Window Snow", 19, 43, 124.5, () => Cfg.UseWindowPositions && Cfg.SnowOnWindows, () =>
        {
            if (Cfg.UseWindowPositions) Scene.SetSnowOnWindows(!Cfg.SnowOnWindows); else host.ShowPrivacy();
        }, Icon.Gust, "Shake Off", () => { if (IsRunning) Scene.ShakeItOff(); });
        Column(143.5, 122.5, Accent.Red, Icon.Mountain, "Taskbar Snow", 149, 173, 254.5, () => Cfg.SnowOnTaskbar, () => Scene.SetSnowOnTaskbar(!Cfg.SnowOnTaskbar),
            Icon.SnowCloud, "Snow Burst", () => { if (IsRunning) Scene.SnowBurst(); });
        Column(273, 122.5, Accent.Gold, Icon.Tractor, "Auto Plow", 289.5, 313.5, 373.5, () => Cfg.AutoClear, () => Cfg.AutoClear = !Cfg.AutoClear,
            Icon.Tractor, "Plow Now", () => { if (IsRunning && !Scene.IsPlowing) Scene.StartCleanup(true); });
        Column(402.5, 122.5, Accent.Mint, Icon.Snowman, "Snowballs", 418.5, 442.5, 503.5, () => Cfg.SnowballsEnabled, () => Cfg.SnowballsEnabled = !Cfg.SnowballsEnabled,
            Icon.Snowman, "Build Snowman", () => { if (IsRunning) Scene.BuildRandomSnowman(); }, "Sweep the pointer sideways through settled snow to roll a snowball.");
    }

    private void BuildMusic()
    {
        Say(new(" Christmas Music", Icon.Notes), 23, 198.5, 11, Face.Bold, Accent.Gold.Ink());
        Pill(new(147, 185, 52.5, 19), "Credits", "Credits", new(9.5, Face.Medium, 8, 12.5) { Fill = Glass(.06) }, host.ShowCredits);
        Pill(new(204.5, 185, 46.5, 19), "Add music", "+ Add", new(9.5, Face.Semibold, 8, 12.5) { Fill = Accent.Mint.Ink(.24) }, host.ChooseMusic);
        SayLive(() => Music.Current.Title, 23, 223, 12, Face.Bold, Title, 228);
        SayLive(() => Music.IsPlaying ? $"Playing · {Music.Current.Subtitle}" : Music.Current.Subtitle, 23, 236, 9.5, Face.Regular, Soft, 228);

        for (var i = 0; i < TracksShown; i++)
        {
            var row = i;
            int Track() => FirstTrack + row;
            string Name() => Track() < Music.Tracks.Count ? $"{Track() + 1}. {Music.Tracks[Track()].Title}" : "";
            rows[i] = Pill(new(23, 373.5 + i * 25.5, 228, 22), "Song", () => Name(),
                new(10.5, Face.Medium, 7, 14.5) { Fill = Glass(.04), Lit = Accent.Cyan.Ink(.24), Dot = true, Left = true },
                () => Music.Play(Track()), () => Track() == Music.Index, Role.Choice);
            rows[i].Detail = Name;
        }

        var side = new Style(10.5, Face.Bold, 12, 15.5);
        Pill(new(30, 506.5, 29, 24), "Previous track", new Caption("", Symbol: Symbol.Previous), side, Music.Previous);
        play = Pill(new(66, 504.5, 27.5, 28), "Play", () => new("", Symbol: Music.IsPlaying ? Symbol.Pause : Symbol.Play),
            new(11.5, Face.Bold, 14, 18) { Fill = Accent.Gold.Ink(), Lit = Accent.Mint.Ink(), Ink = Ink.CalGray(.08) }, Music.Toggle, () => Music.IsPlaying, Role.Toggle);
        next = Pill(new(100.5, 506.5, 29, 24), "Next track", new Caption("", Symbol: Symbol.Next), side, Music.Next);
        shuffle = Pill(new(136.5, 506.5, 33, 24), "Shuffle", new Caption("", Icon.Shuffle), side with { Lit = Accent.Mint.Ink(.35) },
            () => Music.Shuffle = !Music.Shuffle, () => Music.Shuffle, Role.Toggle);

        Say(new("", Icon.Speaker), 23, 554, 10);
        Add(new Slider(new(43, 539.5, 188, 22), "Volume", 0, 1, () => Music.Volume, v => Music.Volume = v, Symbol.Note, Accent.Amber.Ink(), Accent.Gold.Ink(), Ink.Rgb(.25, .16, .04)));
        Say(new("", Icon.LoudSpeaker), 237, 554, 10);
    }

    private int FirstTrack => Math.Max(0, Math.Min(Music.Index - 2, Music.Tracks.Count - TracksShown));

    private void BuildChristmas()
    {
        Say(new(" Christmas", Icon.Santa), 23, 600, 11, Face.Bold, Accent.Gold.Ink());
        Pill(new(171.5, 586.5, 79.5, 19), "Auto Santa", "Auto Santa", new(9.2, Face.Medium, 8, 13) { Lit = Accent.Red.Ink(.38), Dot = true },
            () => Cfg.SantaWithReindeer = !Cfg.SantaWithReindeer, () => Cfg.SantaWithReindeer, Role.Toggle);

        var bold = new Style(10, Face.Semibold, 10, 15);
        Pill(new(23, 611.5, 85.5, 23), "Call Santa", new Caption(" Call Santa", Icon.Santa), bold with { Fill = Accent.Red.Ink(.85) }, () => { if (IsRunning) Scene.StartReindeer(true); });
        Pill(new(113, 611.5, 50, 23), "Fly", new Caption(" Fly", Icon.Deer), bold with { Fill = Glass(.10) }, () => { if (IsRunning) Scene.StartReindeer(); });
        Pill(new(181, 611.5, 70, 23), "Bells", new Caption(" Bells", Icon.Bell), new(10, Face.Medium, 10, 15) { Lit = Accent.Gold.Ink(.35), Dot = true },
            () => Cfg.Jingle = !Cfg.Jingle, () => Cfg.Jingle, Role.Toggle);

        Say("Fly every", 23, 653, 9.5, Face.Regular, Soft);
        double[] at = [69, 115.5, 162, 208.5];
        for (var i = 0; i < 4; i++) Minutes(at[i], 640.5, 42.5, "Fly", ReindeerMinutes[i], Accent.Cyan.Ink(.42), () => Cfg.ReindeerInterval, v => Cfg.ReindeerInterval = v);

        Say(new(" Trees", Icon.Tree), 23, 680, 10.5, Face.Semibold);
        Pill(new(114, 667, 47, 19), "Add a tree", "+ Tree", new(9, Face.Semibold, 7, 13) { Fill = Accent.Mint.Ink(.28) }, () => { if (IsRunning) Scene.AddExtraTree(); });
        Pill(new(165, 667, 42, 19), "Clear trees", "Clear", new(9, Face.Medium, 7, 13) { Fill = Accent.Red.Ink(.26) }, Scene.ClearTreesOneByOne);
        Switch(211, 665.5, "Trees", Accent.Mint, () => Cfg.ChristmasTreesEnabled, () => PlantTrees(!Cfg.ChristmasTreesEnabled, Cfg.ChristmasTreePlacement));
        Say("Place", 23, 706, 9.5, Face.Regular, Soft);
        string[] places = ["Taskbar", "Edge", "Both"];
        for (var i = 0; i < 3; i++)
        {
            var place = i;
            Pill(new(52.5 + i * 67.5, 693.5, 63.5, 19), $"Trees: {places[i]}", places[i], new(9.5, Face.Medium, 7, 12.5) { Fill = Glass(.05), Lit = Accent.Mint.Ink(.45), Left = true },
                () => PlantTrees(true, place), () => Cfg.ChristmasTreePlacement == place, Role.Choice);
        }

        Say(new("", Icon.Paws), 23, 728.5, 10.5);
        SayLive(() => $" Christmas Friends ({(Cfg.BuddiesEnabled ? Cfg.BuddyCounts.Sum() : 0)})", 38, 728.5, 10.5, Face.Semibold, Title, 160);
        Say("Use − / + to add or remove friends", 23, 740.5, 8.5, Face.Regular, Soft);
        Switch(211, 719.5, "Christmas Friends", Accent.Gold, () => Cfg.BuddiesEnabled, () =>
        {
            Cfg.BuddiesEnabled = !Cfg.BuddiesEnabled;
            Scene.SetupBuddiesIfNeeded();
        });
        (string, Icon)[] friends = [("Puppies", Icon.Dog), ("Penguins", Icon.Penguin), ("Reindeer", Icon.Deer), ("Gingerbread men", Icon.Cupcake), ("Polar bears", Icon.Bear), ("Elves", Icon.Elf)];
        for (var i = 0; i < 6; i++)
        {
            var kind = (BuddyKind)i;
            int Count() => Cfg.BuddiesEnabled ? Cfg.BuddyCounts[(int)kind] : 0;
            Add(new Stepper(new((i % 3) switch { 0 => 23, 1 => 100.5, _ => 177.5 }, 748.5 + i / 3 * 28, i % 3 == 1 ? 73 : 73.5, 24), friends[i].Item1, friends[i].Item2, Count, delta =>
            {
                if (delta >= -1) Scene.AdjustBuddyCount(kind, delta);
                else for (var n = Cfg.BuddyCounts[(int)kind]; n > 0; n--) Scene.AdjustBuddyCount(kind, -1);
            }));
        }
    }

    private void PlantTrees(bool on, int place)
    {
        Cfg.ChristmasTreesEnabled = on;
        Cfg.ChristmasTreePlacement = place;
        Scene.RebuildTrees();
    }

    private void Minutes(double x, double y, double width, string what, int minutes, Ink lit, Func<double> get, Action<double> set) =>
        Pill(new(x, y, width, 19), $"{what} every {minutes} minute{(minutes == 1 ? "" : "s")}", $"{minutes}m", new(9.5, Face.Medium, 7, 12.5) { Fill = Glass(.05), Lit = lit, Left = true },
            () => set(minutes * 60), () => get() == minutes * 60, Role.Choice);

    private void BuildSnowSettings()
    {
        Say(new(" Snow Settings", Icon.SnowCloud), 280, 196, 11, Face.Bold, Accent.Gold.Ink());
        Row("Snowfall", 222, 40, 950, () => Cfg.TargetFlakes, v =>
        {
            var speed = Cfg.FallSpeed;
            Cfg.TargetFlakes = (int)Math.Round(v);
            Scene.RescaleFlakeSpeeds(speed, Cfg.FallSpeed);
        }, () => Cfg.TargetFlakes switch { < 140 => "Flurries", < 280 => "Light", < 460 => "Steady", < 700 => "Heavy", _ => "Blizzard" },
            "Flurries", "Blizzard", Symbol.Flake, Ink.Cal(.36, .68, .90), Ink.Cal(.78, .90, .98), Ink.Rgb(.14, .34, .68), snowy: true);
        Row("Flake Size", 279.5, .55, 1.65, () => Cfg.FlakeSizeScale, v => Cfg.FlakeSizeScale = v,
            () => Cfg.FlakeSizeScale switch { < .75 => "Fine", < .95 => "Light", < 1.18 => "Medium", < 1.42 => "Fluffy", _ => "Large" },
            "Fine", "Large", Symbol.Cluster, Accent.Violet.Ink(), Accent.Cyan.Ink(), Ink.Rgb(.22, .26, .64));
        Row("Wind", 337, -1, 1, () => Cfg.WindBias, v => Cfg.WindBias = Math.Abs(v) < .05 ? 0 : v, () =>
        {
            var wind = Cfg.WindBias;
            var side = wind < 0 ? "Left" : "Right";
            return Math.Abs(wind) < .08 ? "Calm" : Math.Abs(wind) > .55 ? "Strong " + side : side;
        }, "← Left", "Right →", Symbol.Wind, Accent.Mint.Ink(), Accent.Cyan.Ink(), Ink.Rgb(.08, .42, .52), centred: true);
        Row("Snow Depth", 394.5, 10, 48, () => Cfg.DriftDepth, v => { Cfg.DriftDepth = Math.Round(v); Scene.SyncDriftDepth(); }, () => $"{Cfg.DriftDepth:0} pt",
            "Shallow", "Deep", Symbol.Peaks, Ink.Cal(.62, .80, .96), Ink.White, Ink.Rgb(.14, .30, .60));
    }

    private void BuildSnowplow()
    {
        Say(new(" Snowplow", Icon.Tractor), 280, 468.5, 11, Face.Bold, Accent.Gold.Ink());
        Pill(new(447.5, 455, 65.5, 19), "Preview changes to the snowplow", "Preview", new(9.2, Face.Medium, 8, 13) { Lit = Accent.Mint.Ink(.28), Dot = true },
            () => Cfg.PlowLivePreview = !Cfg.PlowLivePreview, () => Cfg.PlowLivePreview, Role.Toggle);
        (string, Ink[], Accent)[] styles =
        [
            ("Yellow", [Ink.Cal(.96, .72, .14), Ink.Black], Accent.Gold),
            ("Red", [Ink.Cal(.84, .14, .18), Ink.White], Accent.Red),
            ("Gingerbread", [Ink.Cal(.64, .36, .18), Ink.Cal(.95, .25, .30), Ink.White], Accent.Mint),
            ("Ice", [Ink.Cal(.38, .74, .98), Ink.White], Accent.Cyan),
        ];
        for (var i = 0; i < 4; i++)
        {
            var style = i;
            Preset(280 + i * 59.5, 480.5, "Snowplow", styles[i].Item1, styles[i].Item2, styles[i].Item3, () => Cfg.PlowStyle == style, () =>
            {
                Cfg.PlowStyle = style;
                if (Cfg.PlowLivePreview && IsRunning) Scene.PreviewPlowStyle();
            });
        }
        Row("Speed", 535.5, .5, 2.2, () => Cfg.PlowSpeedScale, v =>
        {
            Cfg.PlowSpeedScale = v;
            if (!Cfg.PlowLivePreview || !IsRunning) return;
            Scene.UpdatePlowSpeed(false);
            showPlowAt = now + .32;
        }, () => FormattableString.Invariant($"{Cfg.PlowSpeedScale:0.0}x"), "Slow", "Fast", Symbol.Gauge, Accent.Red.Ink(), Accent.Gold.Ink(), Ink.Rgb(.55, .16, .10));
        Say("Plow every", 280, 589, 9.5, Face.Regular, Soft);
        double[] at = [334, 380, 425.5, 471.5], widths = [42, 41.5, 42, 41.5];
        for (var i = 0; i < 4; i++) Minutes(at[i], 576.5, widths[i], "Plow", PlowMinutes[i], Accent.Gold.Ink(.45), () => Cfg.SweepInterval, v => Cfg.SweepInterval = v);
    }

    private void BuildLights()
    {
        void Light(bool on, int preset)
        {
            Cfg.GarlandsEnabled = on;
            Cfg.GarlandPreset = preset;
            Scene.RebuildGarlands();
        }

        Say(new(" String Lights", Icon.Sparkles), 280, 636.5, 11, Face.Bold, Accent.Gold.Ink());
        Switch(473, 621.5, "String Lights", Accent.Gold, () => Cfg.GarlandsEnabled, () => Light(!Cfg.GarlandsEnabled, Cfg.GarlandPreset));
        Ink yellow = Ink.Rgb(1, 214 / 255.0, 0), blue = Ink.Rgb(0, 145 / 255.0, 1), pink = Ink.Rgb(1, 55 / 255.0, 95 / 255.0), mint = Ink.Rgb(0, 218 / 255.0, 195 / 255.0);
        (string, Ink[])[] palettes =
        [
            ("Classic", [Ink.SystemRed, yellow, Ink.SystemGreen, blue]),
            ("Warm", [Ink.Cal(1, .85, .5), Ink.Cal(1, .72, .3), Ink.Cal(1, .92, .7)]),
            ("Ice", [Ink.Cal(.6, .86, 1), Ink.Cal(.35, .68, 1), Ink.White]),
            ("Candy", [pink, mint, Ink.SystemRed, Ink.White]),
        ];
        for (var i = 0; i < 4; i++)
        {
            var preset = i;
            Preset(280 + i * 59.5, 650, "String lights", palettes[i].Item1, palettes[i].Item2, Accent.Cyan, () => Cfg.GarlandPreset == preset, () => Light(true, preset));
        }
        Row("Twinkle Speed", 705, 0, 1, () => Cfg.GarlandTwinkle, v => Cfg.GarlandTwinkle = v,
            () => Cfg.GarlandTwinkle switch { < .25 => "Gentle", < .55 => "Soft", < .80 => "Bright", _ => "Party" },
            "Gentle", "Party", Symbol.Sparkle, Ink.Cal(.98, .52, .24), Accent.Gold.Ink(), Ink.Rgb(.55, .24, .04));
        Say(new(" Snow in Full Screen", Icon.Clapper), 280, 756, 10.5, Face.Semibold);
        Say("Turn off to save power during video", 280, 767.5, 8.5, Face.Regular, Soft);
        Switch(473, 746.5, "Snow in Full Screen", Accent.Cyan, () => Cfg.ShowOverFullscreen, () => Cfg.ShowOverFullscreen = !Cfg.ShowOverFullscreen);
        Say(new(" Shake Snow off the Taskbar", Icon.Magnet), 280, 786, 10.5, Face.Semibold);
        Say("Applies when you point at the taskbar", 280, 797.5, 8.5, Face.Regular, Soft);
        Switch(473, 776.5, "Shake Snow off the Taskbar", Accent.Violet, () => Cfg.TaskbarHoverDropSnow, () => Cfg.TaskbarHoverDropSnow = !Cfg.TaskbarHoverDropSnow);
    }

    private void BuildFooter()
    {
        var toggle = new Style(10, Face.Medium, 12, 15) { Lit = Accent.Mint.Ink(.32), Dot = true };
        Pill(new(13, 816.5, 99, 23), "Low Power", new Caption(" Low Power", Icon.Leaves), toggle, () => Cfg.SaveBattery = !Cfg.SaveBattery, () => Cfg.SaveBattery, Role.Toggle);
        Pill(new(119, 816.5, 110, 23), "Open at Login", new Caption(" Open at Login", Symbol: Symbol.Power), toggle, host.ToggleOpensAtLogin, () => host.OpensAtLogin, Role.Toggle);
        Pill(new(236, 816.5, 97.5, 23), "Cabin Scene", new Caption(" Cabin Scene", Icon.Tree), new(10, Face.Semibold, 12, 15) { Fill = Accent.Violet.Ink(.34) }, host.StartCabinScene);
        idle = Pill(new(340.5, 816.5, 54.5, 23), "Start the cabin scene when idle", () => new(IdleLabel, Symbol: Symbol.Timer),
            new(9.5, Face.Medium, 12, 14.5) { Dot = true }, () => Cfg.ScreensaverIdleSeconds = IdleSeconds[(Array.IndexOf(IdleSeconds, Cfg.ScreensaverIdleSeconds) + 1) % IdleSeconds.Length],
            () => Cfg.ScreensaverIdleSeconds > 0, Role.Toggle, "Start the cabin scene when the PC is idle.");
        idle.Detail = () => IdleLabel.Trim();
        tip = Add(new Item(new(409, 820, 116, 16), c => c.Text(Lettering.Fit("Sweep snow to roll a ball", Face.Regular, 9.5, tip.Frame.Width), tip.Frame.X, 831, Face.Regular, 9.5, Soft)));
    }

    private static string IdleLabel => Cfg.ScreensaverIdleSeconds switch { <= 0 => " Off", < 60 and var s => $" {s}s", var s => $" {s / 60}m" };

    /// <summary>Moves the parts whose place depends on the length of a text.</summary>
    private void Arrange()
    {
        static double Half(double width) => Math.Ceiling(width * 2 - .01) / 2;
        var words = new Caption(host.IsPaused ? " Resume" : " Pause", Symbol: host.IsPaused ? Symbol.Play : Symbol.Pause);
        var width = host.IsPaused ? 18 + Half(words.Measure(11, Face.Semibold)) : 61;
        pause.Frame = pause.Frame with { X = 480.5 - width, Width = width };
        popup.Frame = popup.Frame with { X = pause.Frame.X - 8 - popup.Frame.Width };

        var sizes = stats.Select(s => 32 + Half(Lettering.Width(s, Face.Bold, 10))).ToArray();
        var x = 32 + Math.Max(75.5, 12 + Half(Lettering.Width(Status, Face.Medium, 10)));
        x = Math.Max(107.5, Math.Min(x, popup.Frame.X - 8 - sizes.Sum() - 10));
        for (var i = 0; i < 3; i++)
        {
            chips[i].Frame = new(x, 36, sizes[i], 19);
            x += sizes[i] + 5;
        }

        for (var i = 0; i < TracksShown; i++) rows[i].Frame = FirstTrack + i < Music.Tracks.Count ? new(23, 373.5 + i * 25.5, 228, 22) : default;
        play.Frame = play.Frame with { Width = Music.IsPlaying ? 25.5 : 27.5 };
        next.Frame = next.Frame with { X = play.Frame.MaxX + 7 };
        shuffle.Frame = shuffle.Frame with { X = next.Frame.MaxX + 7 };
        idle.Frame = idle.Frame with { Width = 29 + Half(new Caption(IdleLabel, Symbol: Symbol.Timer).Measure(9.5, Face.Medium)) };
        tip.Frame = tip.Frame with { X = idle.Frame.MaxX + 14, Width = 525 - idle.Frame.MaxX - 14 };
    }

    // ---- Snow over the whole panel ----

    private readonly record struct Speck(double X, double Y, double Size, double Alpha, double Start, double Period);
    private readonly List<Speck> specks = [];

    private readonly Drizzle fine = new(9, 8.5, 20, 10, Math.PI / 2, .26, .14, .06, .42, .25, -.05, Ink.White, static () => new(Rng.Unit() * Width, Rng.Unit() * Height));
    private readonly Drizzle flakes = new(4.2, 7.5, 30, 12, Math.PI / 2, .30, .30, .14, .56, .25, -.06, Ink.Cal(.88, .95, 1), static () => new(Rng.Unit() * Width, Rng.Unit() * Height));

    // The same seed as the Mac, so the specks sit in the same places.
    private void MakeSpecks()
    {
        ulong seed = 20261225;
        double Next()
        {
            seed = seed * 6364136223846793005 + 1442695040888963407;
            return (seed >> 33 & 0xFFFF) / 65535.0;
        }
        for (var i = 0; i < 52; i++)
        {
            double fx = .03 + Next() * .94, fy = .03 + Next() * .94;
            var size = i % 5 == 0 ? 2.6 + Next() * 1.4 : 1.1 + Next() * 1.2;
            var alpha = i % 5 == 0 ? .34 + Next() * .28 : .16 + Next() * .24;
            // The Mac places them once, when its panel is still ten points shorter.
            specks.Add(new(Width * fx, Height - (Height - 10) * fy - size, size, alpha, i * .19, i % 3 == 0 ? 1.6 + i % 5 * .45 : 0));
        }
    }

    private void PaintSnow(Canvas c)
    {
        var ice = Ink.Cal(.92, .96, 1);
        foreach (var s in specks)
        {
            var age = now - s.Start;
            var glow = 1.0;
            if (s.Period > 0 && age > 0)
            {
                var phase = age / s.Period % 2;
                glow = .35 + .65 * (phase < 1 ? phase : 2 - phase);
            }
            c.FillEllipse(new(s.X, s.Y, s.Size, s.Size), ice.WithAlpha(s.Alpha * glow));
        }
        fine.Paint(c);
        flakes.Paint(c);
    }

    // ---- Drawing ----

    private Surface? plain, page;
    private double pageScale;

    private static void PaintBackdrop(Canvas c)
    {
        var shape = VectorPath.Rounded(new(0, 0, Width, Height), 17);
        c.Save();
        c.Clip(shape);
        c.Save();
        c.Concat(new(Width, 0, 0, Height, 0, 0));
        c.Linear(new Gradient(new(0, Ink.Cal(.12, .15, .32, .97)), new(.45, Ink.Cal(.08, .11, .24, .97)), new(1, Ink.Cal(.06, .08, .19, .98))), new(.15, 0), new(.85, 1), true, true);
        c.Restore();
        c.Linear(Gradient.Evenly(Ink.Cal(.42, .26, .78, .22), Ink.Cal(.20, .56, .92, .08), Ink.Cal(.20, .56, .92, 0)), new(0, 0), new(0, 170));
        c.Restore();
        c.Stroke(VectorPath.Rounded(new Box(0, 0, Width, Height).Inset(.55, .55), 16.45), Ink.Cal(.98, .80, .38, .36), 1.1);
        Plate(c, new(13, 24, 512, 43), 12, Ink.Cal(.16, .20, .38, .88), Accent.Gold.Ink(.42));
        foreach (var box in new Box[] { new(13, 176, 248, 394.5), new(13, 578.5, 248, 230), new(270, 176, 253, 262), new(270, 446, 253, 158.5), new(270, 612.5, 253, 196) })
            Plate(c, box, 12, card, CardRim);
    }

    /// <summary>Starts the drifting snow afresh for a panel that is about to appear.</summary>
    public void Open(double time)
    {
        now = statsAt = time;
        ReadStats();
        fine.Prepare();
        flakes.Prepare();
        foreach (var slider in items.OfType<Slider>()) slider.Prepare();
        foreach (var control in controls) control.Reset();
        hot = held = Focus = null;
        menuIsOpen = false;
    }

    private void ReadStats() => stats = [Stats.FlakesLanded.ToString("N0"), Stats.SnowmenBuilt.ToString("N0"), Stats.PlowTrips.ToString("N0")];

    /// <summary>Keeps time. Called on every frame, whether or not the panel is showing.</summary>
    public void Tick(double time)
    {
        now = time;
        if (now < showPlowAt) return;
        showPlowAt = double.PositiveInfinity;
        if (Cfg.PlowLivePreview && IsRunning) Scene.UpdatePlowSpeed(true);
    }

    private double drawnAt;

    public void Render(Surface to, double scale)
    {
        if (now >= statsAt + .5) { statsAt = now; ReadStats(); }
        var dt = Math.Clamp(now - drawnAt, 0, .1);
        drawnAt = now;
        fine.Advance(dt);
        flakes.Advance(dt);
        foreach (var slider in items.OfType<Slider>()) slider.Advance(dt);

        Arrange();
        if (page is null || page.Width != to.Width || page.Height != to.Height || pageScale != scale)
        {
            page?.Dispose();
            plain?.Dispose();
            (plain, page, pageScale) = (new(to.Width, to.Height), new(to.Width, to.Height), scale);
            PaintBackdrop(new(plain, Affine.Scaling(scale, scale)));
            foreach (var item in items) item.Painted = (item.Look, item.Area);
            Repaint(new(0, 0, Width, Height));
        }
        foreach (var item in items)
        {
            if (item.IsLive) continue;
            var look = (item.Look, item.Area);
            if (item.Painted is not { } old || old == look) continue;
            item.Painted = look;
            Repaint(old.Area);
            if (old.Area != look.Area) Repaint(look.Area);
        }

        for (var y = 0; y < to.Height; y++) page.Row(y).CopyTo(to.Row(y));
        var c = new Canvas(to, Affine.Scaling(scale, scale));
        foreach (var item in items) if (item.IsLive) item.Paint(c);
        PaintSnow(c);
        if (Focus is { } focus) c.Stroke(VectorPath.Rounded(focus.Frame.Inset(-2.5, -2.5), 10), Ink.Rgb(.45, .72, 1, .9), 2);
        if (menuIsOpen) PaintMenu(c);
    }

    /// <summary>Restores an area from the empty panel and draws everything in it again.</summary>
    private void Repaint(Box area)
    {
        int x0 = Math.Max(0, (int)Math.Floor(area.X * pageScale)), y0 = Math.Max(0, (int)Math.Floor(area.Y * pageScale));
        int x1 = Math.Min(page!.Width, (int)Math.Ceiling(area.MaxX * pageScale)), y1 = Math.Min(page.Height, (int)Math.Ceiling(area.MaxY * pageScale));
        if (x0 >= x1 || y0 >= y1) return;
        for (var y = y0; y < y1; y++) plain!.Row(y)[x0..x1].CopyTo(page.Row(y)[x0..x1]);
        var box = new Box(x0 / pageScale, y0 / pageScale, (x1 - x0) / pageScale, (y1 - y0) / pageScale);
        var c = new Canvas(page, Affine.Scaling(pageScale, pageScale));
        c.Clip(box);
        foreach (var item in items) if (!item.IsLive && item.Area.Intersects(box)) item.Paint(c);
    }

    // ---- The weather menu ----

    private const double MenuRow = 22;
    private bool menuIsOpen, menuMoved;
    private int menuChoice;
    private double menuOpenedAt;

    private Box MenuBox => new(popup.Frame.X - 13, Math.Max(5, popup.Frame.Y - 6 - (int)Scene.Weather * MenuRow), popup.Frame.Width + 24, WeatherNames.Length * MenuRow + 10);

    private int MenuRowAt(Pt p)
    {
        var box = MenuBox;
        var row = (int)Math.Floor((p.Y - box.Y - 5) / MenuRow);
        return box.Contains(p) && row >= 0 && row < WeatherNames.Length ? row : -1;
    }

    private void OpenMenu()
    {
        (menuIsOpen, menuMoved, menuChoice, menuOpenedAt) = (true, false, (int)Scene.Weather, now);
    }

    private void Choose(int row)
    {
        menuIsOpen = false;
        if (row >= 0) Scene.SetWeather((Weather)row);
    }

    private void PaintMenu(Canvas c)
    {
        var box = MenuBox;
        var shape = VectorPath.Rounded(box, 9);
        c.Shadow(shape, Ink.Black.WithAlpha(.45), 0, 5, 18);
        Plate(c, box, 9, Ink.Rgb(.17, .19, .25, .985), Glass(.16), .75);
        for (var i = 0; i < WeatherNames.Length; i++)
        {
            var y = box.Y + 5 + i * MenuRow;
            if (i == menuChoice) c.FillRounded(new(box.X + 5, y, box.Width - 10, MenuRow), 5, Ink.Rgb(.02, .486, 1));
            if (i == (int)Scene.Weather) Symbols.Draw(c, Symbol.Check, box.X + 14, y + MenuRow / 2, .9, Ink.White);
            c.Text(WeatherNames[i], box.X + 23, y + 15.7, Face.Regular, 13, Ink.White.WithAlpha(i == menuChoice ? 1 : .88), -.004);
        }
    }

    // ---- Pointer and keyboard ----

    private Control? hot, held;

    private Control? ControlAt(Pt p) => controls.Find(c => c.Frame.Contains(p));

    /// <summary>The hint for what is under the pointer.</summary>
    public string? TipAt(Pt p) => menuIsOpen ? null : ControlAt(p)?.Tip;

    private void Hover(Control? control)
    {
        if (control == hot) return;
        hot?.Leave();
        hot = control;
        hot?.Enter();
    }

    public void PointerMoved(Pt p)
    {
        if (menuIsOpen)
        {
            var row = MenuRowAt(p);
            menuMoved |= row != menuChoice;
            menuChoice = row;
        }
        else if (held is not null) held.Drag(p);
        else Hover(ControlAt(p));
    }

    public void PointerLeft()
    {
        if (held is null) Hover(null);
    }

    public void PointerDown(Pt p)
    {
        Focus = null;
        if (menuIsOpen)
        {
            // A click outside only closes the menu.
            if (MenuRowAt(p) < 0) menuIsOpen = false;
            menuMoved = true;
            return;
        }
        Hover(ControlAt(p));
        held = hot;
        held?.Press(p);
    }

    public void PointerUp(Pt p)
    {
        if (menuIsOpen)
        {
            // Holding the button, moving to a line and letting go chooses it, and so does a second click.
            if (menuMoved || now - menuOpenedAt > .4) Choose(MenuRowAt(p));
        }
        var control = held;
        held = null;
        control?.Release(p);
        if (!menuIsOpen && ControlAt(p) != hot) Hover(ControlAt(p));
    }

    /// <summary>False when the panel should close.</summary>
    public bool Press(PanelKey key)
    {
        if (menuIsOpen)
        {
            var count = WeatherNames.Length;
            if (key is PanelKey.Up or PanelKey.Left) menuChoice = menuChoice <= 0 ? count - 1 : menuChoice - 1;
            else if (key is PanelKey.Down or PanelKey.Right) menuChoice = (menuChoice + 1) % count;
            else Choose(key == PanelKey.Activate ? menuChoice : -1);
            return true;
        }
        switch (key)
        {
            case PanelKey.Cancel: return false;
            case PanelKey.Next or PanelKey.Previous:
                var reachable = controls.FindAll(c => c.Frame.Width > 0);
                var at = Focus is null ? key == PanelKey.Next ? -1 : reachable.Count : reachable.IndexOf(Focus);
                Focus = reachable[(at + (key == PanelKey.Next ? 1 : reachable.Count - 1)) % reachable.Count];
                break;
            case PanelKey.Activate: Focus?.Activate(); break;
            default: Focus?.Step(key is PanelKey.Up or PanelKey.Right ? 1 : -1); break;
        }
        return true;
    }

    public void Dispose()
    {
        page?.Dispose();
        plain?.Dispose();
    }
}
