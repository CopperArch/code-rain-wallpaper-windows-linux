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
    public readonly WallpaperWindow Window;
    public readonly Rectangle Bounds, WorkArea;
    public bool Covered;
    readonly IDXGISwapChain1 chain;
    readonly ID3D11RenderTargetView target;
    readonly Scene scene;

    public ScreenView(Gpu gpu, Screen screen, int seed)
    {
        Bounds = screen.Bounds; WorkArea = screen.WorkingArea;
        Window = new WallpaperWindow(Bounds);
        IntPtr hwnd = Window.Handle;
        if (!Desktop.Attach(hwnd, Bounds)) { Window.Dispose(); throw new InvalidOperationException("Desktop is not ready"); }
        using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory2>(false);
        chain = factory.CreateSwapChainForHwnd(gpu.Device, hwnd, new SwapChainDescription1
        {
            Width = (uint)Bounds.Width, Height = (uint)Bounds.Height, Format = Format.B8G8R8A8_UNorm, BufferCount = 2,
            BufferUsage = Usage.RenderTargetOutput, SampleDescription = new SampleDescription(1, 0),
            SwapEffect = SwapEffect.FlipDiscard, Scaling = Scaling.Stretch, AlphaMode = AlphaMode.Ignore,
        });
        using var back = chain.GetBuffer<ID3D11Texture2D>(0);
        target = gpu.Device.CreateRenderTargetView(back);
        scene = new Scene(gpu, Bounds.Width, Bounds.Height, seed);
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

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--shot") { Shoot(args[1], args.Length > 3 ? int.Parse(args[2]) : 1920, args.Length > 3 ? int.Parse(args[3]) : 1080); return; }
        using var mutex = new Mutex(true, "CodeRainWallpaper", out bool first);
        if (!first) return;

        using var tray = MakeTray();
        SystemEvents.SessionSwitch += (_, e) =>
        {
            if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
            if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
        };
        // Explorer restarts, unplugged screens and driver resets all end up here: rebuild and carry on.
        while (!exit)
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
            uint interval = 1;
            while (!exit)
            {
                Application.DoEvents();
                double now = clock.Elapsed.TotalSeconds;
                if (now >= nextCheck)
                {
                    nextCheck = now + 0.5;
                    if (handles.Any(h => !Desktop.IsWindow(h))) return;
                    var apps = Desktop.AppWindows();
                    foreach (var v in views) v.Covered = apps.Any(a => a.Contains(v.WorkArea));
                    interval = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline ? 2u : 1u;
                }
                if (now >= nextLayout)
                {
                    nextLayout = now + 2;
                    if (Layout() != layout) return;
                    if (!Desktop.IsOnTop(handles)) foreach (var v in views) Desktop.Attach(v.Window.Handle, v.Bounds);
                }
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
        for (int i = 0; i < ms / 50 && !exit; i++) { Application.DoEvents(); Thread.Sleep(50); }
    }

    static NotifyIcon MakeTray()
    {
        var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        using (var font = new Font("Consolas", 20, FontStyle.Bold, GraphicsUnit.Pixel))
        {
            g.Clear(Color.Black);
            g.DrawString("{}", font, Brushes.Lime, 1, 3);
        }
        var menu = new ContextMenuStrip();
        var pause = new ToolStripMenuItem("Pause") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => paused = pause.Checked;
        var startup = new ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
        using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) startup.Checked = key?.GetValue("CodeRain") != null;
        startup.CheckedChanged += (_, _) =>
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (startup.Checked) key.SetValue("CodeRain", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("CodeRain", false);
        };
        menu.Items.Add(pause);
        menu.Items.Add(startup);
        menu.Items.Add("Exit", null, (_, _) => exit = true);
        return new NotifyIcon { Icon = Icon.FromHandle(bmp.GetHicon()), Text = "Code Rain wallpaper", ContextMenuStrip = menu, Visible = true };
    }

    static void Log(string text)
    {
        try
        {
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 200_000) File.Delete(LogFile);
            File.AppendAllText(LogFile, $"{DateTime.Now:s} {text}{Environment.NewLine}");
        }
        catch (IOException) { }
    }

    /// Renders still frames to PNG without touching the desktop, for checking the look.
    static unsafe void Shoot(string dir, int w, int h)
    {
        
        Directory.CreateDirectory(dir);
        try
        {
            using var gpu = new Gpu();
            using var scene = new Scene(gpu, w, h, 7);
            using var tex = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.RenderTarget));
            using var rtv = gpu.Device.CreateRenderTargetView(tex);
            using var read = gpu.Device.CreateTexture2D(new Texture2DDescription(Format.B8G8R8A8_UNorm, (uint)w, (uint)h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            for (int frame = 0; frame <= 75 * 30; frame++)
            {
                scene.Step(1 / 30.0);
                if (frame % 75 != 0) continue;
                scene.Draw(rtv);
                gpu.Ctx.CopyResource(read, tex);
                var map = gpu.Ctx.Map(read, 0, MapMode.Read);
                using (var bmp = new Bitmap(w, h, (int)map.RowPitch, PixelFormat.Format32bppRgb, map.DataPointer))
                    bmp.Save(Path.Combine(dir, $"t{frame / 30.0:00.0}.png"), ImageFormat.Png);
                gpu.Ctx.Unmap(read, 0);
            }
        }
        catch (Exception e) { File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString()); }
    }
}
