using System;

namespace Hearthfall;

/// <summary>Live settings, with the same names, defaults and ranges as the Mac app.</summary>
internal static class Cfg
{
    public static int TargetFlakes = 310;             // 40…950
    public static double FlakeSizeScale = 1;          // .55…1.65
    public static double WindBias;                    // -1 (left) … 1 (right)
    public static double DriftDepth = 24;             // 10…48
    public static double WindowPileMax => Math.Max(8, DriftDepth * .68);
    public static double TaskbarPileMax => Math.Max(10, DriftDepth * .85);
    public static double GroundPileMax => DriftDepth;

    public const double ColW = 3;                     // width of one height-map column
    public const double Gravity = 900;
    public static double PollInterval => SaveBattery ? 1 / 15.0 : 1 / 30.0;
    public const int MaxClumps = 900;
    public const double TaskbarTopOffset = -1;        // sinks taskbar snow slightly into its top edge

    /// <summary>0 for the lightest snowfall, 1 for a blizzard.</summary>
    public static double IntensityFraction => Math.Clamp((TargetFlakes - 40) / 910.0, 0, 1);
    public static double FallSpeed => 1.15 + IntensityFraction * 1.95;
    public static double GustScale => .75 + IntensityFraction * 1.10;

    public const double InFrontFraction = .45;        // share of the smallest flakes that fall in front of windows
    public const double BallStartRadius = 3;
    public const double BallMaxRadius = 28;
    public const int MaxBalls = 20;                   // the oldest parked balls go first
    public const double TaskbarGain = 3;              // each landing counts this many times so snow builds up there

    public static bool UseWindowPositions = true;
    public static bool SnowOnWindows = true;
    public static bool SnowOnTaskbar = true;
    public static bool TaskbarHoverDropSnow;
    public static bool AutoClear = true;
    public static bool SnowballsEnabled = true;
    public static bool BuddiesEnabled = true;
    public static int[] BuddyCounts = [1, 1, 1, 1, 1, 1]; // puppy, penguin, reindeer, gingerbread, polar bear, elf; 0…3 each
    public static int PlowStyle = 1;                  // yellow, Christmas red, gingerbread, ice
    public static double PlowSpeedScale = 1;          // .5…2.2
    public static bool PlowLivePreview = true;
    public const double CleanupThreshold = .8;
    public const double SweepDuration = 7;
    public static double SweepInterval = 180;

    public static bool GarlandsEnabled = true;
    public static int GarlandPreset;                  // classic, warm, ice, candy
    public static double GarlandTwinkle = .45;        // 0 slow … 1 party

    public static bool ChristmasTreesEnabled = true;
    public static int ChristmasTreePlacement;         // taskbar, screen edge, both

    public static bool ShowOverFullscreen = true;
    public static bool SaveBattery;
    public static int ScreensaverIdleSeconds;         // 0 = only by hand

    public static double ReindeerInterval = 300;
    public static bool Jingle;
    public static bool SantaWithReindeer = true;
    public const double ReindeerFlightDuration = 9;

    public static int EffectiveTargetFlakes => SaveBattery ? Math.Min(TargetFlakes, 140) : TargetFlakes;
}

internal static class Stats
{
    public static int FlakesLanded { get; private set; }
    public static int SnowmenBuilt { get; private set; }
    public static int PlowTrips { get; private set; }
    public static void AddFlakeLanded() => FlakesLanded++;
    public static void AddSnowman() => SnowmenBuilt++;
    public static void AddPlowTrip() => PlowTrips++;
}
