using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using System.IO;

namespace MusicianIDV;
public partial class Studio : Window
{
    [STAThread] public static void Main() => new Application().Run(new Studio());
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    readonly Stopwatch clock = Stopwatch.StartNew();
    nint hwnd;
    Target? target;
    readonly List<WindowsKeys> pending = [];
    double nextRecovery;
    Tone[] song = Music.Sample();
    Cue[] plan = [];
    Player? player;
    Task<string>? running;
    bool busy, updating, closing, followingMinimize;
    double since = -999, previousSize, amount, nextScan, beat;
    string previousNotes = "";
    int[] tracks = [];
    int lastWidth, lastHeight, lastX, lastY;
    bool Full => Mode.SelectedIndex == 1;

    public Studio()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            var arg = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault();
            if (arg != null && File.Exists(arg)) LoadSong(arg);
        };
        Mode.ItemsSource = new[] { "21 键 · 自然音", "36 键 · 全半音" }; Mode.SelectedIndex = 0;
        Accidental.ItemsSource = new[] { "向下取自然音", "跳过半音" }; Accidental.SelectedIndex = 0;
        Shift.ItemsSource = Enumerable.Range(-36, 73).Select(i => i.ToString("+0;-0;0")); Shift.SelectedIndex = 36;
        for (int i = 0; i < 7; i++) Bars.Children.Add(new Border { Width = 3, Margin = new Thickness(1, 0, 1, 0), Height = 8, CornerRadius = new CornerRadius(2), Background = new SolidColorBrush(Color.FromRgb(94, 81, 219)) });
        Tracks();
        foreach (var box in new[] { Mode, Track, Accidental, Shift }) box.SelectionChanged += (_, _) => Refresh();
        Fold.Click += (_, _) => Refresh(); Drums.Click += (_, _) => Refresh();
        Speed.ValueChanged += (_, _) => Timing();
        Map.Click += (_, _) => LayoutPopup.IsOpen = true;
        Options.Click += (_, _) => More.IsOpen = true;
        Quit.Click += (_, _) => Close();
        Min.Click += (_, _) => SetCompact(true, true);
        Scan.Click += (_, _) => SelectWindow();
        Targets.SelectionChanged += (_, _) =>
        {
            if (updating) return;
            target = Targets.SelectedItem as Target;
            Refresh();
        };
        SetupLibrary();
        Listen.Click += (_, _) => Start(false);
        Play.Click += (_, _) => Start(true);
        SetupIsland();
        SourceInitialized += (_, _) =>
        {
            hwnd = new WindowInteropHelper(this).Handle;
            var source = HwndSource.FromHwnd(hwnd)!;
            source.AddHook(Hook);
            source.CompositionTarget!.BackgroundColor = Colors.Transparent;
            SetupTint(); SyncGlass();
            SelectWindow();
            Tick(); timer.Tick += (_, _) => Tick(); timer.Start();
        };
        StateChanged += (_, _) =>
        {
            if (WindowState == WindowState.Minimized) backdrop?.Hide();
            else lastWidth = 0;
        };
        Closing += (_, _) => { closing = true; backdrop?.Close(); Watch(null); timer.Stop(); Cancel(); running?.Wait(); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { Cancel(); running?.Wait(500); };
    }
    static readonly string TintPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MusicianIDV", "glass.txt");
    void SetupTint()
    {
        try
        {
            if (File.Exists(TintPath) && int.TryParse(File.ReadAllText(TintPath), out int value))
                Tint.Value = Math.Clamp(value, 15, 65);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        Tint.ValueChanged += (_, _) => UpdateTint();
        More.Closed += (_, _) =>
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TintPath)!);
                File.WriteAllText(TintPath, ((int)Tint.Value).ToString());
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        };
    }
    void UpdateTint()
    {
        TintLabel.Text = $"{Tint.Value:0}%";
        if (!Tint.IsEnabled) return;
        double opacity = 1 - Tint.Value / 100;
        var gradient = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb((byte)((opacity + .06) * 255), 250, 253, 255), 0));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb((byte)((opacity - .04) * 255), 233, 241, 255), .55));
        gradient.GradientStops.Add(new GradientStop(Color.FromArgb((byte)((opacity + .035) * 255), 241, 235, 255), 1));
        gradient.Freeze(); Glass.Background = gradient;
    }
    Backdrop? backdrop;
    void SyncGlass()
    {
        Borderless();
        try { backdrop ??= new Backdrop(hwnd); Tint.IsEnabled = true; }
        catch (Exception) { Tint.IsEnabled = Acrylic.Apply(hwnd, Glass); }
        UpdateTint();
        if (!Tint.IsEnabled) TintLabel.Text = "关闭";
    }
    nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x2E0 || msg == 0x31E || msg == 0x320 || msg == 0x1A) Dispatcher.InvokeAsync(() => { if (!closing) SyncGlass(); });
        // MA_NOACTIVATE keeps key-up routed to the game on a stop click.
        if (msg == 0x21 && (player != null || compact)) { handled = true; return 3; }
        if (msg == 0x11 || msg == 0x16 || msg == 0x218 && w == 4) Cancel();
        return 0;
    }
    void Cancel() { if (player != null) player.Stop = true; }
    void SelectWindow()
    {
        updating = true;
        var list = Dock.List();
        target = list.FirstOrDefault(x => x.Name.Equals("dwrg", StringComparison.OrdinalIgnoreCase));
        Targets.Items.Clear(); Targets.Items.Add("选择演奏窗口");
        foreach (var item in list) Targets.Items.Add(item);
        if (target == null) Targets.SelectedIndex = 0; else Targets.SelectedItem = target;
        updating = false; Refresh();
    }
    void Tracks()
    {
        updating = true;
        tracks = song.Select(n => n.Track).Distinct().ToArray();
        Track.ItemsSource = new[] { "全部音轨" }.Concat(tracks.Select(i => $"音轨 {i}")).ToArray(); Track.SelectedIndex = 0;
        updating = false;
    }
    async void LoadSong(string? path = null)
    {
        if (busy || player != null) return;
        busy = true;
        try
        {
            if (path == null)
            {
                var picker = new OpenFileDialog { Filter = "MIDI 音乐|*.mid;*.midi" };
                if (picker.ShowDialog(this) != true) return;
                path = picker.FileName;
            }
            Body.IsEnabled = false; Status.Text = "解析中…";
            var notes = await Task.Run(() => Music.Read(path));
            if (notes.Length == 0) throw new Exception("没有音符");
            song = notes; Song.Text = Path.GetFileName(path); Song.ToolTip = path; Tracks(); Refresh();
        }
        catch (Exception ex) { Status.Text = "打开失败 · " + ex.Message; Status.ToolTip = Status.Text; }
        finally { Body.IsEnabled = true; busy = false; Touch(); }
    }
    void Refresh()
    {
        if (updating || Track.SelectedIndex < 0) return;
        int t = Track.SelectedIndex == 0 ? 0 : tracks[Track.SelectedIndex - 1];
        Accidental.IsEnabled = !Full;
        plan = Music.Plan(song.Where(n => (t == 0 || n.Track == t) && (!n.Drum || Drums.IsChecked != true)), Full, Shift.SelectedIndex - 36, Fold.IsChecked == true, Accidental.SelectedIndex == 1);
        Stats.Text = $"{tracks.Length} 条音轨    /    {song.Length} 个音符    /    可演奏 {plan.Length / 2} 个";
        Play.IsEnabled = Dock.Valid(target) && plan.Length > 0;
        Listen.IsEnabled = plan.Length > 0;
        Status.Text = plan.Length == 0 ? "无可演奏音符" : target == null ? "未检测到游戏，请选择窗口" : "F9 开始  ·  F7 暂停  ·  F8 停止";
        Status.ToolTip = Status.Text;
        Keys.Text = (Full ? "     1 #1  2 #2  3  4 #4  5 #5  6 #6  7" : "     1  2  3  4  5  6  7") + "\n" +
            string.Join("\n", new[] { 2, 1, 0 }.Select(i => "低中高"[i] + "   " + string.Join("  ", Music.Keys(Full).Substring(i * 12, 12).Where(c => c != ' '))));
        Timing();
    }
    string Format(double ms) => TimeSpan.FromMilliseconds(ms / Speed.Value).ToString(ms / Speed.Value >= 3600000 ? @"hh\:mm\:ss" : @"mm\:ss");
    void Timing()
    {
        Rate.Text = $"{Speed.Value:F2} ×"; Duration.Text = Format(plan.Length == 0 ? 0 : plan[^1].Time);
    }
    void Morph()
    {
        // Intermediate heights would trigger an Auto scrollbar and shift the layout.
        Panel.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
        timer.Interval = TimeSpan.FromMilliseconds(16); since = clock.Elapsed.TotalMilliseconds; previousSize = amount;
    }
    async void Start(bool send)
    {
        if (busy || closing || player != null || plan.Length == 0) return;
        Library.IsOpen = More.IsOpen = LayoutPopup.IsOpen = false;
        IKeys? sink = null;
        if (send)
        {
            if (!Dock.Valid(target)) { SelectWindow(); SetCompact(false, false); Status.Text = "请确认目标窗口"; return; }
            var h = target!.Handle;
            if (Dock.IsIconic(h)) Dock.ShowWindow(h, 9);
            if (WindowsKeys.GetForegroundWindow() != h && Dock.SetForegroundWindow(h) && WindowsKeys.GetForegroundWindow() != h)
            {
                // Cross-process focus changes can finish asynchronously. Start on the first confirmed foreground frame.
                var focus = Stopwatch.StartNew();
                busy = true;
                Body.IsEnabled = false;
                try
                {
                    while (WindowsKeys.GetForegroundWindow() != h && focus.ElapsedMilliseconds < 400)
                    {
                        if (closing || (WindowsKeys.GetAsyncKeyState(119) & 0x8000) != 0) return;
                        await Task.Delay(1);
                    }
                }
                finally { busy = false; Body.IsEnabled = true; }
            }
            if (closing || !Dock.Valid(target) || WindowsKeys.GetForegroundWindow() != h)
            {
                SetCompact(false, false);
                Status.Text = "请切到目标窗口后按 F9";
                return;
            }
            sink = new WindowsKeys(target, (KeyMode)Trigger.SelectedIndex);
        }
        var current = player = new Player();
        var keys = Music.Keys(Full); var tempo = Speed.Value; var score = plan;
        playTarget = send ? target : null; manualCompact = false; Playing(true); SetCompact(true, false);

        running = Task.Run(() => current.Run(score, keys, tempo, sink));
        string result = await running;
        if (closing) return;
        if (sink is WindowsKeys original && original.Recheck.Count > 0) pending.Add(original);
        player = null; playTarget = null; Playing(false); SetCompact(manualCompact, false);
        Status.Text = result; Status.ToolTip = result;
    }
    static readonly string[] names = { "C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B" };
    void Paint(Player p, double t)
    {
        string notes = p.Pause ? "" : string.Join(" ", Enumerable.Range(48, 36).Where(k => p.Active[k] > 0).Select(k => names[k % 12] + (k / 12 - 1)));
        if (previousNotes != notes) { previousNotes = notes; beat = t; Notes.ToolTip = notes; }
        var b = Math.Exp(-(t - beat) / 145);
        Beat.ScaleX = Beat.ScaleY = p.Pause ? 1 : .98 + .09 * b + .02 * Math.Sin(t / 330);
        Notes.Text = notes.Length == 0 ? "—" : notes; Notes.FontSize = (notes.Length > 12 ? 11 : 14) + b * 2;
        for (int i = 0; i < 7; i++) ((Border)Bars.Children[i]).Height = p.Pause ? 6 : 5 + (notes.Length == 0 ? 4 : 15 + 7 * b) * (.5 + .5 * Math.Sin(t / 88 + i * 1.3));
        double progress = Math.Clamp(p.Position / plan[^1].Time, 0, 1);
        Fill.Width = Rail.ActualWidth * progress;
        Counter.Text = $"{(p.Pause ? "已暂停" : p.State)}     {Format(p.Position)} / {Duration.Text}     {(int)(100 * progress)}%";
    }
    void Tick()
    {
        if (closing) return;
        Watch(target);
        // Keep polling even while minimized. Restore only a minimize that we initiated.
        if (IsLoaded && Dock.Valid(target) && Dock.IsIconic(target!.Handle))
        {
            if (!Dock.IsIconic(hwnd))
            {
                if (Topmost) Topmost = false;
                followingMinimize = true;
                Dock.ShowWindow(hwnd, 7); // SW_SHOWMINNOACTIVE
            }
            timer.Interval = TimeSpan.FromMilliseconds(80);
            return;
        }
        if (followingMinimize)
        {
            followingMinimize = false;
            if (Dock.IsIconic(hwnd)) Dock.ShowWindow(hwnd, 4); // SW_SHOWNOACTIVATE
            lastWidth = lastHeight = 0;
        }
        if (Dock.IsIconic(hwnd) || WindowState == WindowState.Minimized) return;
        double t = clock.Elapsed.TotalMilliseconds;
        CheckIdle(t);
        if (player == null && pending.Count > 0 && t >= nextRecovery)
        {
            pending.RemoveAll(item => item.Recover()); nextRecovery = t + 350;
        }
        if (!busy && player == null && t >= nextScan && !Targets.IsDropDownOpen)
        {
            nextScan = t + 2000;
            if (!Dock.Valid(target) && (target != null || Dock.Find() != null)) SelectWindow();
        }
        var fg = WindowsKeys.GetForegroundWindow();
        bool bound = Dock.Valid(target) && !Dock.IsIconic(target!.Handle);
        bool top = bound && (fg == target!.Handle || fg == hwnd) && !busy;
        if (Topmost != top) { Topmost = top; lastWidth = 0; }
        double u = Math.Clamp((t - since) / (compact ? 480 : 410), 0, 1);
        amount = previousSize + ((compact ? 1 : 0) - previousSize) * u * u * u * (u * (6 * u - 15) + 10);
        Panel.Opacity = Math.Clamp(1 - amount * 2.5, 0, 1);
        Panel.Visibility = amount >= .4 ? Visibility.Collapsed : Visibility.Visible;
        Island.Visibility = amount > .4 ? Visibility.Visible : Visibility.Collapsed;
        Island.Opacity = Math.Clamp((amount - .4) / .6, 0, 1);
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        motion = Math.Sin(Math.PI * u) * Math.Abs((compact ? 1 : 0) - previousSize);
        Place(bound && Dock.Bounds(target!.Handle, out var rect) ? rect : null, scale);
        if (!compact && u >= 1 && Panel.VerticalScrollBarVisibility != ScrollBarVisibility.Auto)
            Panel.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        backdrop?.EnsureBelow(lastX, lastY, lastWidth, lastHeight);
        if (player != null) { Paint(player, t); Status.Text = player.State + "  " + Format(player.Position) + " / " + Duration.Text; }
        timer.Interval = TimeSpan.FromMilliseconds(u >= 1 && player == null && (locationHook != 0 || !bound) ? 80 : 12);
    }
}

static class Acrylic
{
    [StructLayout(LayoutKind.Sequential)] struct Policy { public int State, Flags; public uint Tint; public int Id; }
    [StructLayout(LayoutKind.Sequential)] struct Data { public int Attribute; public nint Value; public int Length; }
    [DllImport("user32")] static extern bool SetWindowCompositionAttribute(nint h, ref Data data);
    public static bool Apply(nint h, Border surface)
    {
        if (!SystemParameters.HighContrast)
        {
            var ptr = Marshal.AllocHGlobal(Marshal.SizeOf<Policy>());
            try
            {
                Marshal.StructureToPtr(new Policy { State = 3, Flags = 0, Tint = 0 }, ptr, false);
                var data = new Data { Attribute = 19, Value = ptr, Length = Marshal.SizeOf<Policy>() };
                if (SetWindowCompositionAttribute(h, ref data)) return true;
            }
            catch (EntryPointNotFoundException) { }
            finally { Marshal.FreeHGlobal(ptr); }
        }
        surface.Background = new SolidColorBrush(Color.FromRgb(239, 245, 255)); return false;
    }
}
