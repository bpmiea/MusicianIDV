using MusicianIDV;
void Check(bool result, string label) { if (!result) throw new Exception(label); Console.WriteLine("PASS " + label); }
var sample = Music.Sample();
Console.WriteLine($"Sample: {sample.Length} notes, {sample.Max(n => n.End) / 1000:F1}s");
Check(Music.Plan(sample.Where(n => !n.Drum), false, 0, true, false).Length > 0, "embedded sample");
Tone[] mix = [new(60, 0, 600, 80, 1), new(62, 0, 900, 90, 2), new(67, 0, 400, 70, 4), new(69, 300, 700, 90, 4), new(49, 0, 100, 60, 4, true)];
Cue[] Mix(bool full, bool ignore, params int[] tracks) =>
    Music.Plan(Music.SelectTracks(mix, tracks.ToHashSet(), ignore), full, 0, true, false);
foreach (bool full in new[] { false, true })
{
    var combined = Mix(full, true, 1, 4);
    Check(combined.Where(c => c.Volume > 0).Select(c => c.Pitch).Order().SequenceEqual(new[] { 60, 67, 69 }), $"nonadjacent tracks {full}");
    Check(combined.Count(c => c.Time == 0) == 2 && combined.Last().Time == 700, "chord and selected duration");
    Check(Mix(full, false, 1, 4).Length == 8, "optional drums");
    Check(Mix(full, false).Length == 0, "empty selection");
    Check(Mix(full, true, 2).Length == 2, "solo");
}
var all = Enumerable.Range(48, 36).Select(x => new Tone(x, x * 100, x * 100 + 60, 90, 1)).ToArray();
string Map(bool full, bool skip) => string.Concat(Music.Plan(all, full, 0, true, skip).Where(e => e.Volume > 0).Select(e => Music.Keys(full)[e.Pitch - 48]));
Check(Map(false, true) == "ZXCVBNMASDFGHJQWERTYU", "21 keys");
Check(Map(true, true) == ",L.;/I9O0P-[ZSXDCVGBHNJMQ2W3ER5T6Y7U", "36 keys");
Check(Map(false, false).StartsWith("ZZXXCVVBBNNM"), "round down");
Check(Music.Plan(all, true, 12, false, false).Length == 48, "transpose and skip");
Check(Music.Plan(all, true, -24, true, false)[0].Pitch == 48, "fold");
var bytes = Convert.FromHexString("4D546864000000060001000201E04D54726B0000001300FF510307A1208360FF51030F424000FF2F004D54726B0000001300903C640040648740803C0000400000FF2F00");
File.WriteAllBytes("Tempo.mid", bytes);
var notes = Music.Read("Tempo.mid");
Check(notes.Length == 2 && notes.All(n => n.End == 1500 && n.Track == 2), "tempo map, running status and chord");
var events = Music.Plan(notes, true, 0, true, false);
var folder = Directory.CreateTempSubdirectory("MusicianIDV-check-");
try
{
    var sub = folder.CreateSubdirectory("nested");
    File.WriteAllBytes(Path.Combine(folder.FullName, "song.MID"), bytes);
    File.WriteAllBytes(Path.Combine(sub.FullName, "song.MID"), bytes);
    File.WriteAllBytes(Path.Combine(sub.FullName, "other.mIdi"), bytes);
    File.WriteAllBytes(Path.Combine(sub.FullName, "wrong.mid.txt"), bytes);
    var library = MidiLibrary.Scan(folder.FullName);
    Check(library.Length == 3 && library.Select(item => item.Label).Distinct().Count() == 3, "nested library and duplicate names");
    Check(library.All(item => Music.Read(item.Path!).Length == 2), "library paths");
}
finally { folder.Delete(true); }
var sink = new Fake();
var ledger = new HeldKeys(sink);
ledger.Press(65); ledger.Press(68); sink.Fail = 2; ledger.Flush();
Check(sink.Keys.Count == 0 && ledger.Count == 0 && sink.Tries == 4, "release retry after two failures");
ledger.Press(65); sink.Fail = 9; ledger.Flush();
Check(ledger.Warning && ledger.Count == 1, "persistent error reported");
var overlap = new Cue[] { new(0, 60, 90), new(0, 60, 91), new(8, 60, 78), new(15, 60, 0), new(20, 60, 0), new(32, 60, 0) };
sink = new Fake();
var elapsed = System.Diagnostics.Stopwatch.StartNew();
new Player().Run(overlap, Music.Keys(false), 1, sink);
Check(elapsed.ElapsedMilliseconds < 1000, "no countdown");
Check(sink.Keys.Count == 0 && sink.Tries == 2 && sink.Presses == 2, "overlap and retrigger");
foreach (string mode in new[] { "stop", "lost", "partial" })
{
    var p = new Player();
    sink = new Fake();
    sink.Pressed = () =>
    {
        if (mode == "stop") p.Stop = true;
        if (mode == "lost") sink.Focused = false;
        if (mode == "partial") sink.Block = true;
    };
    var status = p.Run(events, Music.Keys(true), 1, sink);
    Check(sink.Keys.Count == 0 && sink.Presses == 1 && sink.Tries == 1 && p.Active.Sum() == 0 && (mode != "lost" || sink.Posts == 1), mode);
}
foreach (bool resume in new[] { true, false })
{
    var p = new Player(); var keys = new Fake();
    var job = Task.Run(() => p.Run(events, Music.Keys(true), 1, keys));
    Check(SpinWait.SpinUntil(() => p.Position >= 80, 2000), "playing");
    p.Pause = true;
    Check(SpinWait.SpinUntil(() => p.State == "已暂停", 1000) && keys.Keys.Count == 0, "pause releases chord");
    var frozen = p.Position; Thread.Sleep(180);
    Check(p.Position == frozen, "clock frozen");
    if (resume)
    {
        p.Pause = false;
        Check(SpinWait.SpinUntil(() => p.Position >= frozen + 35, 1000) && keys.Presses == 4 && p.Position < frozen + 160, "resume sustained chord without jump");
    }
    p.Stop = true;
    Check(job.Wait(1000) && keys.Keys.Count == 0, "stop clears keys");
}
class Fake : IKeys
{
    public bool Focused { get; set; } = true;
    public HashSet<int> Keys = [];
    public int Fail, Tries, Presses, Posts;
    public Action? Pressed;
    public bool Block;
    public bool Send(int vk, bool up)
    {
        if (up) { Tries++; if (Fail-- > 0) return false; Keys.Remove(vk); }
        else { if (Block) return false; Presses++; Keys.Add(vk); Pressed?.Invoke(); }
        return true;
    }
    public bool NotifyOriginal(int vk) { Posts++; return true; }
}
