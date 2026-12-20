using System.Diagnostics;
using System.Runtime.InteropServices;
namespace MusicianIDV;

interface IKeys
{
    bool Focused { get; }
    bool Send(int vk, bool up);
    bool NotifyOriginal(int vk);
}

enum KeyMode { ScanCode, VirtualKey, Legacy, WindowMessage }

sealed class WindowsKeys(Target target, KeyMode mode) : IKeys
{
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Key;
        [FieldOffset(10)] public ushort Scan;
        [FieldOffset(12)] public uint Flags;
    }
    [DllImport("user32")] static extern uint SendInput(uint count, ref Input input, int size);
    [DllImport("user32")] static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);
    [DllImport("user32")] static extern uint MapVirtualKeyW(uint code, uint type);
    [DllImport("user32")] static extern bool PostMessageW(nint hwnd, int msg, nint wParam, nint lParam);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern short GetAsyncKeyState(int key);
    public bool Focused => GetForegroundWindow() == target.Handle;
    static ushort Scan(int vk) => (ushort)MapVirtualKeyW((uint)vk, 0);
    public bool Send(int vk, bool up)
    {
        if (!up && (!Focused || !Dock.Valid(target))) return false;
        ushort scan = Scan(vk);
        uint flags = up ? 2u : 0u;
        switch (mode)
        {
            case KeyMode.WindowMessage:
                if (!Dock.Valid(target)) return up;
                int param = 1 | (scan << 16);
                if (up) param |= unchecked((int)0xc0000000);
                return PostMessageW(target.Handle, up ? 0x101 : 0x100, vk, param);
            case KeyMode.Legacy:
                keybd_event((byte)vk, (byte)scan, flags, 0);
                return true;
            case KeyMode.ScanCode:
                if (scan == 0) return false;
                flags |= 8; // KEYEVENTF_SCANCODE
                vk = 0;
                break;
        }
        Input input = new() { Type = 1, Key = (ushort)vk, Scan = scan, Flags = flags };
        return SendInput(1, ref input, 40) == 1;
    }
    public readonly HashSet<int> Recheck = [];
    public bool NotifyOriginal(int vk)
    {
        if (mode == KeyMode.WindowMessage) return Send(vk, true);
        Recheck.Add(vk);
        return !Dock.Valid(target) ||
        PostMessageW(target.Handle, 0x101, vk, unchecked((int)0xc0000001) | (Scan(vk) << 16));
    }
    // Some applications ignore messages while inactive. Repeat only our own
    // releases when the original window returns, never a currently held key.
    public bool Recover()
    {
        if (!Dock.Valid(target)) return true;
        if (!Focused) return false;
        foreach (int vk in Recheck.ToArray())
        {
            if ((GetAsyncKeyState(vk) & 0x8000) != 0) { Recheck.Remove(vk); continue; }
            if (!Focused) return false;
            if (Send(vk, true)) Recheck.Remove(vk);
        }
        return Recheck.Count == 0;
    }
}

// The physical key ledger is independent of MIDI voice counts.
sealed class HeldKeys(IKeys output)
{
    readonly HashSet<int> down = [];
    public int Count => down.Count;
    public bool Warning { get; private set; }
    public void Press(int vk)
    {
        if (down.Contains(vk)) Release(vk);
        if (!output.Focused || !output.Send(vk, false)) throw new Exception("窗口已切换或按键发送失败");
        down.Add(vk);
    }
    public void Release(int vk)
    {
        if (!down.Contains(vk)) return;
        bool lost = !output.Focused;
        bool sent = output.Send(vk, true);
        if (lost || !output.Focused || !sent)
        {
            if (!output.NotifyOriginal(vk)) Warning = true;
        }
        if (sent) down.Remove(vk);
        else throw new Exception("松键失败，正在重试");
    }
    public void Flush()
    {
        for (int retry = 0; down.Count > 0 && retry < 5; retry++)
        {
            if (retry > 0) Thread.Sleep(8 * retry);
            foreach (int vk in down.ToArray()) try { Release(vk); } catch { }
        }
        if (down.Count > 0) Warning = true;
    }
}

sealed class Player
{
    [DllImport("winmm")] static extern uint midiOutOpen(out nint handle, uint device, nint cb, nint data, uint flags);
    [DllImport("winmm")] static extern uint midiOutShortMsg(nint handle, int msg);
    [DllImport("winmm")] static extern uint midiOutReset(nint handle);
    [DllImport("winmm")] static extern uint midiOutClose(nint handle);
    public volatile bool Stop, Pause;
    public volatile int Position;
    public volatile string State = "";
    public readonly int[] Active = new int[128];
    public static int VK(char key) => key switch { ',' => 188, '.' => 190, '/' => 191, ';' => 186, '-' => 189, '[' => 219, _ => key };
    public string Run(Cue[] plan, string keys, double speed, IKeys? output)
    {
        var held = output == null ? null : new HeldKeys(output);
        nint midi = 0;
        int[] volume = new int[128];
        void Output(int p, int velocity)
        {
            if (velocity > 0) volume[p] = velocity;
            if (held != null)
            {
                int vk = VK(keys[p - 48]);
                if (velocity == 0) held.Release(vk);
                else if (!Stop) held.Press(vk);
            }
            else if (midiOutShortMsg(midi, 0x90 | (p << 8) | (velocity << 16)) != 0) throw new Exception("MIDI 输出失败");
        }
        bool Cancelled() => Stop || (WindowsKeys.GetAsyncKeyState(119) & 0x8000) != 0;
        string Play()
        {
            if (output != null)
            {
                if (!output.Focused) return "目标窗口不在前台，已取消";
            }
            else if (midiOutOpen(out midi, uint.MaxValue, 0, 0, 0) != 0) return "无法打开系统 MIDI 合成器";
            State = output != null ? "正在演奏" : "正在试听";
            var clock = Stopwatch.StartNew();
            var last = Enumerable.Repeat(-1d, 128).ToArray();
            foreach (var e in plan)
            {
                while (true)
                {
                    if (Cancelled()) return "已停止";
                    if (Pause)
                    {
                        clock.Stop();
                        Position = (int)(clock.Elapsed.TotalMilliseconds * speed);
                        held?.Flush();
                        if (held?.Count > 0) return "松键失败";
                        if (midi != 0) midiOutReset(midi);
                        State = "已暂停";
                        while (Pause && !Cancelled()) Thread.Sleep(5);
                        if (Cancelled()) return "已停止";
                        if (output != null && !output.Focused) return "目标窗口不在前台，已停止";
                        for (int key = 48; key < 84; key++)
                            if (Active[key] > 0) Output(key, volume[key]);
                        State = output == null ? "正在试听" : "正在演奏";
                        clock.Start();
                        continue;
                    }
                    if (output != null && !output.Focused) return "窗口已切换，已停止";
                    var t = clock.Elapsed.TotalMilliseconds * speed;
                    Position = (int)t;
                    if (t >= e.Time) break;
                    Thread.Sleep(1);
                }
                int p = e.Pitch;
                if (e.Volume == 0)
                {
                    if (Active[p] == 1) Output(p, 0);
                    Active[p]--;
                }
                else
                {
                    if (Active[p]++ > 0)
                    {
                        if (last[p] == e.Time) continue;
                        Output(p, 0);
                    }
                    last[p] = e.Time; Output(p, e.Volume);
                }
            }
            return "演奏完成";
        }
        string result;
        try { result = Play(); }
        catch (Exception ex) { result = ex.Message; }
        finally
        {
            held?.Flush();
            Array.Clear(Active);
            if (midi != 0) { midiOutReset(midi); midiOutClose(midi); }
        }
        return held?.Warning == true ? "松键未确认，请检查游戏窗口" : result;
    }
}
