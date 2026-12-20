using System.IO;
using System.Windows;

using Microsoft.Win32;

namespace MusicianIDV;

public partial class Studio
{
    static string ConfigFolder => Path.GetDirectoryName(TintPath)!;
    static readonly SongEntry Demo = new("歌声与微笑.mid  ·  内置示例", null);
    SongEntry[] librarySongs = [];
    string musicFolder = "";
    int scanVersion;

    static string Preference(string name)
    {
        try { return File.ReadAllText(Path.Combine(ConfigFolder, name)); }
        catch (IOException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
    }

    static void Remember(string name, string value)
    {
        try
        {
            Directory.CreateDirectory(ConfigFolder);
            File.WriteAllText(Path.Combine(ConfigFolder, name), value);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    void SetupLibrary()
    {
        Trigger.ItemsSource = new[] { "扫描码 · SendInput", "虚拟键 · SendInput", "键盘事件 · 兼容", "窗口消息 · PostMessage" };
        Trigger.SelectedIndex = int.TryParse(Preference("trigger.txt"), out int mode) && mode >= 0 && mode < Trigger.Items.Count ? mode : 0;
        Trigger.SelectionChanged += (_, _) => Remember("trigger.txt", Trigger.SelectedIndex.ToString());
        musicFolder = Preference("folder.txt");
        Open.Click += (_, _) =>
        {
            SearchSong.Clear();
            Library.IsOpen = true;
            ScanFolder();
        };
        PickFile.Click += (_, _) => { Library.IsOpen = false; LoadSong(); };
        PickFolder.Click += (_, _) =>
        {
            Library.IsOpen = false;
            busy = true;
            try
            {
                var picker = new OpenFolderDialog { Title = "选择 MIDI 曲库目录", Multiselect = false };
                if (picker.ShowDialog(this) == true)
                {
                    musicFolder = picker.FolderName;
                    Remember("folder.txt", musicFolder);
                    SearchSong.Clear();
                }
            }
            finally { busy = false; Touch(); }
            Library.IsOpen = true;
            ScanFolder();
        };
        Reload.Click += (_, _) => ScanFolder();
        SearchSong.TextChanged += (_, _) => FilterSongs();
        SongList.SelectionChanged += (_, _) =>
        {
            if (!Library.IsOpen || SongList.SelectedItem is not SongEntry entry) return;
            Library.IsOpen = false;
            if (entry.Path != null) LoadSong(entry.Path);
            else
            {
                song = Music.Sample();
                Song.Text = "歌声与微笑.mid";
                Song.ToolTip = null;
                Tracks();
                Refresh();
            }
        };
        Library.Closed += (_, _) => { scanVersion++; Touch(); };
    }

    async void ScanFolder()
    {
        int version = ++scanVersion;
        string folder = musicFolder;
        librarySongs = [];
        FolderName.Text = folder.Length == 0 ? "选择目录以导入 MIDI，包含子目录" : folder;
        FolderName.ToolTip = folder;
        FilterSongs();
        if (folder.Length == 0) return;
        LibraryCount.Text = "扫描中…";
        try
        {
            var entries = await Task.Run(() => MidiLibrary.Scan(folder));
            if (version != scanVersion || closing) return;
            librarySongs = entries;
            FilterSongs();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            if (version != scanVersion || closing) return;
            LibraryCount.Text = "无法读取目录";
            FolderName.Text = "目录不可用，请重新选择";
        }
    }

    void FilterSongs()
    {
        string query = SearchSong.Text.Trim();
        var matches = librarySongs.Where(item => item.Label.Contains(query, StringComparison.OrdinalIgnoreCase)).ToList();
        LibraryCount.Text = $"{matches.Count} / {librarySongs.Length} 首";
        if (Demo.Label.Contains(query, StringComparison.OrdinalIgnoreCase)) matches.Add(Demo);
        SongList.ItemsSource = matches;
        if (matches.Count > 0) SongList.ScrollIntoView(matches[0]);
    }
}
