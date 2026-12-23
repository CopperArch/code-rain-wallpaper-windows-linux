using System.Runtime.InteropServices;

namespace CodeRain;

/// Names screens in a way that survives unplugging: Windows renumbers DISPLAY1, DISPLAY2... but not the monitor's own id.
static class Displays
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DISPLAY_DEVICE
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public int StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool EnumDisplayDevices(string? device, uint index, ref DISPLAY_DEVICE info, uint flags);

    public static string Key(Screen screen)
    {
        var info = new DISPLAY_DEVICE { Size = Marshal.SizeOf<DISPLAY_DEVICE>() };
        return EnumDisplayDevices(screen.DeviceName, 0, ref info, 1) && info.DeviceID.Length > 0 ? info.DeviceID : screen.DeviceName;
    }

    /// Connected screens from left to right, labelled for people.
    public static List<(string Key, string Label)> All()
    {
        var screens = Screen.AllScreens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).ToList();
        return screens.Select((s, i) =>
        {
            string place = screens.Count == 1 ? "" : i == 0 ? ", left" : i == screens.Count - 1 ? ", right" : ", middle";
            return (Key(s), $"Display {i + 1}{place} ({s.Bounds.Width} × {s.Bounds.Height}){(s.Primary ? ", main" : "")}");
        }).ToList();
    }
}
