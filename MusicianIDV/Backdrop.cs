using System.Runtime.InteropServices;
using System.Numerics;
namespace MusicianIDV;
sealed class Backdrop
{
    [StructLayout(LayoutKind.Sequential)] struct Options { public int size, thread, apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(Options options, out nint controller);
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int length);
    static nint queue;
    [DllImport("user32", CharSet = CharSet.Unicode)] static extern nint CreateWindowExW(int ex, string cls, string title, uint style, int x, int y, int w, int h, nint owner, nint menu, nint instance, nint param);
    [DllImport("user32")] static extern bool DestroyWindow(nint h);
    readonly nint hwnd;
    readonly nint owner;
    [DllImport("user32")] static extern nint GetWindow(nint h, uint relation);
    [DllImport("user32")] static extern bool IsWindowVisible(nint h);
    public void Place(int x, int y, int w, int h) => Dock.SetWindowPos(hwnd, owner, x, y, w, h, 0x50);
    public void EnsureBelow(int x, int y, int w, int h)
    {
        if (!IsWindowVisible(hwnd) || GetWindow(owner, 2) != hwnd) Place(x, y, w, h);
    }
    public void Hide() => Dock.ShowWindow(hwnd, 0);
    public Backdrop(nint host)
    {
        owner = host;
        hwnd = CreateWindowExW(0x082000A0, "Static", "", 0x80000000, 0, 0, 1, 1, 0, 0, 0, 0);
        if (hwnd == 0) throw new InvalidOperationException();
        try
        {
            int enabled = 1;
            Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(hwnd, 17, ref enabled, 4));
            if (queue == 0) Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new Options { size = 12, thread = 2, apartment = 2 }, out queue));
            Build();
        }
        catch { Close(); throw; }
    }
    // Windows.Foundation.UniversalApiContract, Windows.UI.Composition.
    // Slots include the six IInspectable entries. Each pointer owns one reference.
    readonly Stack<nint> owned = new();
    nint visual, geometry;
    [DllImport("combase", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int WindowsCreateString(string text, int length, out nint result);
    [DllImport("combase")] static extern int WindowsDeleteString(nint value);
    [DllImport("combase")] static extern int RoActivateInstance(nint name, out nint instance);
    nint Own(int hr, nint ptr)
    {
        Marshal.ThrowExceptionForHR(hr);
        if (ptr == 0) throw new InvalidOperationException();
        owned.Push(ptr);
        return ptr;
    }
    nint Query(nint obj, string id)
    {
        var iid = new Guid(id);
        return Own(Marshal.QueryInterface(obj, ref iid, out var ptr), ptr);
    }
    static nint Slot(nint obj, int slot) => Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), slot * IntPtr.Size);
    delegate int Factory(nint obj, out nint result);
    delegate int Attach(nint obj, nint window, int top, out nint target);
    delegate int MakeClip(nint obj, nint shape, out nint clip);
    delegate int SetObject(nint obj, nint value);
    delegate int SetVector(nint obj, Vector2 value);
    static T Method<T>(nint obj, int slot) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(Slot(obj, slot));
    nint Create(nint obj, int slot) => Own(Method<Factory>(obj, slot)(obj, out var value), value);
    static void Put(nint obj, int slot, nint value) => Marshal.ThrowExceptionForHR(Method<SetObject>(obj, slot)(obj, value));
    static void Size(nint obj, int slot, Vector2 value) => Marshal.ThrowExceptionForHR(Method<SetVector>(obj, slot)(obj, value));
    void Build()
    {
        const string name = "Windows.UI.Composition.Compositor";
        Marshal.ThrowExceptionForHR(WindowsCreateString(name, name.Length, out var text));
        nint c;
        try { c = Own(RoActivateInstance(text, out var value), value); }
        finally { WindowsDeleteString(text); }
        var interop = Query(c, "29E691FA-4567-4DCA-B319-D0F207EB6807");
        var desktop = Own(Method<Attach>(interop, 3)(interop, hwnd, 0, out var target), target);
        var sprite = Create(Query(c, "b403ca50-7f8c-4e83-985f-cc45060036d8"), 22); // ICompositor
        visual = Query(sprite, "117e202d-a859-4c89-873b-c2aa566788e3");
        var brush = Create(Query(c, "c9dd8ef0-6eb1-4e3c-a658-675d9c64d4ab"), 6); // ICompositor3
        Put(Query(sprite, "08e05581-1ad1-4f97-9757-402d76e4233b"), 7, Query(brush, "ab0d7608-30c0-40e9-b568-b60a6bd1fb46"));
        var rounded = Create(Query(c, "48ea31ad-7fcd-4076-a79c-90cc4b852c9b"), 20); // ICompositor5
        geometry = Query(rounded, "8770c822-1d50-4b8b-b013-7c9a0e46935f");
        var shape = Query(rounded, "e985217c-6a17-4207-abd8-5fd3dd612a9d");
        var c6 = Query(c, "7a38b2bd-cec8-4eeb-830f-d8d07aedebc3");
        var clip = Own(Method<MakeClip>(c6, 7)(c6, shape, out var region), region);
        Put(visual, 15, Query(clip, "1ccd2a52-cfc7-4ace-9983-146bb8eb6a3c"));
        Put(Query(desktop, "a1bea8ba-d726-4663-8129-6b5e7927ffa6"), 7, visual);
    }
    public void Close()
    {
        while (owned.TryPop(out var obj)) Marshal.Release(obj);
        DestroyWindow(hwnd);
    }
    public void Resize(int w, int h, float radius)
    {
        Size(visual, 36, new Vector2(w, h));
        Size(geometry, 11, new Vector2(w, h));
        Size(geometry, 7, new Vector2(radius));
    }
}
