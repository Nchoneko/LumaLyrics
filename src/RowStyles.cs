using System;
using System.Windows;
using System.Windows.Controls;
using F = System.Windows.Forms;

partial class Luma
{
    int OtherSize { get { return B("otherOwnSize") ? N("otherSize", size) : size; } }
    int TrSize { get { return N("trSize", Math.Max(9, (int)Math.Round(size * .51))); } }
    int TrOtherSize { get { return B("trOwnSize") ? N("trOtherSize", TrSize) : TrSize; } }
    int TrWeight { get { return N("trWeight", N("weight", 700)); } }
    bool PreviewTranslation
    {
        get { return panel != null && ((ListBox)panel.FindName("StyleTabs")).SelectedIndex == 1; }
    }

    string RowFamily(bool translation, bool active)
    {
        string current = translation ? V("trFont", font) : font;
        if (active || !B(translation ? "trOwnFont" : "otherOwnFont")) return current;
        return V(translation ? "trOtherFont" : "otherFont", current);
    }

    // Interpolate the displayed pixel size without creating a new typeface on every frame.
    double RowScale(bool translation, double focus, bool active)
    {
        bool follow = !translation || B("trFollowScale");
        int current = translation ? TrSize : size;
        int other = translation ? TrOtherSize : OtherSize;
        int primary = follow ? N("scale", 100) : N("trScale", 100);
        int adjacent = follow ? N("neighbor", 72) : N("trNeighbor", 100);
        if (B(follow ? "matchScale" : "trMatchScale")) adjacent = primary;
        return (other * adjacent * (1 - focus) + current * primary * focus) /
            (100.0 * (active ? current : other));
    }

    void FontChoice(string label, string option, bool translation, bool active)
    {
        var row = Row();
        row.Children.Add(new TextBlock { Text = label, Width = 126, VerticalAlignment = VerticalAlignment.Center });
        var pick = Btn(row, "", () =>
        {
            int pixels = translation ? (active ? TrSize : TrOtherSize) : OtherSize;
            int points = Math.Max(7, (int)Math.Round(pixels * .75));
            using (var initial = new System.Drawing.Font(RowFamily(translation, active), points))
            using (var dialog = new F.FontDialog { Font = initial, MinSize = points, MaxSize = points, ShowEffects = false })
                if (dialog.ShowDialog() == F.DialogResult.OK)
                    Put(option, dialog.Font.Name);
        });
        updateType += () =>
        {
            pick.Content = RowFamily(translation, active) + "  ▾";
            row.Visibility = active || B(translation ? "trOwnFont" : "otherOwnFont") ?
                Visibility.Visible : Visibility.Collapsed;
        };
    }

    void AdjacentTypography(bool translation)
    {
        string prefix = translation ? "tr" : "other";
        Flags("!" + prefix + "OwnFont 相邻行同步字体|!" + prefix + "OwnSize 相邻行同步字号");
        FontChoice("相邻行字体", translation ? "trOtherFont" : "otherFont", translation, false);
        var sizes = Range(translation ? "trOtherSize" : "otherSize", "相邻行字号",
            translation ? TrSize : size, translation ? 9 : 16, 68, " px");
        updateType += () => sizes.Visibility = B(prefix + "OwnSize") ? Visibility.Visible : Visibility.Collapsed;
        Note("同步时沿用当前行的基础字体或字号。实际显示大小还受滚动缩放影响。");
    }

    void OpenTranslationStyle(FrameworkElement section)
    {
        ((ListBox)panel.FindName("StyleTabs")).SelectedIndex = 1;
        section.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
            new Action(() => { if (section.IsVisible) section.BringIntoView(); }));
    }

    void TranslationStyle(out FrameworkElement colors, out FrameworkElement scaling)
    {
        StyleCard(1, "译文字体");
        FontChoice("当前行字体", "trFont", true, true);
        Range("trSize", "当前行字号", TrSize, 9, 68, " px");
        Range("trWeight", "译文字重", TrWeight, 100, 900, "", 100);
        AdjacentTypography(true);
        StyleCard(1, "译文颜色");
        colors = group;
        Palette("trCurrent 当前行 #D0DFE6|trOther 相邻行 #D0DFE6");
        Range("trOpacity", "译文不透明度", 86, 5, 100, "%");
        StyleCard(1, "译文滚动缩放");
        scaling = group;
        Flags("trFollowScale 跟随原文缩放");
        var same = Flags("trMatchScale 相邻行同步缩放");
        var current = Range("trScale", "当前行缩放", 100, 45, 160, "%");
        var other = Range("trNeighbor", "相邻行缩放", 100, 45, 160, "%");
        updateType += () =>
        {
            same.Visibility = current.Visibility = B("trFollowScale") ? Visibility.Collapsed : Visibility.Visible;
            other.Visibility = B("trFollowScale") || B("trMatchScale") ? Visibility.Collapsed : Visibility.Visible;
        };
        Note("译文与原文一起换行。过长的译文会缩小以适应词板宽度。");
    }
}
