using System.Diagnostics;
using System.Drawing.Imaging;
using Microsoft.Win32;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace CodeRain;

sealed class WallpaperWindow : Form
{
    public WallpaperWindow(Rectangle bounds)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        Bounds = bounds;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.Style = unchecked((int)0x80000000); // popup, hidden until it is attached to the desktop
            p.ExStyle = 0x08000000 | 0x00080000 | 0x80; // no-activate, layered, tool window
            return p;
        }
    }
}

sealed class ScreenView : IDisposable
{
    public readonly Form Window;
    public readonly Rectangle Bounds, WorkArea;
    public readonly string Display;
    public bool Covered;
    readonly IDXGISwapChain1 chain;
    readonly ID3D11RenderTargetView target;
    readonly Scene scene;

    /// With `preview` the picture goes into that ordinary window instead of behind the desktop icons.
    public ScreenView(Gpu gpu, Screen screen, int seed, Form? preview = null)
    {
        Bounds = preview?.ClientRectangle ?? screen.Bounds; WorkArea = screen.WorkingArea;
        Display = Displays.Key(screen);
        Window = preview ?? new WallpaperWindow(Bounds);
        IntPtr hwnd = Window.Handle;
        if (preview == null && !Desktop.Attach(hwnd, Bounds)) { Window.Dispose(); throw new InvalidOperationException("Desktop is not ready"); }
        using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);
        chain = factory.CreateSwapChainForHwnd(gpu.Device, hwnd, new SwapChainDescription1
        {
            Width = (uint)Bounds.Width, Height = (uint)Bounds.Height, Format = Format.B8G8R8A8_UNorm, BufferCount = 2,
            BufferUsage = Usage.RenderTargetOutput, SampleDescription = new SampleDescription(1, 0),
            SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore,
        });
        using var back = chain.GetBuffer<ID3D11Texture2D>(0);
        target = gpu.Device.CreateRenderTargetView(back);
        scene = new Scene(gpu, Bounds.Width, Bounds.Height, seed, Display);
    }

    public void Render(double dt, uint interval)
    {
        scene.Step(dt);
        scene.Draw(target);
        chain.Present(interval, PresentFlags.None).CheckError();
    }

    public void Dispose() { scene.Dispose(); target.Dispose(); chain.Dispose(); Window.Dispose(); }
}

static class Program
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string LogFile = Path.Combine(AppContext.BaseDirectory, "coderain.log");
    static bool exit, paused, locked;
    static EventWaitHandle? showSettings;
    static bool Done => exit || Updater.Ready && !SettingsWindow.IsOpen;

    [STAThread]
    static void Main(string[] args)
    {
        Application.SetColorMode(SystemColorMode.Dark);
        if (args.Length >= 2 && args[0] == "--shot")
        {
            if (args.Length > 4) Settings.Load(args[4]);
            Shoot(args[1], args.Length > 3 ? int.Parse(args[2]) : 1920, args.Length > 3 ? int.Parse(args[3]) : 1080,
                args.Length > 6 ? int.Parse(args[5]) : 75, args.Length > 6 ? int.Parse(args[6]) : 75);
            return;
        }
        if (args.Contains("--self-test")) { using var gpu = new Gpu(); return; }
        if (args.Length == 3 && args[0] == "--replace") { Updater.Replace(args[1], int.Parse(args[2]), Log); return; }
        if (args.Length >= 2 && args[0] == "--shot-settings") { if (args.Length > 2) Settings.Load(args[2]); ShootSettings(args[1]); return; }
        Settings.Load(Settings.FilePath);
        using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.BelowNormal;
        if (args.Contains("--window")) { Preview(); return; }

        RunWallpaper(!args.Contains("--no-update"));
        if (Updater.Ready && !exit) Updater.HandOver(Log);
    }

    static void RunWallpaper(bool update)
    {
        // starting it a second time opens the settings of the copy already running
        using var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "CodeRainWallpaperSettings");
        using var mutex = new Mutex(true, "CodeRainWallpaper", out bool first);
        if (!first) { wake.Set(); return; }
        showSettings = wake;

        if (update) _ = Task.Run(() => Updater.Run(Log));
        using var tray = MakeTray();
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
            if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
        };
        // Explorer restarts, unplugged screens and driver resets all end up here: rebuild and carry on.
        while (!Done)
        {
            try { RunOnce(); }
            catch (Exception e) { Log(e.ToString()); Wait(2000); }
        }
        tray.Visible = false;
    }

    static void RunOnce()
    {
        var screens = Screen.AllScreens;
        string layout = Layout();
        using var gpu = new Gpu();
        var views = new List<ScreenView>();
        try
        {
            foreach (var s in screens) views.Add(new ScreenView(gpu, s, Random.Shared.Next()));
            Log($"Running on {views.Count} screen(s): {layout}");
            var handles = views.Select(v => v.Window.Handle).ToHashSet();
            var clock = Stopwatch.StartNew();
            double last = 0, nextCheck = 0, nextLayout = 1;
            bool onBattery = false;
            while (!Done)
            {
                Application.DoEvents();
                var settings = Settings.For("");
                if (showSettings?.WaitOne(0) == true) SettingsWindow.Open();
                double now = clock.Elapsed.TotalSeconds;
                if (now >= nextCheck)
                {
                    nextCheck = now + 0.5;
                    Settings.Tick(now);
                    if (handles.Any(h => !Desktop.IsWindow(h))) return;
                    var apps = Desktop.AppWindows();
                    foreach (var v in views) v.Covered = Settings.For(v.Display).PauseCovered && apps.Any(a => a.Contains(v.WorkArea));
                    onBattery = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
                }
                if (now >= nextLayout)
                {
                    nextLayout = now + 2;
                    if (Layout() != layout) return;
                    if (!Desktop.IsOnTop(handles)) foreach (var v in views) Desktop.Attach(v.Window.Handle, v.Bounds);
                }
                uint interval = (uint)(60 / settings.Fps);
                if (onBattery && settings.SaveBattery) interval = Math.Max(interval, 2);
                double dt = Math.Min(now - last, 0.1);
                last = now;
                bool drew = false;
                if (!paused && !locked)
                    foreach (var v in views)
                        if (!v.Covered) { v.Render(dt, interval); drew = true; }
                double spent = clock.Elapsed.TotalSeconds - now;
                if (!drew) Thread.Sleep(100);
                else if (spent < 0.006) Thread.Sleep((int)((interval * 0.016 - spent) * 1000));
            }
        }
        finally { foreach (var v in views) v.Dispose(); }
    }

    static string Layout() => string.Join(" ", Screen.AllScreens.Select(s => $"{s.DeviceName}{s.Bounds}{s.WorkingArea}"));

    static void Wait(int ms)
    {
        for (int i = 0; i < ms / 50 && !Done; i++) { Application.DoEvents(); Thread.Sleep(50); }
    }

    public static bool StartsWithWindows
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("CodeRain") != null; }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("CodeRain", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("CodeRain", false);
        }
    }

    public static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        using (var font = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            g.Clear(Color.Black);
            g.DrawString("{}", font, Brushes.Lime, 1, 3);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    static NotifyIcon MakeTray()
    {
        var menu = new ContextMenuStrip();
        var settings = menu.Items.Add("Settings…", null, (_, _) => SettingsWindow.Open());
        settings.Font = new Font(settings.Font, FontStyle.Bold);
        menu.Items.Add("Explode the cubes now", null, (_, _) => Settings.Burst());
        menu.Items.Add(new ToolStripSeparator());
        var pause = new ToolStripMenuItem("Pause") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => paused = pause.Checked;
        var startup = new ToolStripMenuItem("Start with Windows");
        startup.Click += (_, _) => StartsWithWindows = !StartsWithWindows;
        menu.Opening += (_, _) => startup.Checked = StartsWithWindows;
        menu.Items.Add(pause);
        menu.Items.Add(startup);
        menu.Items.Add("Exit", null, (_, _) => exit = true);
        var tray = new NotifyIcon { Icon = MakeIcon(), Text = "Code Rain - click for settings", ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) SettingsWindow.Open(); };
        return tray;
    }

    public static void Log(string text)
    {
        try
        {
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200_000) File.Delete(LogFile);
            File.AppendAllText(LogFile, $"{DateTime.Now:s} {text}{Environment.NewLine}");
        }
        catch (IOException) { }
    }

    /// Runs the wallpaper in an ordinary window with the settings beside it, leaving the desktop alone.
    static void Preview()
    {
        using var gpu = new Gpu();
        using var form = new Form { Text = "Code Rain preview", ClientSize = new Size(1280, 720), FormBorderStyle = FormBorderStyle.FixedSingle, MaximizeBox = false };
        form.Show();
        using var view = new ScreenView(gpu, Screen.PrimaryScreen!, 7, form);
        SettingsWindow.Open();
        var clock = Stopwatch.StartNew();
        double last = 0;
        while (form.Visible)
        {
            Application.DoEvents();
            double now = clock.Elapsed.TotalSeconds;
            Settings.Tick(now);
            view.Render(Math.Min(now - last, 0.1), (uint)(60 / Settings.For("").Fps));
            last = now;
        }
    }

    /// Saves a picture of each settings page as it looks on each display.
    static void ShootSettings(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (var screen in Screen.AllScreens)
        {
            using var form = new SettingsWindow { ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = screen.WorkingArea.Location };
            form.Show();
            ShootPages(form, Path.Combine(dir, $"{form.DeviceDpi}dpi-{screen.Bounds.Width}-"));
        }
    }

    static void ShootPages(SettingsWindow form, string prefix)
    {
        for (int i = 0; i < form.PageCount; i++)
        {
            form.ShowPage(i);
            Application.DoEvents();
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
            var corner = form.PointToScreen(Point.Empty);
            using var inside = bmp.Clone(new Rectangle(corner.X - form.Left, corner.Y - form.Top, form.ClientSize.Width, form.ClientSize.Height), bmp.PixelFormat);
            inside.Save($"{prefix}{i}.png", ImageFormat.Png);
        }
    }

    /// Renders still frames to PNG without touching the desktop, for checking the look.
    static unsafe void Shoot(string dir, int w, int h, int seconds, int every)
    {
        Directory.CreateDirectory(dir);
        try
        {
            using var gpu = new Gpu();
            using var scene = new Scene(gpu, w, h, 7);
            using var tex = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.RenderTarget));
            using var rtv = gpu.Device.CreateRenderTargetView(tex);
            using var read = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            for (int frame = 0; frame <= seconds * 30; frame++)
            {
                scene.Step(1 / 30.0);
                if (frame % every != 0) continue;
                scene.Draw(rtv);
                gpu.Ctx.CopyResource(read, tex);
                var map = gpu.Ctx.Map(read, 0, MapMode.Read);
                using (var bmp = new Bitmap(w, h, (int)map.RowPitch, PixelFormat.Format32bppRgb, map.DataPointer))
                    bmp.Save(Path.Combine(dir, every < 3 ? $"f{frame / every:0000}.png" : $"t{frame / 30.0:00.0}.png"), ImageFormat.Png);
                gpu.Ctx.Unmap(read, 0);
            }
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString()); }
    }
}
