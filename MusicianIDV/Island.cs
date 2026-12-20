using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace MusicianIDV;
public partial class Studio
{
    bool compact, shiftDown, manualCompact, f7Down, f9Down;
    double idleSince;
    Target? playTarget;
    readonly DispatcherTimer shortcut = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(12) };
    static bool RightShiftDown() => (WindowsKeys.GetAsyncKeyState(0xA1) & 0x8000) != 0;
    void Touch() => idleSince = clock.Elapsed.TotalMilliseconds;
    void CheckIdle(double t)
    {
        if (compact) return;
        if (busy || player is { Pause: false } || Library.IsOpen || More.IsOpen || LayoutPopup.IsOpen || Mode.IsDropDownOpen ||
           TrackPopup.IsOpen || Targets.IsDropDownOpen || IsMouseCaptureWithin)
        {
            idleSince = t; return;
        }
        if (t - idleSince >= 5000) SetCompact(true, false);
    }
    void SetupIsland()
    {
        Loaded += (_, _) => Touch();
        PreviewMouseDown += (_, _) => Touch();
        PreviewMouseWheel += (_, _) => Touch();
        PreviewKeyDown += (_, _) => Touch();
        PreviewMouseMove += (_, _) => { if (amount == 0) Touch(); };
        StateChanged += (_, _) => Touch();
        shiftDown = RightShiftDown();
        f9Down = (WindowsKeys.GetAsyncKeyState(120) & 0x8000) != 0;
        shortcut.Tick += (_, _) =>
        {
            SampleShift(RightShiftDown());
            bool f7 = (WindowsKeys.GetAsyncKeyState(118) & 0x8000) != 0;
            if (f7 && !f7Down && player != null && !Dock.IsIconic(hwnd)) TogglePause();
            f7Down = f7;
            SampleStart((WindowsKeys.GetAsyncKeyState(120) & 0x8000) != 0);
        };
        shortcut.Start();
        Closed += (_, _) => shortcut.Stop();
        Glass.MouseUp += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left || !compact || amount < .4 || Transport.IsMouseOver) return;
            SetCompact(false, true);
            e.Handled = true;
        };
        StopButton.Click += (_, _) => Cancel();
        PanelStop.Click += (_, _) => Cancel();
        PauseButton.Click += (_, _) => TogglePause();
        PanelPause.Click += (_, _) => TogglePause();
    }
    void SampleStart(bool down)
    {
        if (down == f9Down) return;
        f9Down = down;
        if (down && !busy && player == null && !Dock.IsIconic(hwnd) && !Library.IsOpen && !More.IsOpen)
            Start(true);
    }
    void TogglePause()
    {
        if (player == null || player.Stop) return;
        Touch();
        if (player.Pause && playTarget != null)
        {
            if (!Dock.Valid(playTarget)) { Cancel(); return; }
            if (WindowsKeys.GetForegroundWindow() != playTarget.Handle)
            {
                Dock.SetForegroundWindow(playTarget.Handle);
                if (WindowsKeys.GetForegroundWindow() != playTarget.Handle)
                {
                    Status.Text = Counter.Text = "请切回演奏窗口后按 F7"; return;
                }
            }
        }
        player.Pause = !player.Pause;
        PauseLabels(player.Pause);
    }
    void PauseLabels(bool paused)
    {
        PanelPause.Content = paused ? "▶   继续   F7" : "Ⅱ   暂停   F7";
        PauseButton.Content = paused ? "▶" : "Ⅱ";
        PauseButton.ToolTip = paused ? "继续 (F7)" : "暂停 (F7)";
    }
    void SampleShift(bool down)
    {
        if (down == shiftDown) return;
        shiftDown = down;
        if (!down || busy || closing || followingMinimize || Dock.IsIconic(hwnd)) return;
        SetCompact(!compact, true);
    }
    void SetCompact(bool value, bool manual)
    {
        Touch();
        if (manual) manualCompact = value;
        if (value)
        {
            TrackPopup.IsOpen = Library.IsOpen = More.IsOpen = LayoutPopup.IsOpen = false;
            foreach (var box in new[] { Mode, Shift, Accidental, Targets }) box.IsDropDownOpen = false;
            bool idle = player == null;
            FileLabel.Text = idle ? "就绪" : Song.Text;
            FileLabel.ToolTip = idle ? null : Song.Text;
            Transport.Visibility = Rail.Visibility = idle ? Visibility.Collapsed : Visibility.Visible;
            if (idle)
            {
                Beat.ScaleX = Beat.ScaleY = 1;
                Notes.Text = ""; Notes.FontSize = 13; Notes.ToolTip = null;
                Counter.Text = "点击展开   ·   右 Shift";
                Counter.Margin = new Thickness(0, 4, 0, 0);
                for (int i = 0; i < 7; i++) ((Border)Bars.Children[i]).Height = new[] { 7, 15, 22, 12, 26, 17, 8 }[i];
            }
            else Counter.Margin = new Thickness(0);
        }
        Glass.Cursor = value ? Cursors.Hand : null;
        if (compact == value) return;
        compact = value; Morph();
    }
    void Playing(bool active)
    {
        PauseLabels(false);
        foreach (Control c in new Control[] { Open, Mode, Track, Speed, Scan, Targets, Options, Listen, Play, Map }) c.IsEnabled = !active;
        Listen.Visibility = Play.Visibility = active ? Visibility.Collapsed : Visibility.Visible;
        PanelPause.Visibility = PanelStop.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (!active)
        {
            Listen.IsEnabled = plan.Length > 0;
            Play.IsEnabled = Listen.IsEnabled && Dock.Valid(target);
        }
    }
}
