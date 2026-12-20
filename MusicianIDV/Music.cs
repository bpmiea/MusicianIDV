using System.IO;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace MusicianIDV;
record Tone(int Pitch, double Start, double End, int Volume, int Track, bool Drum = false, string? TrackName = null);
record Cue(double Time, int Pitch, int Volume);
static class Music
{
    public const string Degrees = "1♯2♯34♯5♯6♯7";
    public static string Keys(bool full) => full ? ",L.;/I9O0P-[ZSXDCVGBHNJMQ2W3ER5T6Y7U" : "Z X CV B N MA S DF G H JQ W ER T Y U";
    public static Tone[] Read(string path) => Parse(MidiFile.Read(path));
    static Tone[] Parse(MidiFile file)
    {
        if (file.OriginalFormat == MidiFileFormat.MultiSequence) throw new InvalidDataException("不支持独立序列 MIDI，建议导出为格式 0 或 1。");
        var map = file.GetTempoMap();
        double Ms(long tick) => TimeConverter.ConvertTo<MetricTimeSpan>(tick, map).TotalMicroseconds / 1000d;
        return file.GetTrackChunks().SelectMany((track, i) =>
        {
            string? name = track.Events.OfType<SequenceTrackNameEvent>().FirstOrDefault()?.Text?.Trim();
            return track.GetNotes().Select(n => new Tone(n.NoteNumber, Ms(n.Time), Ms(n.Time + n.Length),
                n.Velocity, i + 1, n.Channel == 9, name));
        }).ToArray();
    }

    public static IEnumerable<Tone> SelectTracks(IEnumerable<Tone> notes, IReadOnlySet<int> selected, bool ignoreDrums)
        => notes.Where(n => selected.Contains(n.Track) && (!ignoreDrums || !n.Drum));
    public static Tone[] Sample()
    {
        using var stream = typeof(Music).Assembly.GetManifestResourceStream("Sample.mid")
            ?? throw new InvalidDataException("找不到内置示例曲");
        return Parse(MidiFile.Read(stream));
    }
    public static Cue[] Plan(IEnumerable<Tone> notes, bool full, int shift, bool fold, bool skip)
    {
        List<Cue> events = new();
        foreach (var n in notes)
        {
            int p = n.Pitch + shift;
            if (!fold && (p < 48 || p > 83)) continue;
            while (p < 48) p += 12;
            while (p > 83) p -= 12;
            if (Keys(full)[p - 48] == ' ') { if (skip) continue; p--; }
            events.Add(new(n.Start, p, n.Volume));
            events.Add(new(Math.Max(n.Start + 35, n.End), p, 0));
        }
        return events.OrderBy(e => e.Time).ThenBy(e => e.Volume).ToArray();
    }
}
record SongEntry(string Label, string? Path);

static class MidiLibrary
{
    public static SongEntry[] Scan(string root)
    {
        var opts = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        return Directory.EnumerateFiles(root, "*", opts)
            .Where(p => Path.GetExtension(p).Equals(".mid", StringComparison.OrdinalIgnoreCase) ||
                        Path.GetExtension(p).Equals(".midi", StringComparison.OrdinalIgnoreCase))
            .Select(p => new SongEntry(Path.GetRelativePath(root, p), p))
            .OrderBy(entry => entry.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}
