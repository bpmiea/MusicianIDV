using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace MusicianIDV;
record Target(nint Handle, uint Pid, string Name, string Title)
{
    public override string ToString() => Title + "  ·  " + Name + ".exe";
}
static class Dock
{
    delegate bool Callback(nint h, nint data);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int X, Y, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [DllImport("user32")] static extern bool EnumWindows(Callback cb, nint data);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32")] public static extern bool IsIconic(nint h);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32")] static extern int GetWindowTextW(nint h, [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int len);
    [DllImport("user32")] static extern bool GetClientRect(nint h, out Rect r);
    [DllImport("user32")] static extern bool ClientToScreen(nint h, ref Point pt);
    [DllImport("user32")] public static extern uint GetDpiForWindow(nint h);
    [DllImport("user32")] public static extern bool SetForegroundWindow(nint h);
    [DllImport("user32")] public static extern bool ShowWindow(nint h, int cmd);
    [DllImport("user32")] public static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, uint flags);
    [DllImport("user32")] static extern int SetWindowRgn(nint h, nint region, bool redraw);
    [DllImport("gdi32")] static extern nint CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
    [DllImport("gdi32")] static extern bool DeleteObject(nint obj);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(nint h, int attr, out int value, int size);
    public static void Round(nint h, int w, int height, int diameter)
    {
        var region = CreateRoundRectRgn(0, 0, w + 1, height + 1, diameter, diameter);
        if (region != 0 && SetWindowRgn(h, region, true) == 0) DeleteObject(region);
    }
    public static bool Valid(Target? target)
    {
        if (target == null) return false;
        GetWindowThreadProcessId(target.Handle, out var pid);
        return pid == target.Pid && IsWindowVisible(target.Handle);
    }
    public static List<Target> List()
    {
        List<Target> items = [];
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var id);
            if (id == Environment.ProcessId || !IsWindowVisible(h)) return true;
            if (DwmGetWindowAttribute(h, 14, out int hidden, 4) == 0 && hidden != 0) return true;
            var s = new StringBuilder(256);
            if (GetWindowTextW(h, s, s.Capacity) == 0) return true;
            try
            {
                using var process = Process.GetProcessById((int)id);
                if (s.ToString() == "Program Manager") return true;
                items.Add(new(h, id, process.ProcessName, s.ToString()));
            }
            catch { }
            return true;
        }, 0);
        return items;
    }
    public static Target? Find() => List().FirstOrDefault(t => t.Name.Equals("dwrg", StringComparison.OrdinalIgnoreCase));
    public static bool Bounds(nint h, out Rect r)
    {
        Point p = new();
        if (!GetClientRect(h, out r) || !ClientToScreen(h, ref p) || r.Right < 50 || r.Bottom < 50) return false;
        r.Right += p.X; r.Bottom += p.Y; r.X = p.X; r.Y = p.Y; return true;
    }
}
