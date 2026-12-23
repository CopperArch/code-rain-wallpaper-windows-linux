using System.Drawing;

namespace CodeRain;

/// The settings window. Runs on its own thread so the wallpaper keeps moving while it is being used.
sealed class SettingsWindow : Form
{
    static readonly object Gate = new();
    static SettingsWindow? open;
    static bool starting; // from the click until the window has closed again
    static readonly Color Back = Color.FromArgb(24, 27, 33), Side = Color.FromArgb(17, 19, 24), Raised = Color.FromArgb(44, 49, 59),
        Ink = Color.FromArgb(232, 236, 241), Dim = Color.FromArgb(160, 169, 181), Accent = Color.FromArgb(53, 200, 100);

    readonly List<Action> refresh = new();
    readonly List<(Button Tab, Panel Page)> pages = new();
    readonly System.Windows.Forms.Timer saver = new() { Interval = 400 }, clock = new() { Interval = 500 };
    readonly ToolTip tips = new();
    readonly FlowLayoutPanel tabs = new() { Dock = DockStyle.Left, Width = 170, BackColor = Side, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8, 12, 8, 8) };
    readonly Panel body = new() { Dock = DockStyle.Fill };
    readonly List<string> keys = new();
    string display = ""; // which display is being changed; empty for all
    bool filling;

    Settings Now => Settings.For(display);
    public static bool IsOpen { get { lock (Gate) return starting; } }

    public static void Open()
    {
        lock (Gate)
        {
            if (open is { IsHandleCreated: true, IsDisposed: false } w)
            {
                w.BeginInvoke(() => { if (w.WindowState == FormWindowState.Minimized) w.WindowState = FormWindowState.Normal; w.Activate(); });
                return;
            }
            if (starting) return;
            starting = true;
            var thread = new Thread(() =>
            {
                try
                {
                    using var form = new SettingsWindow();
                    lock (Gate) open = form;
                    form.Shown += (_, _) => form.Activate();
                    Application.Run(form);
                }
                finally { lock (Gate) { open = null; starting = false; } }
            }) { IsBackground = true, Name = "Settings" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }
    }

    public SettingsWindow()
    {
        SuspendLayout();
        Text = "Code Rain settings";
        Icon = Program.MakeIcon();
        Font = new Font("Segoe UI", 9.5f);
        BackColor = Back; ForeColor = Ink;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(800, 610);
        MinimumSize = new Size(700, 420);

        BuildRain(); BuildCubes(); BuildView(); BuildColours(); BuildRandom(); BuildGeneral();
        Controls.Add(body);
        Controls.Add(tabs);
        Controls.Add(BuildTop());
        Controls.Add(BuildBottom());
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ResumeLayout(true);

        saver.Tick += (_, _) => { saver.Stop(); Settings.Save(); };
        clock.Tick += (_, _) => Fill(); // random settings move by themselves
        clock.Start();
        FormClosed += (_, _) => { if (saver.Enabled) Settings.Save(); saver.Dispose(); clock.Dispose(); };
        ShowPage(0);
        Fill();
    }

    public int PageCount => pages.Count;

    public void ShowPage(int index)
    {
        for (int i = 0; i < pages.Count; i++)
        {
            pages[i].Page.Visible = i == index;
            pages[i].Tab.BackColor = i == index ? Raised : Side;
            pages[i].Tab.ForeColor = i == index ? Ink : Dim;
        }
    }

    void Fill()
    {
        filling = true;
        foreach (var f in refresh) f();
        filling = false;
    }

    void Change(Action<Settings> edit, bool everywhere = false)
    {
        if (filling) return;
        Settings.Change(everywhere ? "" : display, edit);
        saver.Stop(); saver.Start();
        Fill();
    }

    // ---- pages ----

    void BuildRain()
    {
        var p = Page("Background rain");
        Check(p, "Show the rain", "Rain", s => s.Rain, (s, v) => s.Rain = v);
        var arrows = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        foreach (var (text, angle) in new[] { ("↓ Down", 0), ("↑ Up", 180), ("← Left", 270), ("→ Right", 90), ("↘", 45), ("↙", 315), ("↗", 135), ("↖", 225) })
        {
            var b = MakeButton(text);
            b.AccessibleName = $"Direction {angle} degrees";
            b.Click += (_, _) => Change(s => { s.RainAngle = angle; s.RainTurn = 0; s.Randomised.ExceptWith(new[] { "RainAngle", "RainTurn" }); });
            refresh.Add(() => b.BackColor = Now.RainAngle == angle && Now.RainTurn == 0 ? Accent : Raised);
            refresh.Add(() => b.ForeColor = b.BackColor == Accent ? Color.Black : Ink);
            arrows.Controls.Add(b);
        }
        Row(p, "Direction", arrows);
        foreach (var s in Settings.RainSliders) Slide(p, s);
        foreach (var s in Settings.WaveSliders) Slide(p, s);
        Check(p, "Half the rain goes the other way", "RainBothWays", s => s.RainBothWays, (s, v) => s.RainBothWays = v);
        Check(p, "Tilt the letters to match the direction", "TiltLetters", s => s.TiltLetters, (s, v) => s.TiltLetters = v);
    }

    void BuildCubes()
    {
        var p = Page("Cubes");
        Choice(p, "How they move", "CubeMove", new[]
        {
            ("Stay in place", CubeMove.Still), ("Bounce around the screen", CubeMove.Bounce), ("Go round in a circle", CubeMove.Circle), ("Figure of eight", CubeMove.FigureEight),
            ("Side to side", CubeMove.SideToSide), ("Up and down", CubeMove.UpDown), ("Wander", CubeMove.Wander),
        }, s => s.CubeMove, (s, v) => s.CubeMove = v);
        foreach (var s in Settings.CubeSliders)
        {
            Slide(p, s);
            if (CubeOf(s.Id) is not int cube) continue;
            OnlyIfThere(p, cube);
            Choice(p, $"Shape of cube {cube + 1}", $"Cube{cube + 1}Shape", Enum.GetValues<CubeShape>().Select(k => (k.ToString(), k)).ToArray(), x => x.ShapeOf(cube), (x, v) => x.SetShape(cube, v));
            OnlyIfThere(p, cube);
        }
        Check(p, "Cubes and flying pieces bounce off each other", "CubesCollide", s => s.CubesCollide, (s, v) => s.CubesCollide = v);
        Check(p, "Cubes explode", "Explode", s => s.Explode, (s, v) => s.Explode = v);
        foreach (var s in Settings.BlastSliders) Slide(p, s);
    }

    void BuildView()
    {
        var p = Page("Whole screen");
        Choice(p, "Movement", "ViewMove", new[]
        {
            ("Keep still", ViewMove.Still), ("Gentle drift", ViewMove.Drift), ("Move in a circle", ViewMove.Circle), ("Side to side", ViewMove.SideToSide), ("Up and down", ViewMove.UpDown),
            ("Figure of eight", ViewMove.FigureEight), ("Spin right round", ViewMove.Spin), ("Rock like a boat", ViewMove.Sway), ("Zoom in and out", ViewMove.Zoom),
        }, s => s.ViewMove, (s, v) => s.ViewMove = v);
        foreach (var s in Settings.ViewSliders) Slide(p, s);
        Note(p, "This moves everything together: the rain and the cubes. Movement size has no effect on Spin right round.");
    }

    void BuildColours()
    {
        var p = Page("Colours");
        Choice(p, "Colour set", "Scheme", Scheme.All.Select(k => k.Name).Append(Scheme.Custom).Select(n => (n, n)).ToArray(), s => s.Scheme, (s, v) => s.Scheme = v);
        var swatches = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        for (int i = 0; i < Scheme.Kinds; i++)
        {
            int k = i;
            swatches.Controls.Add(Swatch(Scheme.KindNames[k], s => Scheme.ThemesOf(s)[0][k], (s, v) =>
            {
                // start from the colours on show, then swap this one
                if (s.Scheme != Scheme.Custom) s.Custom = (int[])Scheme.ThemesOf(s)[0].Clone();
                s.Custom[k] = v;
                s.Scheme = Scheme.Custom;
                s.Randomised.ExceptWith(new[] { "Scheme", "Custom" });
            }));
        }
        Row(p, "Pick your own", swatches);
        Dice(p, "your own colours", "Custom");
        var others = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        others.Controls.Add(Swatch("Background", s => s.Background, (s, v) => { s.Background = v; s.Randomised.Remove("Background"); }));
        others.Controls.Add(Swatch("Falling tip", s => s.LeadColour, (s, v) => { s.LeadColour = v; s.Randomised.Remove("LeadColour"); }));
        Row(p, "Other colours", others);
        Dice(p, "background and falling tip", "Background", "LeadColour");
        foreach (var s in Settings.ColourSliders) Slide(p, s);
    }

    void BuildRandom()
    {
        var p = Page("Random");
        Note(p, "Press the dice beside any setting and it keeps picking new values by itself. Press it again, or change the setting, to choose for yourself.");
        foreach (var s in Settings.RandomSliders) Slide(p, s, false);
        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 12, 0, 0) };
        void Button(string text, Action press) { var b = MakeButton(text); b.Click += (_, _) => press(); buttons.Controls.Add(b); }
        Button("Make everything random", () => Change(s => s.Randomised = Settings.Everything()));
        Button("Turn all random off", () => Change(s => s.Randomised.Clear()));
        Button("Surprise me once", () => Use(Settings.Surprise()));
        Wide(p, buttons);
        var count = new Label { ForeColor = Dim, AutoSize = true, Margin = new Padding(3, 12, 3, 3) };
        refresh.Add(() => count.Text = Now.Randomised.Count switch { 0 => "No settings are random now.", 1 => "1 setting is random now.", var n => $"{n} settings are random now." });
        Wide(p, count);
    }

    void BuildGeneral()
    {
        var p = Page("General");
        foreach (var s in Settings.GeneralSliders) Slide(p, s);
        Choice(p, "Smoothness", "", new[] { ("Smoothest (60 frames a second)", 60), ("Balanced (30)", 30), ("Lightest on the PC (15)", 15) }, s => s.Fps, (s, v) => s.Fps = v, true);
        Choice(p, "Sharpness", "", new[] { ("Full", 100), ("Medium, less graphics work", 75), ("Low, least graphics work", 50) }, s => s.Detail, (s, v) => s.Detail = v);
        Check(p, "Use less power when on battery", "", s => s.SaveBattery, (s, v) => s.SaveBattery = v, true);
        Check(p, "Pause on a screen when a window covers it", "", s => s.PauseCovered, (s, v) => s.PauseCovered = v);
        var start = new CheckBox { Text = "Start with Windows", AutoSize = true, Margin = new Padding(3, 7, 3, 7) };
        refresh.Add(() => start.Checked = Program.StartsWithWindows);
        start.CheckedChanged += (_, _) => { if (!filling) Program.StartsWithWindows = start.Checked; };
        Wide(p, start);
        Check(p, "Install new versions from GitHub by itself", "", s => s.AutoUpdate, (s, v) => s.AutoUpdate = v, true);
        var check = MakeButton("Check for a new version now");
        check.Click += (_, _) => Task.Run(() => Updater.Check(Program.Log));
        Wide(p, check);
        var status = new Label { ForeColor = Dim, AutoSize = true, Margin = new Padding(3, 6, 3, 3) };
        refresh.Add(() => status.Text = (Updater.Released ? $"Version {Updater.Current.ToString(3)}. " : "Your own build. ") + Updater.Status);
        Wide(p, status);
    }

    // ---- pieces ----

    Control BuildTop()
    {
        var top = new TableLayoutPanel { Dock = DockStyle.Top, Height = 92, BackColor = Side, Padding = new Padding(14, 8, 8, 4), ColumnCount = 3, RowCount = 2 };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        void Caption(string text, int row) => top.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(3, 9, 3, 3) }, 0, row);

        Caption("Change settings for", 0);
        var which = MakeCombo("Change settings for");
        which.Width = 330;
        void List()
        {
            var found = Displays.All();
            keys.Clear(); keys.Add(""); keys.AddRange(found.Select(d => d.Key));
            which.Items.Clear();
            which.Items.Add("All displays");
            foreach (var d in found) which.Items.Add(d.Label);
            which.SelectedIndex = Math.Max(0, keys.IndexOf(display));
        }
        List();
        which.DropDown += (_, _) => List(); // screens may have come or gone
        which.SelectionChangeCommitted += (_, _) => { display = keys[which.SelectedIndex]; Fill(); };
        top.Controls.Add(which, 1, 0);
        var same = MakeButton("Use the all-displays settings");
        same.Click += (_, _) => { Settings.Forget(display); saver.Stop(); saver.Start(); Fill(); };
        refresh.Add(() => same.Visible = Settings.HasOwn(display));
        top.Controls.Add(same, 2, 0);

        Caption("Ready-made looks", 1);
        var list = MakeCombo("Ready-made looks");
        list.Width = 330;
        list.Items.Add("Choose a look…");
        foreach (var (name, _) in Settings.Presets) list.Items.Add(name);
        list.SelectedIndex = 0;
        list.SelectionChangeCommitted += (_, _) =>
        {
            if (list.SelectedIndex > 0) Use(Settings.Presets[list.SelectedIndex - 1].Make());
        };
        top.Controls.Add(list, 1, 1);
        return top;
    }

    /// Swaps the look but keeps the choices about how the PC is used.
    void Use(Settings look)
    {
        var old = Now;
        look.Fps = old.Fps; look.SaveBattery = old.SaveBattery; look.PauseCovered = old.PauseCovered; look.Detail = old.Detail;
        look.AutoUpdate = old.AutoUpdate; look.RandomEvery = old.RandomEvery;
        if (look.Scheme != Scheme.Custom) look.Custom = (int[])old.Custom.Clone();
        Settings.Replace(display, look);
        saver.Stop(); saver.Start();
        Fill();
    }

    Control BuildBottom()
    {
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, BackColor = Side, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8, 8, 8, 4), WrapContents = false };
        var close = MakeButton("Close"); close.Click += (_, _) => Close();
        var reset = MakeButton("Reset everything"); reset.Click += (_, _) => Use(new Settings());
        var boom = MakeButton("Explode the cubes now"); boom.Click += (_, _) => Settings.Burst();
        var surprise = MakeButton("Surprise me"); surprise.Click += (_, _) => Use(Settings.Surprise());
        bottom.Controls.AddRange(new Control[] { close, reset, boom, surprise });
        bottom.Controls.Add(new Label { Text = "Changes save themselves.", ForeColor = Dim, AutoSize = true, Margin = new Padding(3, 9, 12, 3) });
        return bottom;
    }

    TableLayoutPanel Page(string name)
    {
        var tab = MakeButton(name);
        tab.AutoSize = false; tab.Size = new Size(152, 36); tab.TextAlign = ContentAlignment.MiddleLeft;
        int index = pages.Count;
        tab.Click += (_, _) => ShowPage(index);
        tabs.Controls.Add(tab);

        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Visible = false, Padding = new Padding(18, 12, 18, 12) };
        var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // sized by the number labels, which keeps it right at any display scaling
        table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); // the dice
        scroll.Controls.Add(table);
        body.Controls.Add(scroll);
        pages.Add((tab, scroll));
        return table;
    }

    static void Label(TableLayoutPanel p, string text) =>
        p.Controls.Add(new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 9, 3, 9) }, 0, p.RowCount - 1);

    static void Row(TableLayoutPanel p, string label, Control c)
    {
        p.RowCount++;
        Label(p, label);
        c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        p.Controls.Add(c, 1, p.RowCount - 1);
        p.SetColumnSpan(c, 2);
    }

    /// Spans only the first two columns: a wide item would otherwise stretch the self-sizing ones.
    static void Wide(TableLayoutPanel p, Control c)
    {
        p.RowCount++;
        p.Controls.Add(c, 0, p.RowCount - 1);
        p.SetColumnSpan(c, 2);
    }

    /// The button at the end of a row that leaves its setting to chance.
    void Dice(TableLayoutPanel p, string what, params string[] ids)
    {
        var dice = new CheckBox
        {
            Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Text = "🎲", Font = new Font("Segoe UI Emoji", 11f), TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(6, 2, 0, 2), AccessibleName = "Random: " + what,
        };
        dice.FlatAppearance.BorderSize = 0;
        dice.FlatAppearance.CheckedBackColor = Accent;
        tips.SetToolTip(dice, "Random: keep picking a new value for this");
        refresh.Add(() =>
        {
            dice.Checked = ids.All(Now.Randomised.Contains);
            dice.BackColor = dice.Checked ? Accent : Raised;
            dice.ForeColor = dice.Checked ? Color.Black : Ink;
        });
        dice.CheckedChanged += (_, _) => Change(s =>
        {
            if (dice.Checked) s.Randomised.UnionWith(ids); else s.Randomised.ExceptWith(ids);
            if (dice.Checked && ids.Contains("Custom")) { s.Scheme = Scheme.Custom; s.Randomised.Remove("Scheme"); }
        });
        p.Controls.Add(dice, 3, p.RowCount - 1);
    }

    static void Note(TableLayoutPanel p, string text) =>
        Wide(p, new Label { Text = text, ForeColor = Dim, AutoSize = true, Margin = new Padding(3, 12, 3, 3) });

    void Slide(TableLayoutPanel p, Slider x, bool dice = true)
    {
        p.RowCount++;
        Label(p, x.Label);
        var bar = new TrackBar
        {
            AutoSize = false, Height = 32, TickStyle = TickStyle.None, Anchor = AnchorStyles.Left | AnchorStyles.Right, AccessibleName = x.Label, BackColor = Back,
            Minimum = 0, Maximum = (int)Math.Round((x.Max - x.Min) / x.Step), LargeChange = 5, Margin = new Padding(0, 4, 0, 0),
        };
        var value = new Label { AutoSize = false, Size = new Size(58, 22), MinimumSize = new Size(50, 20), TextAlign = ContentAlignment.MiddleRight, Anchor = AnchorStyles.Right, Margin = new Padding(0), ForeColor = Dim };
        refresh.Add(() =>
        {
            double v = x.Get(Now);
            bar.Value = Math.Clamp((int)Math.Round((v - x.Min) / x.Step), bar.Minimum, bar.Maximum);
            value.Text = $"{v:0}{x.Unit}";
        });
        bar.ValueChanged += (_, _) => Change(s => { x.Set(s, x.Min + bar.Value * x.Step); s.Randomised.Remove(x.Id); });
        p.Controls.Add(bar, 1, p.RowCount - 1);
        p.Controls.Add(value, 2, p.RowCount - 1);
        if (dice) Dice(p, x.Label, x.Id);
    }

    /// Which cube a setting is for, if it is for just one.
    static int? CubeOf(string id) => id is ['C', 'u', 'b', 'e', var digit and >= '1' and <= '6', ..] ? digit - '1' : null;

    /// Hides the last row while there are fewer cubes.
    void OnlyIfThere(TableLayoutPanel p, int cube)
    {
        var row = Enumerable.Range(0, p.ColumnCount).Select(c => p.GetControlFromPosition(c, p.RowCount - 1)).OfType<Control>().ToArray();
        refresh.Add(() => { foreach (var c in row) c.Visible = cube < Now.CubeCount; });
    }

    void Check(TableLayoutPanel p, string text, string id, Func<Settings, bool> get, Action<Settings, bool> set, bool everywhere = false)
    {
        var box = new CheckBox { Text = text, AutoSize = true, Margin = new Padding(3, 7, 3, 7) };
        refresh.Add(() => box.Checked = get(Now));
        box.CheckedChanged += (_, _) => Change(s => { set(s, box.Checked); s.Randomised.Remove(id); }, everywhere);
        Wide(p, box);
        if (id != "") Dice(p, text, id);
    }

    void Choice<T>(TableLayoutPanel p, string label, string id, (string Text, T Value)[] options, Func<Settings, T> get, Action<Settings, T> set, bool everywhere = false)
    {
        var list = MakeCombo(label);
        foreach (var o in options) list.Items.Add(o.Text);
        refresh.Add(() => { if (!list.DroppedDown) list.SelectedIndex = Array.FindIndex(options, o => EqualityComparer<T>.Default.Equals(o.Value, get(Now))); });
        list.SelectedIndexChanged += (_, _) => { if (list.SelectedIndex >= 0) Change(s => { set(s, options[list.SelectedIndex].Value); s.Randomised.Remove(id); }, everywhere); };
        Row(p, label, list);
        if (id != "") Dice(p, label, id);
    }

    Button Swatch(string name, Func<Settings, int> get, Action<Settings, int> set)
    {
        var b = MakeButton(name);
        refresh.Add(() =>
        {
            int rgb = get(Now);
            b.BackColor = Color.FromArgb(255, Color.FromArgb(rgb));
            b.ForeColor = b.BackColor.GetBrightness() > 0.45f ? Color.Black : Color.White;
        });
        b.Click += (_, _) =>
        {
            using var pick = new ColorDialog { FullOpen = true, Color = b.BackColor };
            if (pick.ShowDialog(this) == DialogResult.OK) Change(s => set(s, pick.Color.ToArgb() & 0xFFFFFF));
        };
        return b;
    }

    static ComboBox MakeCombo(string name) =>
        new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 240, MaxDropDownItems = 12, BackColor = Raised, ForeColor = Ink, AccessibleName = name, Margin = new Padding(3, 4, 3, 4) };

    static Button MakeButton(string text)
    {
        var b = new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlatStyle = FlatStyle.Flat, BackColor = Raised, ForeColor = Ink, Padding = new Padding(5, 2, 5, 2), Margin = new Padding(3) };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }
}
