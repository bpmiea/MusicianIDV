using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace MusicianIDV;

public partial class Studio
{
    delegate void LocationCallback(nint hook, uint evt, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32")] static extern nint SetWinEventHook(uint first, uint last, nint module, LocationCallback callback, uint pid, uint thread, uint flags);
    [DllImport("user32")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int length);
    nint locationHook;
    LocationCallback? onLocation;
    Target? watched;
    bool queued;
    void Watch(Target? next)
    {
        if (watched == next) return;
        if (locationHook != 0) UnhookWinEvent(locationHook);
        locationHook = 0; watched = next;
        if (next == null) return;
        onLocation ??= TargetMoved;
        // EVENT_OBJECT_LOCATIONCHANGE, out of context, only for the chosen process.
        locationHook = SetWinEventHook(0x800B, 0x800B, 0, onLocation, next.Pid, 0, 0);
    }
    void TargetMoved(nint hook, uint evt, nint window, int obj, int child, uint thread, uint time)
    {
        if (closing || queued || window != target?.Handle || obj != 0 || child != 0) return;
        queued = true;
        Dispatcher.InvokeAsync(() =>
        {
            queued = false;
            if (closing || target?.Handle != window || Dock.IsIconic(hwnd) || Dock.IsIconic(window)) return;
            if (Dock.Bounds(window, out var r)) Place(r, VisualTreeHelper.GetDpi(this).DpiScaleX);
        }, DispatcherPriority.Render);
    }
    void Borderless()
    {
        // WPF WindowChrome may reset the native region after a resize.
        int noBorder = -2, noSystemCorners = 1;
        DwmSetWindowAttribute(hwnd, 34, ref noBorder, 4);
        DwmSetWindowAttribute(hwnd, 33, ref noSystemCorners, 4);
        HwndSource.FromHwnd(hwnd)!.CompositionTarget!.BackgroundColor = Colors.Transparent;
        lastWidth = 0;
    }
    void Place(Dock.Rect? bounds, double scale)
    {
        int width = (int)Math.Round((402 - 10 * amount - 28 * motion) * scale);
        int height = (int)Math.Round((412 - 336 * amount) * scale);
        int x, y;
        if (bounds is Dock.Rect r)
        {
            x = (r.X + r.Right - width) / 2;
            y = r.Y + (int)(scale * (14 + (1 - amount) * 22));
            height = Math.Max((int)(76 * scale), Math.Min(height, r.Bottom - y - 8));
        }
        else
        {
            var area = SystemParameters.WorkArea;
            x = (int)((area.Left + area.Width / 2) * scale - width / 2); y = (int)((area.Top + 56) * scale);
        }
        bool resize = width != lastWidth || height != lastHeight;
        if (!resize && x == lastX && y == lastY) return;
        if (!Dock.SetWindowPos(hwnd, 0, x, y, width, height, resize ? 20u : 21u)) return;
        lastX = x; lastY = y; backdrop?.Place(x, y, width, height);
        if (resize)
        {
            double radius = Math.Min(21 + 17 * amount, height / (2 * scale));
            Glass.CornerRadius = new CornerRadius(radius);
            Glass.Clip = new RectangleGeometry(new Rect(0, 0, width / scale, height / scale), radius, radius);
            backdrop?.Resize(width, height, (float)(radius * scale));
            if (backdrop == null) Dock.Round(hwnd, width, height, Math.Min(height, (int)Math.Round(radius * scale * 2)));
            lastWidth = width; lastHeight = height;
        }
    }
    double motion;
}
