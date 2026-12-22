using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using Hearthfall;
using static Hearthfall.Checks;

// These run on any computer with the .NET SDK. Only the thin layer that talks to Windows is left out.
var root = AppContext.BaseDirectory;
while (!Directory.Exists(Path.Combine(root, "assets", "music"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("Run this from the repository");
var recordings = Path.Combine(root, "assets", "music");

// The same snow every time. Another number as an argument gives other snow.
Rng.Seed(args is [var seed] ? ulong.Parse(seed) : 1);

SnowScene.RunChecks();
CheckPixels();
CheckSettings();
CheckPlayback();
CheckPlaces();
CheckPace();
CheckTrayIcon();
CheckSounds();
CheckSongs();
CheckPanel();
CheckCabin();
Console.WriteLine("Windows checks passed.");

// Windows expects premultiplied colours. A channel brighter than its alpha shows up as a glowing speck.
static bool IsPremultiplied(Surface image)
{
    for (var y = 0; y < image.Height; y++)
        foreach (var p in image.Row(y))
            if ((p >> 16 & 255) > p >> 24 || (p >> 8 & 255) > p >> 24 || (p & 255) > p >> 24) return false;
    return true;
}

static int Painted(Surface image)
{
    var count = 0;
    for (var y = 0; y < image.Height; y++) foreach (var p in image.Row(y)) if (p >> 24 != 0) count++;
    return count;
}

static bool SamePixels(Surface a, Surface b)
{
    for (var y = 0; y < a.Height; y++) if (!a.Row(y).SequenceEqual(b.Row(y))) return false;
    return true;
}

void CheckPixels()
{
    var scene = new SnowScene(new(640, 400)) { ReadDesktop = () => new([new(1, new(120, 90, 300, 200), new(640, 400))], 48) };
    var renderer = new Renderer();
    using Surface kept = new(960, 600), fresh = new(960, 600), sky = new(960, 600);
    scene.StartReindeer(true);
    for (var i = 0; i < 240; i++)
    {
        scene.Tick(i / 60.0);
        renderer.Render(scene, kept, 1.5);
        if (i % 60 != 59) continue;
        // Only what changed is drawn again. That has to leave the same picture as starting over.
        new Renderer().Render(scene, fresh, 1.5);
        Need(SamePixels(kept, fresh), "Partial redraws should match a full one");
        fresh.Clear();
    }
    Need(IsPremultiplied(kept) && Painted(kept) is > 5000 and < 960 * 600 / 2, "The snow should leave most of the screen see-through");
    new Renderer().Render(scene.NightSky, sky, 1.5);
    scene.GarlandStage.Tick(1);
    new Renderer().Render(scene.GarlandStage, fresh, 1.5, 0, sky);
    Need(IsPremultiplied(fresh) && fresh.Row(3)[480] >> 24 > 0 && fresh.Row(590)[480] == 0, "The lights and night sky should stay at the top");
}

void CheckSettings()
{
    var folder = Directory.CreateTempSubdirectory("hearthfall-checks-").FullName;
    try
    {
        var path = Path.Combine(folder, "Hearthfall", "settings.json");
        Need(JsonSerializer.Serialize(Preferences.Load(path)) == JsonSerializer.Serialize(new Preferences()), "Without a file the usual settings should apply");
        var saved = new Preferences
        {
            Weather = Weather.Fireflies, TrackWindows = false, Lights = false, Buddies = false, Trees = false, AutoPlow = false, LowPower = true, Frost = true,
            Snowfall = 700, Depth = 31, LightPalette = 2, Wind = -.35, Volume = .25, WindowSnow = false, TaskbarSnow = false, Snowballs = false, FlakeSize = 1.3,
            TreePlacement = 2, BuddyCounts = [0, 1, 2, 3, 0, 1], PlowStyle = 3, PlowSpeed = 1.7, PlowPreview = false, PlowMinutes = 10, ReindeerMinutes = 30,
            Santa = false, Bells = true, Twinkle = .9, OverFullscreen = false, ShakeTaskbar = true, CabinIdleSeconds = 180, Songs = [Path.Combine(folder, "away.mp3")],
        };
        foreach (var setting in typeof(Preferences).GetProperties().Where(p => p.CanWrite))
            Need(JsonSerializer.Serialize(setting.GetValue(saved)) != JsonSerializer.Serialize(setting.GetValue(new Preferences())), $"This check should change {setting.Name}");
        saved.Save(path);
        var loaded = Preferences.Load(path);
        loaded.Apply();
        var scene = new SnowScene(new(640, 480), loaded.Weather) { Frost = { IsEnabled = loaded.Frost } };
        var music = new Jukebox(recordings, loaded.Songs!, new TestPlayer()) { Volume = loaded.Volume };
        Need(JsonSerializer.Serialize(Preferences.Current(scene, music)) == JsonSerializer.Serialize(saved), "Every setting should survive a restart");

        File.WriteAllText(path, """{"Weather":1,"TrackWindows":false,"Lights":true,"Buddies":true,"Trees":false,"AutoPlow":false,"LowPower":false,"Frost":true,"Snowfall":500,"Depth":30,"LightPalette":2,"Wind":-0.5,"Volume":0.4}""");
        var old = Preferences.Load(path);
        Need(old is { Weather: Weather.Rain, TrackWindows: false, Trees: false, Snowfall: 500, Wind: -.5, WindowSnow: true, PlowStyle: 1, Songs: null }, "Settings from version 0.1.2 should carry over");

        File.WriteAllText(path, """{"Weather":42,"Snowfall":99999,"PlowStyle":-3,"PlowMinutes":2,"ReindeerMinutes":7,"BuddyCounts":[9,9,9,9,9,9],"CabinIdleSeconds":5,"Volume":8,"Depth":1}""");
        var odd = Preferences.Load(path);
        odd.Apply();
        Need(odd is { Weather: Weather.Snow, Volume: 1 } && Cfg.TargetFlakes == 950 && Cfg.PlowStyle == 0 && Cfg.SweepInterval == 180 && Cfg.ReindeerInterval == 300
            && Cfg.BuddyCounts.Max() <= SnowScene.MaxPerBuddy && Cfg.ScreensaverIdleSeconds == 0 && Cfg.DriftDepth == 10, "Values the panel cannot set should be put right");
        File.WriteAllText(path, "{ not a settings file");
        Need(Preferences.Load(path).Snowfall == 310, "A damaged file should mean the usual settings");
    }
    finally
    {
        Directory.Delete(folder, true);
        new Preferences { BuddyCounts = [1, 1, 1, 1, 1, 1] }.Apply();
    }
}

void CheckPlayback()
{
    var scene = new SnowScene(new(640, 480));
    var playback = new Playback(scene);
    scene.Tick(0);
    Need(playback.IsRunning, "It should be snowing from the start");
    playback.TogglePause();
    Need(!playback.IsShowing && !scene.SnowfallEnabled, "Pause should clear the desktop");
    playback.TogglePause();
    Need(playback.IsRunning && scene.SnowfallEnabled, "Resume should bring the snow back");
    playback.IsSuspended = true;
    Need(playback.IsShowing && !playback.IsRunning, "Nothing should move while the display is off");
    playback.IsSuspended = false;

    playback.NoteFullscreen(true);
    Need(playback.IsRunning, "Snow should fall over full-screen apps unless that is turned off");
    Cfg.ShowOverFullscreen = false;
    playback.NoteFullscreen(true);
    Need(playback.IsHiddenForFullscreen && !playback.IsPaused, "The snow should step aside for a full-screen app");
    playback.NoteFullscreen(false);
    Need(playback.IsRunning, "It should return afterwards");
    playback.NoteFullscreen(true);
    playback.TogglePause();
    playback.TogglePause();
    Need(playback.IsRunning, "Resuming by hand should show the snow over a full-screen app");
    playback.TogglePause();
    playback.NoteFullscreen(true);
    playback.NoteFullscreen(false);
    Need(playback.IsPaused, "A full-screen app should not end a pause");
    Cfg.ShowOverFullscreen = true;
}

void CheckPlaces()
{
    var screen = new ScreenSpace(0, 0, 2880, 1800, 1.5);
    Need(screen.Size == new Sz(1920, 1200) && screen.ToScene(0, 1800) == Pt.Zero && screen.ToScene(2880, 0) == new Pt(1920, 1200), "The scene should start at the bottom left");
    Need(screen.ToScene(300, 150, 600, 450) == new Box(200, 900, 200, 200), "Windows should be turned upside down for the scene");

    var (x, y, width, height, scale) = screen.PlacePanel(0, 0, 2880, 1728, new(2600, 1764));
    Need((width, height, scale) == (807, 1276, 1.5) && x + width == 2871 && y + height == 1719, "The panel should sit above the taskbar, clear of the screen's edge");
    (x, _, width, _, _) = screen.PlacePanel(0, 0, 2880, 1728, new(1500, 1764));
    Need(Math.Abs(x + width / 2.0 - 1500) <= 1, "It should be centred on the icon where there is room");
    (_, y, _, _, _) = screen.PlacePanel(0, 72, 2880, 1800, new(2600, 36));
    Need(y == 81, "It should hang from a taskbar at the top");
    (x, y, width, height, scale) = new ScreenSpace(0, 0, 1366, 768, 1).PlacePanel(0, 0, 1366, 720, null);
    Need(scale < 1 && y == 6 && y + height == 714 && x + width == 1360, "It should shrink to fit a small laptop");
}

void CheckPace()
{
    var pace = new Pace();
    void Spend(double milliseconds, double refreshRate, int frames = 400)
    {
        for (var i = 0; i < frames; i++) pace.Note(milliseconds / 1000, refreshRate);
    }

    Spend(3, 60);
    Need(pace.Refreshes == 1, "Quick frames should follow the screen");
    Spend(25, 60);
    Need(pace.Refreshes == 1, "A slow computer should still aim for 60 frames a second");
    Spend(6, 144);
    Need(pace.Refreshes == 2, "A fast screen should not take up the whole processor");
    Spend(1, 144);
    Need(pace.Refreshes == 1, "It should speed up again once there is time");
    Cfg.SaveBattery = true;
    Spend(1, 60, 1);
    Need(pace.Refreshes == 2, "Low Power should mean 30 frames a second");
    Spend(1, 144, 1);
    Need(pace.Refreshes == 5, "Low Power should mean about 30 on a fast screen too");
    Cfg.SaveBattery = false;
    Spend(1, 60);
    Need(pace.Refreshes == 1, "Leaving Low Power should bring back smooth motion");
}

void CheckTrayIcon()
{
    static uint Pixel(byte[] icon, int size, int x, int y) => BinaryPrimitives.ReadUInt32LittleEndian(icon.AsSpan(62 + ((size - 1 - y) * size + x) * 4));
    foreach (var size in new[] { 16, 20, 24, 32, 40, 48 })
    {
        var icon = TrayArt.Flake(size, 0, false, false);
        Need(icon[6] == size && icon.Length == 22 + BinaryPrimitives.ReadInt32LittleEndian(icon.AsSpan(14)) && BinaryPrimitives.ReadInt32LittleEndian(icon.AsSpan(18)) == 22, "The icon's header should match its contents");
        Need(Pixel(icon, size, size / 2, size / 2) >> 24 > 200 && Pixel(icon, size, 0, 0) >> 24 == 0, "The snowflake should be in the middle");
    }
    byte[] light = TrayArt.Flake(32, 3, false, false), dark = TrayArt.Flake(32, 3, true, false), dim = TrayArt.Flake(32, 3, false, true);
    Need((Pixel(light, 32, 16, 16) & 0xFFFFFF) == 0xFFFFFF && (Pixel(dark, 32, 16, 16) & 0xFFFFFF) == 0, "The snowflake should be white on a dark taskbar and black on a light one");
    Need(Math.Abs((Pixel(dim, 32, 16, 16) >> 24) - 107.0) < 3, "It should be dimmed while paused");
    byte[] first = TrayArt.Flake(48, 0, false, false), last = TrayArt.Flake(48, TrayArt.Frames, false, false);
    var difference = 0.0;
    for (var y = 0; y < 48; y++) for (var x = 0; x < 48; x++) difference += Math.Abs((double)(Pixel(first, 48, x, y) >> 24) - (Pixel(last, 48, x, y) >> 24)) / (48 * 48);
    Need(difference < 3, "A sixth of a turn should look like the start again");
}

void CheckSounds()
{
    foreach (var (samples, seconds) in new[] { (Chimes.Bells(), 2.1), (Chimes.Arrival(), 2.4) })
    {
        var wave = Chimes.Wave(samples);
        Need(Encoding.ASCII.GetString(wave, 0, 4) == "RIFF" && Encoding.ASCII.GetString(wave, 8, 8) == "WAVEfmt " && Encoding.ASCII.GetString(wave, 36, 4) == "data", "The bells should be sound files");
        Need(BitConverter.ToInt32(wave, 4) == wave.Length - 8 && BitConverter.ToInt32(wave, 40) == samples.Length * 2 && wave.Length == 44 + samples.Length * 2, "Their sizes should add up");
        Need(Math.Abs(samples.Length / (double)Chimes.SampleRate - seconds) < .001 && samples.Max() is > 3000 and < 30000, "They should be heard without clipping");
    }
}

void CheckSongs()
{
    var player = new TestPlayer();
    var missing = Path.Combine(recordings, "On a drive that is not there.mp3");
    var music = new Jukebox(recordings, [missing], player);
    Need(music.Tracks.Count == 5 && music.Tracks.All(t => File.Exists(t.Path)), "The five recordings should be there");
    Need(music.Added.SequenceEqual([missing]), "A song on a missing drive should be remembered");
    music.Toggle();
    Need(music.IsPlaying && player.Path == music.Tracks[0].Path, "Play should start the first song");
    music.Toggle();
    music.Toggle();
    Need(player is { Starts: 1, Resumes: 1 }, "Play after a pause should carry on from there");
    player.Finished!();
    Need(music.Index == 1 && player.Path == music.Tracks[1].Path, "The next song should follow by itself");
    music.Previous();
    music.Previous();
    Need(music.Index == 4 && music.IsPlaying, "Previous should wrap around");
    music.Shuffle = true;
    for (var i = 0; i < 50; i++)
    {
        var before = music.Index;
        music.Next();
        Need(music.Index != before && music.Index is >= 0 and < 5, "Shuffle should pick another song");
    }
    player.Failed!();
    Need(!music.IsPlaying, "A song that cannot be played should stop the music");
    var copy = Path.Combine(root, "assets", "music.sha256");
    music.Add([copy, copy, music.Tracks[2].Path!]);
    Need(music.Tracks.Count == 6 && music.Index == 5 && music.Added.Count == 2, "Songs should only be added once");
    Need(new Jukebox(Path.Combine(root, "nowhere"), [], player).Current.Path is null, "Missing recordings should not stop the app");
}

void CheckPanel()
{
    var host = new TestHost(recordings);
    using var panel = new Panel(host);
    using Surface image = new((int)(Panel.Width * 1.25), (int)(Panel.Height * 1.25)), plain = new(image.Width, image.Height);
    var time = 0.0;
    void Run(double seconds)
    {
        for (var end = time + seconds; time < end; time += 1 / 60.0) { panel.Tick(time); panel.Render(image, 1.25); }
    }

    Control Find(string name) => panel.Controls.FirstOrDefault(c => c.Name == name) ?? throw new InvalidOperationException($"There is no {name} on the panel");
    void Click(Control control, double across = .5)
    {
        var at = new Pt(control.Frame.X + control.Frame.Width * across, control.Frame.MidY);
        panel.PointerMoved(at);
        panel.PointerDown(at);
        panel.PointerUp(at);
        Run(.05);
    }

    panel.Open(time);
    Run(.2);
    Need(IsPremultiplied(image) && image.Row(400)[300] >> 24 > 240 && image.Row(0)[0] == 0, "The panel should be solid with rounded corners");
    var frame = new Box(0, 0, Panel.Width, Panel.Height);
    foreach (var control in panel.Controls.Where(c => c.Frame.Width > 0))
    {
        Need(control.Name.Trim().Length > 0, "Every control should have a name for screen readers");
        Need(frame.Contains(new(control.Frame.X, control.Frame.Y)) && frame.Contains(new(control.Frame.MaxX, control.Frame.MaxY)), $"{control.Name} should be inside the panel");
        Need(!panel.Controls.Any(o => o != control && o.Frame.Width > 0 && o.Frame.Inset(.5, .5).Intersects(control.Frame)), $"{control.Name} should not overlap another control");
    }

    Click(Find("Window Snow"));
    Need(!Cfg.SnowOnWindows, "Window Snow should turn off");
    Click(Find("Window Snow"));
    Need(Cfg.SnowOnWindows, "Window Snow should turn back on");
    Cfg.UseWindowPositions = false;
    Click(Find("Window Snow"));
    Need(host.Calls.Remove("privacy"), "Window Snow should ask for window positions when they are off");
    Cfg.UseWindowPositions = true;

    var snowfall = Find("Snowfall");
    Click(snowfall, .999);
    Need(Cfg.TargetFlakes == 950 && snowfall.Value == "Blizzard", "The snowfall slider should reach a blizzard");
    Click(snowfall, .001);
    Need(Cfg.TargetFlakes == 40, "The snowfall slider should reach flurries");
    Cfg.TargetFlakes = 310;

    var weather = panel.Controls.First(c => c.Role == Role.Menu);
    Click(weather);
    panel.Press(PanelKey.Down);
    panel.Press(PanelKey.Activate);
    Need(host.Scene.Weather == Weather.Rain && weather.Name == "Desktop weather: Rain", "The keyboard should choose the weather");
    host.Scene.SetWeather(Weather.Snow);

    // Tab reaches everything once and comes back around.
    HashSet<Control> visited = [];
    while (panel.Press(PanelKey.Next) && visited.Add(panel.Focus!)) { }
    Need(visited.Count == panel.Controls.Count(c => c.Frame.Width > 0), "Tab should reach every control");
    Need(!panel.Press(PanelKey.Cancel), "Escape should close the panel");

    // Everything can be clicked at any time, also while paused.
    foreach (var _ in new[] { 0, 1 })
    {
        foreach (var control in panel.Controls.ToList()) foreach (var across in new[] { .1, .5, .9 }) if (control.Frame.Width > 0) Click(control, across);
        host.TogglePause();
    }
    Need(host.Calls.Contains("credits") && host.Calls.Contains("cabin") && host.Calls.Contains("quit") && host.Calls.Contains("choose"), "The buttons should reach the app");

    // What is kept from earlier frames has to look the same as a panel drawn from scratch. The drifting snow differs.
    panel.PointerLeft();
    Run(.05);
    using var again = new Panel(host);
    again.Tick(time);
    again.Render(plain, 1.25);
    long off = 0;
    for (var y = 0; y < image.Height; y++) for (var x = 0; x < image.Width; x++) if (Math.Abs((int)(image.Row(y)[x] >> 8 & 255) - (int)(plain.Row(y)[x] >> 8 & 255)) > 40) off++;
    Need(off < image.Width * image.Height / 400, $"Partial redraws of the panel should match a full one ({off} pixels differ)");
    new Preferences { BuddyCounts = [1, 1, 1, 1, 1, 1] }.Apply();
}

void CheckCabin()
{
    static string Christmas(int year, int month, int day) => Cabin.Words.For(new(year, month, day, 9, 5, 0), null).Christmas;
    Need(Christmas(2026, 12, 23) == "2 days until Christmas" && Christmas(2026, 12, 24) == "Merry Christmas Eve" && Christmas(2026, 12, 25) == "Merry Christmas", "The cabin should count down to Christmas");
    Need(Christmas(2026, 12, 26) == "364 days until Christmas" && Christmas(2027, 12, 26) == "365 days until Christmas", "It should start over the day after, leap years included");
    using var cabin = new Cabin(new(960, 600));
    using var image = new Surface(1200, 750);
    var words = Cabin.Words.For(new(2026, 12, 22, 9, 5, 0), "Jingle Bells");
    Need(words.Time == "09:05" && words.Music.EndsWith("Jingle Bells"), "The clock should show the time and the song");
    for (var i = 0; i < 90; i++)
    {
        cabin.Tick(i / 30.0);
        cabin.Render(image, 1.25, words);
    }
    Need(Painted(image) == 1200 * 750 && image.Row(375)[600] >> 24 == 255, "The cabin should cover the whole screen");
}

namespace Hearthfall
{
    internal static class Checks
    {
        public static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }

    internal sealed class TestPlayer : ISoundPlayer
    {
        public string? Path;
        public int Starts, Resumes;
        public Action? Finished { get; set; }
        public Action? Failed { get; set; }
        public double Volume { set { } }
        public bool Start(string path) { Path = path; Starts++; return true; }
        public void Resume() => Resumes++;
        public void Pause() { }
    }

    internal sealed class TestHost(string recordings) : IPanelHost
    {
        public readonly List<string> Calls = [];
        public SnowScene Scene { get; } = new(new(1280, 720));
        public Jukebox Music { get; } = new(recordings, [], new TestPlayer());
        public bool IsPaused { get; private set; }
        public bool IsHiddenForFullscreen => false;
        public bool OpensAtLogin { get; private set; }
        public void TogglePause() => IsPaused = !IsPaused;
        public void ToggleOpensAtLogin() => OpensAtLogin = !OpensAtLogin;
        public void Quit() => Calls.Add("quit");
        public void ShowPrivacy() => Calls.Add("privacy");
        public void ShowCredits() => Calls.Add("credits");
        public void ChooseMusic() => Calls.Add("choose");
        public void StartCabinScene() => Calls.Add("cabin");
    }
}
