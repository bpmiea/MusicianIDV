using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MusicianIDV;

public partial class Studio
{
    readonly Dictionary<int, CheckBox> trackBoxes = [];

    void SetupTracks()
    {
        Track.Click += (_, _) => TrackPopup.IsOpen = true;
        TrackPopup.Closed += (_, _) => Touch();
        TrackPopup.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) TrackPopup.IsOpen = false;
        };
        TrackAll.Click += (_, _) => SelectOnly(null);
        TrackNone.Click += (_, _) => SelectOnly(0);
        TrackDone.Click += (_, _) => TrackPopup.IsOpen = false;
    }

    // MIDI tracks use one-based indices. Null selects all and zero clears the list.
    void SelectOnly(int? id)
    {
        foreach (var (number, box) in trackBoxes)
            box.IsChecked = id == null || number == id;
        Refresh();
    }

    void Tracks()
    {
        trackBoxes.Clear();
        TrackRows.Children.Clear();
        TrackScroll.ScrollToTop();
        foreach (var group in song.GroupBy(t => t.Track).OrderBy(g => g.Key))
        {
            int id = group.Key;
            string? name = group.First().TrackName;
            string label = $"音轨 {id}";
            if (!string.IsNullOrWhiteSpace(name)) label += "  " + name;
            int drums = group.Count(t => t.Drum);
            string detail = $"{group.Count()} 个音符";
            if (drums > 0) detail += $" · 含 {drums} 个鼓音";
            var content = new StackPanel();
            content.Children.Add(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = label });
            content.Children.Add(new TextBlock { Text = detail, FontSize = 11, Opacity = .7 });
            var box = new CheckBox
            {
                Content = content,
                IsChecked = true,
                Margin = new Thickness(2, 4, 6, 4),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            box.Click += (_, _) => Refresh();
            trackBoxes.Add(id, box);
            var solo = new Button { Content = "仅此轨", Height = 28, FontSize = 12, Padding = new Thickness(8, 0, 8, 0) };
            solo.Click += (_, _) => SelectOnly(id);
            var row = new DockPanel();
            DockPanel.SetDock(solo, System.Windows.Controls.Dock.Right);
            row.Children.Add(solo);
            row.Children.Add(box);
            TrackRows.Children.Add(row);
        }
    }

    void UpdateTrackSummary(HashSet<int> selected)
    {
        int n = selected.Count;
        int total = trackBoxes.Count;
        string ids = string.Join("、", selected.Order());
        Track.Content = n == 0 ? "未选择音轨  ▾" : n == total ? $"全部音轨 ({total})  ▾" :
            ids.Length <= 11 ? $"音轨 {ids}  ▾" : $"已选 {n} / {total} 轨  ▾";
        Track.ToolTip = n == 0 ? "点击选择音轨" : "已选音轨 " + ids;
        TrackCount.Text = $"已选 {n} / {total} 轨";
        TrackHint.Text = n == 0 ? "请至少选择一条音轨" :
            plan.Length == 0 ? "所选音轨的音符已被过滤" : $"可演奏 {plan.Length / 2} 个音符";
        Stats.Text = $"{n}/{total} 条音轨   /   可演奏 {plan.Length / 2} 个音符";
    }
}
