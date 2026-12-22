using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Hearthfall;

/// <summary>What the settings file holds. Files from version 0.1.2 and earlier have only the first group.</summary>
internal sealed class Preferences
{
    public Weather Weather { get; set; } = Weather.Snow;
    public bool TrackWindows { get; set; } = true;
    public bool Lights { get; set; } = true;
    public bool Buddies { get; set; } = true;
    public bool Trees { get; set; } = true;
    public bool AutoPlow { get; set; } = true;
    public bool LowPower { get; set; }
    public bool Frost { get; set; }
    public int Snowfall { get; set; } = 310;
    public int Depth { get; set; } = 24;
    public int LightPalette { get; set; }
    public double Wind { get; set; }
    public double Volume { get; set; } = .68;

    public bool WindowSnow { get; set; } = true;
    public bool TaskbarSnow { get; set; } = true;
    public bool Snowballs { get; set; } = true;
    public double FlakeSize { get; set; } = 1;
    public int TreePlacement { get; set; }
    public int[]? BuddyCounts { get; set; }
    public int PlowStyle { get; set; } = 1;
    public double PlowSpeed { get; set; } = 1;
    public bool PlowPreview { get; set; } = true;
    public int PlowMinutes { get; set; } = 3;
    public int ReindeerMinutes { get; set; } = 5;
    public bool Santa { get; set; } = true;
    public bool Bells { get; set; }
    public double Twinkle { get; set; } = .45;
    public bool OverFullscreen { get; set; } = true;
    public bool ShakeTaskbar { get; set; }
    public int CabinIdleSeconds { get; set; }
    public List<string>? Songs { get; set; }

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearthfall", "settings.json");

    public static Preferences Load(string path)
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(this));
            File.Move(temporary, path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Puts the settings into effect, ignoring values the control panel could not have set.</summary>
    public void Apply()
    {
        if (!Enum.IsDefined(Weather)) Weather = Weather.Snow;
        Volume = Math.Clamp(Volume, 0, 1);

        Cfg.UseWindowPositions = TrackWindows;
        Cfg.SnowOnWindows = WindowSnow;
        Cfg.SnowOnTaskbar = TaskbarSnow;
        Cfg.TaskbarHoverDropSnow = ShakeTaskbar;
        Cfg.SnowballsEnabled = Snowballs;
        Cfg.TargetFlakes = Math.Clamp(Snowfall, 40, 950);
        Cfg.FlakeSizeScale = Math.Clamp(FlakeSize, .55, 1.65);
        Cfg.WindBias = Math.Clamp(Wind, -1, 1);
        Cfg.DriftDepth = Math.Clamp(Depth, 10, 48);

        Cfg.AutoClear = AutoPlow;
        Cfg.PlowStyle = Math.Clamp(PlowStyle, 0, 3);
        Cfg.PlowSpeedScale = Math.Clamp(PlowSpeed, .5, 2.2);
        Cfg.PlowLivePreview = PlowPreview;
        Cfg.SweepInterval = 60 * (Array.IndexOf(Panel.PlowMinutes, PlowMinutes) >= 0 ? PlowMinutes : 3);

        Cfg.SantaWithReindeer = Santa;
        Cfg.Jingle = Bells;
        Cfg.ReindeerInterval = 60 * (Array.IndexOf(Panel.ReindeerMinutes, ReindeerMinutes) >= 0 ? ReindeerMinutes : 5);
        Cfg.ChristmasTreesEnabled = Trees;
        Cfg.ChristmasTreePlacement = Math.Clamp(TreePlacement, 0, 2);
        Cfg.BuddiesEnabled = Buddies;
        if (BuddyCounts is { } counts && counts.Length == Cfg.BuddyCounts.Length && counts.All(n => n is >= 0 and <= SnowScene.MaxPerBuddy) && counts.Sum() <= SnowScene.MaxBuddies)
            counts.CopyTo(Cfg.BuddyCounts, 0);

        Cfg.GarlandsEnabled = Lights;
        Cfg.GarlandPreset = Math.Clamp(LightPalette, 0, 3);
        Cfg.GarlandTwinkle = Math.Clamp(Twinkle, 0, 1);

        Cfg.SaveBattery = LowPower;
        Cfg.ShowOverFullscreen = OverFullscreen;
        Cfg.ScreensaverIdleSeconds = Array.IndexOf(Panel.IdleSeconds, CabinIdleSeconds) >= 0 ? CabinIdleSeconds : 0;
    }

    /// <summary>The settings in effect.</summary>
    public static Preferences Current(SnowScene scene, Jukebox music) => new()
    {
        Weather = scene.Weather,
        Frost = scene.Frost.IsEnabled,
        Volume = music.Volume,
        Songs = [.. music.Added],

        TrackWindows = Cfg.UseWindowPositions,
        WindowSnow = Cfg.SnowOnWindows,
        TaskbarSnow = Cfg.SnowOnTaskbar,
        ShakeTaskbar = Cfg.TaskbarHoverDropSnow,
        Snowballs = Cfg.SnowballsEnabled,
        Snowfall = Cfg.TargetFlakes,
        FlakeSize = Cfg.FlakeSizeScale,
        Wind = Cfg.WindBias,
        Depth = (int)Math.Round(Cfg.DriftDepth),

        AutoPlow = Cfg.AutoClear,
        PlowStyle = Cfg.PlowStyle,
        PlowSpeed = Cfg.PlowSpeedScale,
        PlowPreview = Cfg.PlowLivePreview,
        PlowMinutes = (int)Math.Round(Cfg.SweepInterval / 60),

        Santa = Cfg.SantaWithReindeer,
        Bells = Cfg.Jingle,
        ReindeerMinutes = (int)Math.Round(Cfg.ReindeerInterval / 60),
        Trees = Cfg.ChristmasTreesEnabled,
        TreePlacement = Cfg.ChristmasTreePlacement,
        Buddies = Cfg.BuddiesEnabled,
        BuddyCounts = [.. Cfg.BuddyCounts],

        Lights = Cfg.GarlandsEnabled,
        LightPalette = Cfg.GarlandPreset,
        Twinkle = Cfg.GarlandTwinkle,

        LowPower = Cfg.SaveBattery,
        OverFullscreen = Cfg.ShowOverFullscreen,
        CabinIdleSeconds = Cfg.ScreensaverIdleSeconds,
    };
}
