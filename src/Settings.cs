using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodeRain;

enum ViewMove { Still, Drift, Circle, SideToSide, UpDown, FigureEight, Spin, Sway, Zoom }
enum CubeMove { Still, Bounce, Circle, FigureEight, SideToSide, UpDown, Wander }

/// One adjustable number: drives both the slider in the settings window and the limits applied when loading.
sealed record Slider(string Label, string Unit, double Min, double Max, double Step, Func<Settings, double> Get, Action<Settings, double> Set);

/// Everything the user can change. Treated as read-only once it is in use; edits go through Change.
sealed class Settings
{
    // rain
    public bool Rain { get; set; } = true;
    public double RainAngle { get; set; } // 0 down, 90 right, 180 up, 270 left
    public double RainTurn { get; set; }
    public bool RainBothWays { get; set; }
    public bool TiltLetters { get; set; }
    public double RainSpeed { get; set; } = 100;
    public double RainAmount { get; set; } = 100;
    public double RainLength { get; set; } = 100;
    public double RainBright { get; set; } = 100;
    public double TextSize { get; set; } = 100;

    // cubes
    public double CubeCount { get; set; } = 3;
    public double CubeSize { get; set; } = 100;
    public double CubeSpin { get; set; } = 100;
    public CubeMove CubeMove { get; set; } = CubeMove.Still;
    public double CubeSpeed { get; set; } = 100;
    public double CubeRange { get; set; } = 80;
    public double BuildTime { get; set; } = 10;
    public bool Explode { get; set; } = true;
    public double ExplodeAfter { get; set; } = 24;
    public double ExplodePower { get; set; } = 100;
    public double FloatTime { get; set; } = 38;

    // whole screen
    public ViewMove ViewMove { get; set; } = ViewMove.Drift;
    public double ViewSpeed { get; set; } = 100;
    public double ViewAmount { get; set; } = 25;

    // colours
    public string Scheme { get; set; } = CodeRain.Scheme.Original;
    public int[] Custom { get; set; } = (int[])CodeRain.Scheme.All[1].Themes[0].Clone();
    public int LeadColour { get; set; } = 0xE0FFED;
    public int Background { get; set; } = 0x0E131A;
    public double ColourCycle { get; set; }
    public double Brightness { get; set; } = 100;
    public double Glow { get; set; } = 100;
    public double Vignette { get; set; } = 100;

    // general
    public double Speed { get; set; } = 100;
    public int Fps { get; set; } = 30;
    public int Detail { get; set; } = 100;
    public bool SaveBattery { get; set; } = true;
    public bool PauseCovered { get; set; } = true;

    public static readonly Slider[] RainSliders =
    {
        new("Exact direction", "°", 0, 359, 1, s => s.RainAngle, (s, v) => s.RainAngle = v),
        new("Keep turning direction", "°/s", -45, 45, 1, s => s.RainTurn, (s, v) => s.RainTurn = v),
        new("Speed", "%", 0, 500, 5, s => s.RainSpeed, (s, v) => s.RainSpeed = v),
        new("Amount", "%", 5, 250, 5, s => s.RainAmount, (s, v) => s.RainAmount = v),
        new("Trail length", "%", 30, 200, 5, s => s.RainLength, (s, v) => s.RainLength = v),
        new("Letter size", "%", 50, 300, 5, s => s.TextSize, (s, v) => s.TextSize = v),
        new("Brightness", "%", 10, 300, 5, s => s.RainBright, (s, v) => s.RainBright = v),
    };
    public static readonly Slider[] CubeSliders =
    {
        new("Number of cubes", "", 0, Scene.MaxCubes, 1, s => s.CubeCount, (s, v) => s.CubeCount = v),
        new("Size", "%", 30, 200, 5, s => s.CubeSize, (s, v) => s.CubeSize = v),
        new("Spin speed", "%", 0, 800, 10, s => s.CubeSpin, (s, v) => s.CubeSpin = v),
        new("Movement speed", "%", 0, 800, 10, s => s.CubeSpeed, (s, v) => s.CubeSpeed = v),
        new("How far they travel", "%", 0, 100, 5, s => s.CubeRange, (s, v) => s.CubeRange = v),
        new("Time to build", " s", 1, 30, 1, s => s.BuildTime, (s, v) => s.BuildTime = v),
    };
    public static readonly Slider[] BlastSliders =
    {
        new("Time until it explodes", " s", 3, 300, 1, s => s.ExplodeAfter, (s, v) => s.ExplodeAfter = v),
        new("Explosion power", "%", 10, 500, 10, s => s.ExplodePower, (s, v) => s.ExplodePower = v),
        new("Time pieces float", " s", 3, 120, 1, s => s.FloatTime, (s, v) => s.FloatTime = v),
    };
    public static readonly Slider[] ViewSliders =
    {
        new("Movement speed", "%", 0, 800, 10, s => s.ViewSpeed, (s, v) => s.ViewSpeed = v),
        new("Movement size", "%", 0, 100, 1, s => s.ViewAmount, (s, v) => s.ViewAmount = v),
    };
    public static readonly Slider[] ColourSliders =
    {
        new("Colour changing speed", "°/s", 0, 180, 1, s => s.ColourCycle, (s, v) => s.ColourCycle = v),
        new("Brightness", "%", 10, 300, 5, s => s.Brightness, (s, v) => s.Brightness = v),
        new("Glow", "%", 0, 400, 5, s => s.Glow, (s, v) => s.Glow = v),
        new("Dark edges", "%", 0, 200, 5, s => s.Vignette, (s, v) => s.Vignette = v),
    };
    public static readonly Slider[] GeneralSliders =
    {
        new("Speed of everything", "%", 10, 400, 5, s => s.Speed, (s, v) => s.Speed = v),
    };

    public static readonly (string Name, Func<Settings> Make)[] Presets =
    {
        ("Original", () => new Settings()),
        ("Calm", () => new Settings { RainSpeed = 35, RainAmount = 60, CubeCount = 1, CubeSpin = 50, ExplodeAfter = 90, ExplodePower = 50, Scheme = "Ice blue", ViewAmount = 40 }),
        ("Storm", () => new Settings { RainAngle = 25, RainSpeed = 300, RainAmount = 180, CubeMove = CubeMove.Bounce, CubeSpeed = 300, CubeSpin = 300, BuildTime = 4, ExplodeAfter = 10, ExplodePower = 250, FloatTime = 12, Glow = 150 }),
        ("Classic green", () => new Settings { Scheme = "Matrix green", CubeCount = 0, RainAmount = 160, Background = 0x000000 }),
        ("Bouncing cubes", () => new Settings { CubeCount = 5, CubeSize = 60, CubeMove = CubeMove.Bounce, CubeSpeed = 250, CubeRange = 100, Explode = false, RainBright = 60 }),
        ("Merry-go-round", () => new Settings { ViewMove = ViewMove.Circle, ViewAmount = 50, CubeCount = 4, CubeSize = 70, CubeMove = CubeMove.Circle, ExplodeAfter = 60, Scheme = "Neon" }),
        ("Hyperspace", () => new Settings { RainAngle = 90, RainSpeed = 400, RainLength = 200, RainBothWays = true, ViewMove = ViewMove.Spin, ColourCycle = 20 }),
        ("Party", () => new Settings { ColourCycle = 90, CubeCount = 6, CubeSize = 70, CubeMove = CubeMove.Wander, CubeSpeed = 250, BuildTime = 4, ExplodeAfter = 9, FloatTime = 12, ExplodePower = 200, RainTurn = 10, Glow = 180 }),
    };

    /// What every display uses, plus the displays that have settings of their own.
    sealed record State(Settings All, Dictionary<string, Settings> Displays);

    static volatile State state = new(new Settings(), new());
    static int bursts;
    /// Settings for one display; an empty key means the ones shared by all displays.
    public static Settings For(string display) => state.Displays.GetValueOrDefault(display) ?? state.All;
    public static bool HasOwn(string display) => state.Displays.ContainsKey(display);
    /// Counts presses of "explode now"; scenes react when it moves.
    public static int Bursts => Volatile.Read(ref bursts);
    public static void Burst() => Interlocked.Increment(ref bursts);

    public static readonly string FilePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodeRain", "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter(null, false) } };

    public Settings Clone()
    {
        var copy = (Settings)MemberwiseClone();
        copy.Custom = (int[])Custom.Clone();
        return copy;
    }

    /// Changes one display, giving it settings of its own. An empty key changes that one thing on every display.
    public static void Change(string display, Action<Settings> edit)
    {
        Settings Edited(Settings s) { var next = s.Clone(); edit(next); return next; }
        var now = state;
        state = display == ""
            ? new State(Edited(now.All), now.Displays.ToDictionary(d => d.Key, d => Edited(d.Value)))
            : now with { Displays = new(now.Displays) { [display] = Edited(For(display)) } };
    }

    public static void Replace(string display, Settings next) =>
        state = display == "" ? new State(next, new()) : state with { Displays = new(state.Displays) { [display] = next } };

    /// Drops a display's own settings so it follows the shared ones again.
    public static void Forget(string display) =>
        state = state with { Displays = state.Displays.Where(d => d.Key != display).ToDictionary(d => d.Key, d => d.Value) };

    /// Missing or damaged files fall back to the defaults, out-of-range numbers are pulled back in.
    public static void Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return;
            var s = JsonSerializer.Deserialize<State>(File.ReadAllText(path), Json);
            if (s == null) return;
            var displays = (s.Displays ?? new()).Where(d => d.Value != null).ToDictionary(d => d.Key, d => d.Value);
            var all = s.All ?? new Settings();
            foreach (var one in displays.Values.Append(all)) one.Tidy();
            state = new State(all, displays);
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    void Tidy()
    {
        foreach (var x in new[] { RainSliders, CubeSliders, BlastSliders, ViewSliders, ColourSliders, GeneralSliders }.SelectMany(g => g))
            x.Set(this, Math.Clamp(x.Get(this), x.Min, x.Max));
        if (Custom is not { Length: 7 }) Custom = new Settings().Custom;
        if (Scheme != CodeRain.Scheme.Custom && CodeRain.Scheme.All.All(k => k.Name != Scheme)) Scheme = CodeRain.Scheme.Original;
        if (Fps is not (15 or 30 or 60)) Fps = 30;
        if (Detail is not (50 or 75 or 100)) Detail = 100;
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(state, Json));
            File.Move(FilePath + ".tmp", FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// Named colour sets. Order inside a theme: keyword, type, function, string, number, name, symbol.
sealed record Scheme(string Name, int[][] Themes)
{
    public const string Original = "Original mix", Custom = "My own colours";
    public const int ThemeCount = 5, Kinds = 7;
    public static readonly string[] KindNames = { "Keywords", "Types", "Functions", "Text", "Numbers", "Names", "Symbols" };

    public static readonly Scheme[] All =
    {
        new(Original, new[]
        {
            new[] { 0xFF4FA3, 0x3DE8FF, 0xFFE14D, 0xFF9D4D, 0xB48CFF, 0x7DFFB0, 0x5FB8A0 },
            new[] { 0x4D9DFF, 0x4DFFD2, 0xF6FF7A, 0xFF8A5C, 0xC8FF6B, 0x9ADCFF, 0x6C93C7 },
            new[] { 0x35FF6B, 0xB6FF3D, 0x3DFFE0, 0xFFD23D, 0xFF6BD6, 0x59E88A, 0x3FA868 },
            new[] { 0xB26BFF, 0xFF6BB5, 0x5CD6FF, 0x9CFF6B, 0xFFB03D, 0xD9B8FF, 0x8A78C9 },
            new[] { 0xFF7A3D, 0xFFD54D, 0xFF5C7A, 0x6BFFB8, 0x5CC8FF, 0xFFC79A, 0xC08A5A },
        }),
        One("Matrix green", 0x35FF6B, 0x7DFF9A, 0xB6FF8C, 0x1FE05A, 0x59FF59, 0x2BD964, 0x1E9E48),
        One("Ice blue", 0x4D9DFF, 0x7DE3FF, 0xC8F4FF, 0x5CC8FF, 0x9ADCFF, 0x6CB6FF, 0x4673A8),
        One("Fire", 0xFF4A1C, 0xFFB03D, 0xFFE14D, 0xFF7A3D, 0xFF2E4D, 0xFF9D4D, 0xA8502A),
        One("Neon", 0xFF2EC4, 0x2EF2FF, 0xB45CFF, 0xFF5CE1, 0x5C8CFF, 0x5CFFF0, 0x7A4DC9),
        One("Gold", 0xFFD23D, 0xFFE68C, 0xFFF3C4, 0xE8A82E, 0xFFC44D, 0xF2CF7A, 0x9C7A32),
        One("Purple", 0xB26BFF, 0xD9B8FF, 0xFF8CF2, 0x8C5CFF, 0xE07DFF, 0xC49AFF, 0x6E4FA8),
        One("White", 0xFFFFFF, 0xDDE6F0, 0xFFFFFF, 0xC4D0DC, 0xEEF3F8, 0xD0DAE4, 0x7E8A96),
    };

    static Scheme One(string name, params int[] theme) => new(name, new[] { theme });

    public static int[][] ThemesOf(Settings s) =>
        s.Scheme == Custom ? new[] { s.Custom } : (All.FirstOrDefault(k => k.Name == s.Scheme) ?? All[0]).Themes;
}
