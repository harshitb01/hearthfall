using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Hearthfall.Windows;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\Hearthfall", out var first);
        if (!first)
        {
            MessageBox.Show("Hearthfall is already running in the notification area.", "Hearthfall");
            return;
        }

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var options = Preferences.Load();
        var scene = new Scene(options);
        var overlay = new Overlay(scene);
        using var music = new Music(options.Volume);
        var controls = new Controls(scene, overlay, music, app.Shutdown);
        overlay.IsOverControls = screenPoint => controls.IsVisible && Contains(controls, screenPoint);
        using var icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!);
        using var menu = new Forms.ContextMenuStrip();
        using var tray = new Forms.NotifyIcon
        {
            Icon = icon ?? Drawing.SystemIcons.Application,
            Text = "Hearthfall",
            ContextMenuStrip = menu,
            Visible = true
        };
        var open = menu.Items.Add("Open Hearthfall", null, (_, _) => ShowControls());
        menu.Items.Add("Pause effects", null, (sender, _) =>
        {
            overlay.Paused = !overlay.Paused;
            ((Forms.ToolStripItem)sender!).Text = overlay.Paused ? "Resume effects" : "Pause effects";
            overlay.RefreshWindows();
        });
        menu.Items.Add("Santa flyby", null, (_, _) => scene.FlySanta());
        menu.Items.Add("Clear snow", null, (_, _) => scene.Clear());
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Exit Hearthfall", null, (_, _) => app.Shutdown());
        menu.Opening += (_, _) => menu.Items[1].Text = overlay.Paused ? "Resume effects" : "Pause effects";
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowControls(); };
        open.Font = new Drawing.Font(open.Font, Drawing.FontStyle.Bold);
        app.Exit += (_, _) =>
        {
            tray.Visible = false;
            Preferences.Save(options);
        };

        overlay.Show();
        ShowControls();
        app.Run();

        void ShowControls()
        {
            if (!controls.IsVisible) controls.Show();
            if (controls.WindowState == WindowState.Minimized) controls.WindowState = WindowState.Normal;
            controls.Activate();
        }
    }

    private static bool Contains(Window window, Drawing.Point screen)
    {
        if (window.WindowState == WindowState.Minimized) return false;
        var start = window.PointToScreen(new Point(0, 0));
        var end = window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight));
        return screen.X >= start.X && screen.X < end.X && screen.Y >= start.Y && screen.Y < end.Y;
    }
}

internal static class Preferences
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Hearthfall");
    private static string FilePath => Path.Combine(DirectoryPath, "settings.json");

    public static Options Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Options>(File.ReadAllText(FilePath)) ?? new();
            settings.Weather = Enum.IsDefined(settings.Weather) ? settings.Weather : Weather.Snow;
            settings.Snowfall = Math.Clamp(settings.Snowfall, 40, 950);
            settings.Depth = Math.Clamp(settings.Depth, 10, 48);
            settings.LightPalette = Math.Clamp(settings.LightPalette, 0, 3);
            settings.Wind = Math.Clamp(settings.Wind, -1, 1);
            settings.Volume = Math.Clamp(settings.Volume, 0, 1);
            return settings;
        }
        catch (IOException) { return new(); }
        catch (UnauthorizedAccessException) { return new(); }
        catch (JsonException) { return new(); }
    }

    public static void Save(Options options)
    {
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            var temporary = FilePath + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(options));
            File.Move(temporary, FilePath, true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal sealed class Music : IDisposable
{
    private readonly MediaPlayer player = new();
    private readonly List<string> tracks = [];
    private int current;
    public bool Playing { get; private set; }
    public int CurrentIndex => current;
    public string Status { get; private set; } = "Paused";
    public IReadOnlyList<string> Tracks => tracks.Select(Path.GetFileNameWithoutExtension).OfType<string>().ToArray();
    public event Action? Changed;

    public Music(double volume)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "Music");
        if (Directory.Exists(directory))
            tracks.AddRange(Directory.EnumerateFiles(directory, "*.mp3").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase));
        player.Volume = volume;
        player.MediaEnded += (_, _) => Start((current + 1) % Math.Max(tracks.Count, 1));
        player.MediaFailed += (_, _) =>
        {
            Playing = false;
            Status = "This track could not be played";
            Changed?.Invoke();
        };
    }

    public void Start(int index)
    {
        if (index < 0 || index >= tracks.Count) return;
        current = index;
        player.Open(new Uri(tracks[current], UriKind.Absolute));
        player.Play();
        Playing = true;
        Status = "Playing";
        Changed?.Invoke();
    }

    public void Toggle(int index)
    {
        if (Playing)
        {
            player.Pause();
            Playing = false;
            Status = "Paused";
            Changed?.Invoke();
        }
        else if (player.Source != null && current == index)
        {
            player.Play();
            Playing = true;
            Status = "Playing";
            Changed?.Invoke();
        }
        else Start(index);
    }

    public void Volume(double volume) => player.Volume = volume;

    public int Add(IEnumerable<string> paths)
    {
        var initial = tracks.Count;
        foreach (var path in paths)
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                tracks.Contains(path, StringComparer.OrdinalIgnoreCase)) continue;
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(path)!);
                if (drive.DriveType != DriveType.Network && File.Exists(path)) tracks.Add(path);
            }
            catch (ArgumentException) { }
            catch (IOException) { }
        }
        return tracks.Count - initial;
    }

    public void Dispose() => player.Close();
}

internal sealed class Controls : Window
{
    private static readonly Brush Text = WinterCanvas.Solid(0xFFF1F4FF);
    private static readonly Brush Subtle = WinterCanvas.Solid(0xFFBFCBE2);
    private static readonly Brush Accent = WinterCanvas.Solid(0xFFF2D598);
    private readonly StackPanel root = new() { Margin = new Thickness(24, 20, 24, 19) };
    private readonly Scene scene;
    private readonly Options options;
    private readonly TextBlock stats;
    private bool ending;

    public Controls(Scene scene, Overlay overlay, Music music, Action quit)
    {
        this.scene = scene;
        options = scene.Options;
        Title = "Hearthfall";
        Width = 455;
        Height = 710;
        MinHeight = 420;
        MinWidth = 415;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = WinterCanvas.Solid(0xFF152136);
        Topmost = true;
        Content = new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Closing += (_, e) =>
        {
            if (ending || Application.Current?.Dispatcher.HasShutdownStarted == true) return;
            e.Cancel = true;
            Hide();
            Preferences.Save(options);
        };
        Application.Current!.Dispatcher.ShutdownStarted += (_, _) => ending = true;
        SourceInitialized += (_, _) =>
        {
            var scale = VisualTreeHelper.GetDpi(this).DpiScaleY;
            Height = Math.Min(710, Math.Max(420, Desktop.WorkArea.Height / scale - 34));
        };

        root.Children.Add(new TextBlock
        {
            Text = "Hearthfall", Foreground = Text, FontSize = 30, FontWeight = FontWeights.SemiBold,
            FontFamily = new FontFamily("Segoe UI Variable Display"), Margin = new Thickness(0, 0, 0, 5)
        });
        stats = Label("", Subtle);
        root.Children.Add(stats);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(.5) };
        timer.Tick += (_, _) => RefreshStats();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { RefreshStats(); timer.Start(); }
            else timer.Stop();
        };

        Section("Weather and snow");
        Choice("Weather", ["Snow", "Rain", "Leaves", "Fireflies", "Clear skies"], (int)options.Weather,
            index => options.Weather = (Weather)index);
        Range("Snowfall", 40, 950, options.Snowfall, value => options.Snowfall = (int)value);
        Range("Drift depth", 10, 48, options.Depth, value => { options.Depth = (int)value; scene.ClampDrifts(); });
        Range("Wind", -1, 1, options.Wind, value => options.Wind = (float)value, 0.05);
        Toggle("Track window edges for snow", options.TrackWindows, value =>
        {
            options.TrackWindows = value;
            overlay.RefreshWindows();
        });
        Toggle("Frost you can brush away", options.Frost, value => { options.Frost = value; scene.ResetFrost(); });
        Toggle("Automatic snowplow", options.AutoPlow, value => options.AutoPlow = value);
        Toggle("Battery saver", options.LowPower, value => options.LowPower = value);

        Section("Christmas effects");
        Toggle("Desktop string lights", options.Lights, value => options.Lights = value);
        Choice("Light colors", ["Classic", "Warm", "Ice", "Candy"], options.LightPalette, value => options.LightPalette = value);
        Toggle("Cartoon buddies", options.Buddies, value => options.Buddies = value);
        Toggle("Christmas trees", options.Trees, value => options.Trees = value);
        Buttons(("Santa flyby", scene.FlySanta), ("Build snowman", scene.BuildSnowman),
            ("Plow snow", scene.Plow), ("Shake windows", scene.ShakeWindows));

        Section("Local music");
        var tracks = new ComboBox { ItemsSource = music.Tracks, SelectedIndex = music.Tracks.Count > 0 ? 0 : -1,
            MinHeight = 29, Margin = new Thickness(0, 0, 0, 6) };
        Automation(tracks, "Music track");
        root.Children.Add(tracks);
        var note = Label(music.Status, Subtle);
        root.Children.Add(note);
        music.Changed += () =>
        {
            note.Text = music.Status;
            if (music.Playing) tracks.SelectedIndex = music.CurrentIndex;
        };
        Buttons(("Play / pause", () => music.Toggle(tracks.SelectedIndex)), ("Next", () =>
        {
            var count = music.Tracks.Count;
            if (count == 0) return;
            tracks.SelectedIndex = (tracks.SelectedIndex + 1) % count;
            music.Start(tracks.SelectedIndex);
        }), ("Import music…", () =>
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                CheckFileExists = true, Multiselect = true,
                Filter = "Audio files|*.mp3;*.wav;*.wma;*.m4a"
            };
            if (dialog.ShowDialog(this) != true) return;
            if (music.Add(dialog.FileNames) == 0) return;
            tracks.ItemsSource = music.Tracks;
            tracks.SelectedIndex = music.Tracks.Count - 1;
        }));
        Range("Volume", 0, 1, options.Volume, value => { options.Volume = value; music.Volume(value); }, .05);

        Section("Desktop controls");
        var help = Label("Sweep through settled snow to make a snowball. Drag balls to stack or throw them. Double-click to clear a prop. Click a gift to open it.", Subtle);
        help.TextWrapping = TextWrapping.Wrap;
        root.Children.Add(help);
        Buttons(("Pause / resume", () => { overlay.Paused = !overlay.Paused; overlay.RefreshWindows(); }),
            ("Clear snow", scene.Clear), ("Exit", () => { ending = true; quit(); }));
    }

    private void RefreshStats() => stats.Text =
        $"{scene.FlakesLanded:N0} flakes landed    ·    {scene.SnowmenBuilt:N0} snowmen";

    private void Section(string title)
    {
        var label = Label(title, Accent);
        label.FontWeight = FontWeights.SemiBold;
        label.Margin = new Thickness(0, 19, 0, 7);
        root.Children.Add(label);
    }

    private static TextBlock Label(string title, Brush color) => new()
    {
        Text = title, Foreground = color, FontSize = 13, Margin = new Thickness(0, 3, 0, 4)
    };

    private static void Automation(DependencyObject control, string name) =>
        System.Windows.Automation.AutomationProperties.SetName(control, name);

    private void Choice(string label, string[] values, int selected, Action<int> action)
    {
        var box = new ComboBox { ItemsSource = values, SelectedIndex = selected, MinHeight = 27, Width = 150 };
        Automation(box, label);
        box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) action(box.SelectedIndex); };
        Row(label, box);
    }

    private void Range(string label, double min, double max, double initial, Action<double> action, double step = 1)
    {
        var slider = new Slider { Minimum = min, Maximum = max, Value = initial, SmallChange = step,
            TickFrequency = step, Width = 150, VerticalAlignment = VerticalAlignment.Center };
        Automation(slider, label);
        slider.ValueChanged += (_, _) => action(slider.Value);
        Row(label, slider);
    }

    private void Row(string label, FrameworkElement input)
    {
        var row = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 2, 0, 3) };
        row.Children.Add(Label(label, Text));
        DockPanel.SetDock(input, Dock.Right);
        row.Children.Add(input);
        root.Children.Add(row);
    }

    private void Toggle(string label, bool initial, Action<bool> action)
    {
        var toggle = new CheckBox { Content = label, IsChecked = initial, Foreground = Text,
            Margin = new Thickness(0, 4, 0, 4), FontSize = 13 };
        toggle.Checked += (_, _) => action(true);
        toggle.Unchecked += (_, _) => action(false);
        root.Children.Add(toggle);
    }

    private void Buttons(params (string Label, Action Run)[] definitions)
    {
        var row = new WrapPanel { Margin = new Thickness(0, 5, 0, 2) };
        foreach (var (label, run) in definitions)
        {
            var button = new Button { Content = label, Padding = new Thickness(11, 4, 11, 4),
                Margin = new Thickness(0, 0, 7, 4), MinHeight = 28 };
            button.Click += (_, _) => run();
            row.Children.Add(button);
        }
        root.Children.Add(row);
    }
}
