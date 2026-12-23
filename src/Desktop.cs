using System.Runtime.InteropServices;

namespace CodeRain;

/// Finds the layer between the wallpaper picture and the desktop icons, and tells us when a screen is covered.
static class Desktop
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    delegate bool EnumProc(IntPtr h, IntPtr l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string? name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? cls, string? name);
    [DllImport("user32.dll")] static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint ms, out IntPtr result);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetParent(IntPtr h, IntPtr parent);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h, ref POINT p);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLongPtr(IntPtr h, int index);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);

    public static bool Attach(IntPtr hwnd, Rectangle screen)
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return false;
        SendMessageTimeout(progman, 0x052C, 0xD, 1, 0, 1000, out _);

        // Windows 11 24H2 and later: icons live in Progman itself, so sit just beneath them.
        IntPtr icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        IntPtr parent = progman;
        if (icons == IntPtr.Zero)
        {
            // Older builds: icons live in a WorkerW and the one behind it is free for us.
            parent = IntPtr.Zero;
            EnumWindows((h, _) =>
            {
                if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                    parent = FindWindowEx(IntPtr.Zero, h, "WorkerW", null);
                return true;
            }, IntPtr.Zero);
            if (parent == IntPtr.Zero) return false;
        }
        SetLayeredWindowAttributes(hwnd, 0, 255, 2);
        if (SetParent(hwnd, parent) == IntPtr.Zero) return false;
        var p = new POINT { X = screen.X, Y = screen.Y };
        ScreenToClient(parent, ref p);
        return SetWindowPos(hwnd, icons, p.X, p.Y, screen.Width, screen.Height, 0x0010 | 0x0040);
    }

    /// True while our windows are the ones directly beneath the icons.
    public static bool IsOnTop(IReadOnlyCollection<IntPtr> ours)
    {
        IntPtr progman = FindWindow("Progman", null);
        IntPtr h = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (h == IntPtr.Zero) return true;
        for (int i = 0; i < ours.Count; i++)
        {
            h = GetWindow(h, 2);
            if (!ours.Contains(h)) return false;
        }
        return true;
    }

    /// Visible bounds of ordinary application windows.
    public static List<Rectangle> AppWindows()
    {
        var list = new List<Rectangle>();
        EnumWindows((h, _) =>
        {
            const long layeredOrTool = 0x80000 | 0x80 | 0x20;
            if (!IsWindowVisible(h) || IsIconic(h) || (GetWindowLongPtr(h, -20) & layeredOrTool) != 0) return true;
            if (FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero || h == FindWindow("Progman", null)) return true;
            if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
            if (DwmGetWindowAttribute(h, 9, out RECT r, 16) == 0) list.Add(Rectangle.FromLTRB(r.L, r.T, r.R, r.B));
            return true;
        }, IntPtr.Zero);
        return list;
    }
}
