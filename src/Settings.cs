using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodeRain;

enum ViewMove { Still, Drift, Circle, SideToSide, UpDown, FigureEight, Spin, Sway, Zoom }
enum CubeMove { Still, Bounce, Circle, FigureEight, SideToSide, UpDown, Wander }

/// One adjustable number: drives both the slider in the settings window and the limits applied when loading.
/// Low to High is the part that looks good, which random picks from.
sealed record Slider(string Id, string Label, string Unit, double Min, double Max, double Step, double Low, double High, Func<Settings, double> Get, Action<Settings, double> Set);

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

    // waves in the rain
    public double WaveStrength { get; set; } = 100;
    public double WaveClose { get; set; } = 70;
    public double WaveSpeed { get; set; } = 100;
    public double RippleStrength { get; set; } = 100;
    public double RippleEvery { get; set; } = 20;

    // cubes
    public double CubeCount { get; set; } = 3;
    public double CubeSize { get; set; } = 100;
    // each cube's own share of that size
    public double Cube1Size { get; set; } = 100;
    public double Cube2Size { get; set; } = 100;
    public double Cube3Size { get; set; } = 100;
    public double Cube4Size { get; set; } = 100;
    public double Cube5Size { get; set; } = 100;
    public double Cube6Size { get; set; } = 100;
    public CubeShape Cube1Shape { get; set; }
    public CubeShape Cube2Shape { get; set; }
    public CubeShape Cube3Shape { get; set; }
    public CubeShape Cube4Shape { get; set; }
    public CubeShape Cube5Shape { get; set; }
    public CubeShape Cube6Shape { get; set; }
    public double CubeSpin { get; set; } = 100;
    public CubeMove CubeMove { get; set; } = CubeMove.Still;
    public double CubeSpeed { get; set; } = 100;
    public double CubeRange { get; set; } = 80;
    public double BuildTime { get; set; } = 10;
    public bool CubesCollide { get; set; } = true;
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
    public bool AutoUpdate { get; set; } = true;

    // settings that keep picking a new value by themselves
    public HashSet<string> Randomised { get; set; } = new();
    public double RandomEvery { get; set; } = 30;

    /// The size cube number `slot` is drawn at, where 1 is normal.
    public float SizeOf(int slot)
    {
        double own = slot switch { 0 => Cube1Size, 1 => Cube2Size, 2 => Cube3Size, 3 => Cube4Size, 4 => Cube5Size, _ => Cube6Size };
        return (float)Math.Clamp(CubeSize * own / 10000, 0.15, 2.5);
    }

    public CubeShape ShapeOf(int slot) => slot switch { 0 => Cube1Shape, 1 => Cube2Shape, 2 => Cube3Shape, 3 => Cube4Shape, 4 => Cube5Shape, _ => Cube6Shape };

    public void SetShape(int slot, CubeShape shape)
    {
        switch (slot)
        {
            case 0: Cube1Shape = shape; break;
            case 1: Cube2Shape = shape; break;
            case 2: Cube3Shape = shape; break;
            case 3: Cube4Shape = shape; break;
            case 4: Cube5Shape = shape; break;
            default: Cube6Shape = shape; break;
        }
    }

    /// Cubes that bounce off each other need space, so a crowd gets more room to move in and shrinks if the screen still cannot hold it.
    public (float Scale, float Range) Fit(float aspect)
    {
        float range = (float)CubeRange / 100, load = 0;
        int count = (int)CubeCount;
        if (count < 2 || !CubesCollide) return (1, range);
        for (int i = 0; i < count; i++) load += MathF.Pow(SizeOf(i), 3);
        load = MathF.Cbrt(load / (8 * Math.Clamp(aspect, 0.4f, 2)));
        return (1 / Math.Max(1, load), Math.Max(range, Math.Min(1, load)));
    }

    public static readonly Slider[] RainSliders =
    {
        new("RainAngle", "Exact direction", "°", 0, 359, 1, 0, 359, s => s.RainAngle, (s, v) => s.RainAngle = v),
        new("RainTurn", "Keep turning direction", "°/s", -45, 45, 1, -15, 15, s => s.RainTurn, (s, v) => s.RainTurn = v),
        new("RainSpeed", "Speed", "%", 0, 500, 5, 30, 350, s => s.RainSpeed, (s, v) => s.RainSpeed = v),
        new("RainAmount", "Amount", "%", 5, 250, 5, 40, 200, s => s.RainAmount, (s, v) => s.RainAmount = v),
        new("RainLength", "Trail length", "%", 30, 200, 5, 50, 200, s => s.RainLength, (s, v) => s.RainLength = v),
        new("TextSize", "Letter size", "%", 50, 300, 5, 60, 180, s => s.TextSize, (s, v) => s.TextSize = v),
        new("RainBright", "Brightness", "%", 10, 300, 5, 60, 180, s => s.RainBright, (s, v) => s.RainBright = v),
    };
    public static readonly Slider[] WaveSliders =
    {
        new("WaveStrength", "Wave strength", "%", 0, 200, 5, 30, 180, s => s.WaveStrength, (s, v) => s.WaveStrength = v),
        new("WaveClose", "How close waves come", "%", 0, 100, 5, 20, 90, s => s.WaveClose, (s, v) => s.WaveClose = v),
        new("WaveSpeed", "Wave speed", "%", 0, 500, 10, 40, 250, s => s.WaveSpeed, (s, v) => s.WaveSpeed = v),
        new("RippleStrength", "Ripple strength", "%", 0, 200, 5, 40, 180, s => s.RippleStrength, (s, v) => s.RippleStrength = v),
        new("RippleEvery", "New ripple every (0 = never)", " s", 0, 120, 1, 4, 40, s => s.RippleEvery, (s, v) => s.RippleEvery = v),
    };
    public static readonly Slider[] CubeSliders =
    {
        new("CubeCount", "Number of cubes", "", 0, Scene.MaxCubes, 1, 1, 6, s => s.CubeCount, (s, v) => s.CubeCount = v),
        new("CubeSize", "Size of all cubes", "%", 30, 200, 5, 50, 140, s => s.CubeSize, (s, v) => s.CubeSize = v),
        new("Cube1Size", "Size of cube 1", "%", 30, 200, 5, 40, 180, s => s.Cube1Size, (s, v) => s.Cube1Size = v),
        new("Cube2Size", "Size of cube 2", "%", 30, 200, 5, 40, 180, s => s.Cube2Size, (s, v) => s.Cube2Size = v),
        new("Cube3Size", "Size of cube 3", "%", 30, 200, 5, 40, 180, s => s.Cube3Size, (s, v) => s.Cube3Size = v),
        new("Cube4Size", "Size of cube 4", "%", 30, 200, 5, 40, 180, s => s.Cube4Size, (s, v) => s.Cube4Size = v),
        new("Cube5Size", "Size of cube 5", "%", 30, 200, 5, 40, 180, s => s.Cube5Size, (s, v) => s.Cube5Size = v),
        new("Cube6Size", "Size of cube 6", "%", 30, 200, 5, 40, 180, s => s.Cube6Size, (s, v) => s.Cube6Size = v),
        new("CubeSpin", "Spin speed", "%", 0, 800, 10, 30, 400, s => s.CubeSpin, (s, v) => s.CubeSpin = v),
        new("CubeSpeed", "Movement speed", "%", 0, 800, 10, 30, 400, s => s.CubeSpeed, (s, v) => s.CubeSpeed = v),
        new("CubeRange", "How far they travel", "%", 0, 100, 5, 30, 100, s => s.CubeRange, (s, v) => s.CubeRange = v),
        new("BuildTime", "Time to build", " s", 1, 30, 1, 2, 12, s => s.BuildTime, (s, v) => s.BuildTime = v),
    };
    public static readonly Slider[] BlastSliders =
    {
        new("ExplodeAfter", "Time until it explodes", " s", 3, 300, 1, 8, 60, s => s.ExplodeAfter, (s, v) => s.ExplodeAfter = v),
        new("ExplodePower", "Explosion power", "%", 10, 500, 10, 50, 400, s => s.ExplodePower, (s, v) => s.ExplodePower = v),
        new("FloatTime", "Time pieces float", " s", 3, 120, 1, 6, 40, s => s.FloatTime, (s, v) => s.FloatTime = v),
    };
    public static readonly Slider[] ViewSliders =
    {
        new("ViewSpeed", "Movement speed", "%", 0, 800, 10, 20, 250, s => s.ViewSpeed, (s, v) => s.ViewSpeed = v),
        new("ViewAmount", "Movement size", "%", 0, 100, 1, 5, 60, s => s.ViewAmount, (s, v) => s.ViewAmount = v),
    };
    public static readonly Slider[] ColourSliders =
    {
        new("ColourCycle", "Colour changing speed", "°/s", 0, 180, 1, 0, 60, s => s.ColourCycle, (s, v) => s.ColourCycle = v),
        new("Brightness", "Brightness", "%", 10, 300, 5, 80, 150, s => s.Brightness, (s, v) => s.Brightness = v),
        new("Glow", "Glow", "%", 0, 400, 5, 50, 250, s => s.Glow, (s, v) => s.Glow = v),
        new("Vignette", "Dark edges", "%", 0, 200, 5, 0, 200, s => s.Vignette, (s, v) => s.Vignette = v),
    };
    public static readonly Slider[] GeneralSliders =
    {
        new("Speed", "Speed of everything", "%", 10, 400, 5, 50, 200, s => s.Speed, (s, v) => s.Speed = v),
    };

    public static readonly Slider[] RandomSliders =
    {
        new("RandomEvery", "New values every", " s", 5, 600, 5, 5, 600, s => s.RandomEvery, (s, v) => s.RandomEvery = v),
    };
    public static readonly Slider[] LookSliders = new[] { RainSliders, WaveSliders, CubeSliders, BlastSliders, ViewSliders, ColourSliders, GeneralSliders }.SelectMany(g => g).ToArray();

    public static readonly (string Name, Func<Settings> Make)[] Presets =
    {
        ("Original", () => new Settings()),
        ("Calm", () => new Settings { RainSpeed = 35, RainAmount = 60, CubeCount = 1, CubeSpin = 50, ExplodeAfter = 90, ExplodePower = 50, Scheme = "Ice blue", ViewAmount = 40, WaveStrength = 50, WaveClose = 30 }),
        ("Storm", () => new Settings { RainAngle = 25, RainSpeed = 300, RainAmount = 180, CubeMove = CubeMove.Bounce, CubeSpeed = 300, CubeSpin = 300, BuildTime = 4, ExplodeAfter = 10, ExplodePower = 250, FloatTime = 12, Glow = 150 }),
        ("Classic green", () => new Settings { Scheme = "Matrix green", CubeCount = 0, RainAmount = 160, Background = 0x000000 }),
        ("Ocean", () => new Settings { Scheme = "Ice blue", CubeCount = 0, RainSpeed = 50, RainAmount = 160, WaveStrength = 160, WaveClose = 80, RippleEvery = 6 }),
        ("Bouncing cubes", () => new Settings { CubeCount = 5, CubeSize = 60, CubeMove = CubeMove.Bounce, CubeSpeed = 250, CubeRange = 100, Explode = false, RainBright = 60 }),
        ("Shapes", () => new Settings { CubeCount = 6, CubeMove = CubeMove.Wander, ExplodeAfter = 60, Cube2Shape = CubeShape.Oblong, Cube3Shape = CubeShape.Cone, Cube4Shape = CubeShape.Hexagon, Cube5Shape = CubeShape.Cylinder, Cube6Shape = CubeShape.Pyramid }),
        ("Merry-go-round", () => new Settings { ViewMove = ViewMove.Circle, ViewAmount = 50, CubeCount = 4, CubeSize = 70, CubeMove = CubeMove.Circle, ExplodeAfter = 60, Scheme = "Neon" }),
        ("Hyperspace", () => new Settings { RainAngle = 90, RainSpeed = 400, RainLength = 200, RainBothWays = true, ViewMove = ViewMove.Spin, ColourCycle = 20 }),
        ("Party", () => new Settings { ColourCycle = 90, CubeCount = 6, CubeSize = 70, CubeMove = CubeMove.Wander, CubeSpeed = 250, BuildTime = 4, ExplodeAfter = 9, FloatTime = 12, ExplodePower = 200, RainTurn = 10, Glow = 180 }),
        ("Everything random", () => new Settings { Randomised = Everything() }),
    };

    /// What every display uses, plus the displays that have settings of their own.
    sealed record State(Settings All, Dictionary<string, Settings> Displays);

    static readonly object gate = new();
    static volatile State state = new(new Settings(), new());
    /// What is on screen: the state above with the random values filled in.
    static volatile Dictionary<string, Settings> shown = new() { [""] = state.All };
    static readonly Dictionary<string, double> due = new();
    static int bursts;
    /// Settings in use on one display; an empty key means the ones shared by all displays.
    public static Settings For(string display) { var now = shown; return now.GetValueOrDefault(display) ?? now[""]; }
    static Settings Chosen(string display) => state.Displays.GetValueOrDefault(display) ?? state.All;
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
        copy.Randomised = new(Randomised);
        return copy;
    }

    /// Changes one display, giving it settings of its own. An empty key changes that one thing on every display.
    public static void Change(string display, Action<Settings> edit)
    {
        Settings Edited(Settings s) { var next = s.Clone(); edit(next); return next; }
        lock (gate)
            Set(display == ""
                ? new State(Edited(state.All), state.Displays.ToDictionary(d => d.Key, d => Edited(d.Value)))
                : state with { Displays = new(state.Displays) { [display] = Edited(Chosen(display)) } });
    }

    public static void Replace(string display, Settings next)
    {
        lock (gate) Set(display == "" ? new State(next, new()) : state with { Displays = new(state.Displays) { [display] = next } });
    }

    static void Set(State next, params string[] pickAgain)
    {
        var before = shown;
        var after = new Dictionary<string, Settings>();
        foreach (var (key, chosen) in next.Displays.Prepend(new("", next.All)))
        {
            var look = after[key] = chosen.Randomised.Count == 0 ? chosen : chosen.Clone();
            var old = before.GetValueOrDefault(key);
            foreach (var c in Chance.All.Where(c => chosen.Randomised.Contains(c.Id)))
                if (old == null || !old.Randomised.Contains(c.Id) || pickAgain.Contains(key)) c.Pick(look, Random.Shared);
                else c.Copy(old, look);
        }
        shown = after;
        state = next;
    }

    /// Gives the random settings new values when their time is up. Called regularly with a clock in seconds.
    public static void Tick(double now)
    {
        lock (gate)
        {
            var late = new List<string>();
            foreach (var (key, s) in shown)
            {
                if (s.Randomised.Count == 0) { due.Remove(key); continue; }
                double next = now + s.RandomEvery;
                if (due.TryGetValue(key, out double when) && now >= when) late.Add(key);
                else next = Math.Min(next, due.GetValueOrDefault(key, next));
                due[key] = next;
            }
            if (late.Count > 0) Set(state, late.ToArray());
        }
    }

    /// Every setting that can be random. Own colours only count with their own colour set, so they stay out.
    public static HashSet<string> Everything() => Chance.All.Select(c => c.Id).Where(id => id != "Custom").ToHashSet();

    /// One throw of the dice for the whole look.
    public static Settings Surprise()
    {
        var s = new Settings();
        foreach (var c in Chance.All) if (c.Id != "Custom") c.Pick(s, Random.Shared);
        return s;
    }

    /// Drops a display's own settings so it follows the shared ones again.
    public static void Forget(string display)
    {
        lock (gate) Set(state with { Displays = state.Displays.Where(d => d.Key != display).ToDictionary(d => d.Key, d => d.Value) });
    }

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
            lock (gate) Set(new State(all, displays));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { }
    }

    void Tidy()
    {
        foreach (var x in LookSliders.Concat(RandomSliders))
            x.Set(this, Math.Clamp(x.Get(this), x.Min, x.Max));
        if (Custom is not { Length: 7 }) Custom = new Settings().Custom;
        if (Scheme != CodeRain.Scheme.Custom && CodeRain.Scheme.All.All(k => k.Name != Scheme)) Scheme = CodeRain.Scheme.Original;
        Randomised ??= new();
        Randomised.IntersectWith(Chance.All.Select(c => c.Id));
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
