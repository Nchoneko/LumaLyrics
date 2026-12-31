using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;

partial class Luma
{
    int Anchor
    {
        get
        {
            int a = N("align", 0);
            return B("rotate") && a == 0 ? 1 : a;
        }
    }

    double Pivot(double width)
    {
        return Anchor == 1 ? 30 : Anchor == 2 ? width - 30 : width / 2;
    }

    double Fan(double distance)
    {
        return B("rotate") ? Math.Sign(distance) * Math.Min(28, Math.Abs(distance) * N("fan", 3)) * (Anchor == 2 ? -1 : 1) : 0;
    }

    bool UniformSweep
    {
        get
        {
            return !B("plain") && N("simulate", 1) != 0;
        }
    }

    sealed class Piece
    {
        public FormattedText text;
        public double from, to;
    }

    readonly Dictionary<Tuple<FormattedText, double>, List<Piece>> wraps = new Dictionary<Tuple<FormattedText, double>, List<Piece>>();
    List<Piece> BreakText(string str, double limit)
    {
        var full = Label(str, size);
        var key = Tuple.Create(full, limit);
        List<Piece> pieces;
        if (wraps.TryGetValue(key, out pieces))
            return pieces;
        pieces = new List<Piece>();
        int[] stops = StringInfo.ParseCombiningCharacters(str).Concat(new[] { str.Length }).ToArray();
        int at = 0;
        double last = 0;
        while (at < stops.Length - 1)
        {
            int lo = at + 1, hi = stops.Length - 1;
            while (lo < hi)
            {
                int m = (lo + hi + 1) / 2;
                if (Label(str.Substring(stops[at], stops[m] - stops[at]), size).WidthIncludingTrailingWhitespace <= limit)
                    lo = m;
                else
                    hi = m - 1;
            }

            if (lo < stops.Length - 1)
            {
                int cut = lo;
                while (cut > at + 1 && char.IsLetterOrDigit(str[stops[cut]]) && str[stops[cut]] < 128 && char.IsLetterOrDigit(str[stops[cut] - 1]) && str[stops[cut] - 1] < 128)
                    cut--;
                if (cut > at + 1)
                    lo = cut;
                if (lo > at + 1 && "，。！？、；：）】,.!?".IndexOf(str[stops[lo]]) >= 0)
                    lo--;
            }

            int end = stops[lo];
            double next = Label(str.Substring(0, end), size).WidthIncludingTrailingWhitespace;
            string part = str.Substring(stops[at], end - stops[at]).TrimEnd();
            if (part != "")
                pieces.Add(new Piece { text = Label(part, size), from = last, to = next });
            at = lo;
            last = next;
        }

        if (pieces.Count == 0)
            pieces.Add(new Piece { text = full, to = full.WidthIncludingTrailingWhitespace });
        if (wraps.Count > 24)
            wraps.Clear();
        wraps[key] = pieces;
        return pieces;
    }

    IList<Line> wrapSource;
    Tuple<double, int, string, int, int, int, int> wrapMetrics;
    double wrapExtra;
    double LayoutHeight(IList<Line> sourceLines, double width, int count, bool bilingual)
    {
        double extra = 0;
        if (N("fit", 0) == 2)
        {
            double limit = Math.Max(1, width - 60) * 100 / N("scale", 100);
            var metrics = Tuple.Create(limit, size, font, N("weight", 700), gap, N("scale", 100), sourceLines.Count);
            if (sourceLines == wrapSource && metrics.Equals(wrapMetrics))
                extra = wrapExtra;
            else
            {
                foreach (var l in sourceLines)
                {
                    if (string.IsNullOrWhiteSpace(l.s) || Label(l.s, size).WidthIncludingTrailingWhitespace <= limit)
                        continue;
                    var parts = BreakText(l.s, limit);
                    extra = Math.Max(extra, parts.Sum(p => p.text.Height) * N("scale", 100) / 100.0 - Step + gap);
                    if (extra >= 3 * Step)
                        break;
                }
                wrapExtra = extra;
                wrapMetrics = metrics;
                wrapSource = sourceLines;
            }
        }

        if (count % 2 == 0 && N("vertical", 0) == 0)
            extra += Step;
        if (B("translate") && bilingual)
            extra += count * size * .74;
        if (B("rotate") && count > 1)
            extra += Math.Min(1.5 * Step, Math.Abs(Math.Sin(Fan(1) * Math.PI / 180)) * width);
        return count * Step + 18 + Math.Min(extra, 4 * Step + count * size * .74);
    }

    sealed class RowBox
    {
        public string text, tr;
        public Line active;
        public double y, h, scale, dist, alpha, subSize, mainHeight;
        public List<Piece> parts;
    }

    void DrawBox(DrawingContext dc, RowBox r, double width, double t, bool sample)
    {
        double y = r.y - r.h / 2;
        if (r.parts != null)
        {
            var full = Label(r.text, size);
            double progress = sample ? (B("plain") ? 0 : full.WidthIncludingTrailingWhitespace * .54) : Progress(r.active, r.text, size, full, t);
            foreach (var part in r.parts)
            {
                var ft = part.text;
                double w = ft.WidthIncludingTrailingWhitespace;
                double x = Aligned(width, w * r.scale, 30);
                double filled = w * Math.Min(1, Math.Max(0, (progress - part.from) / Math.Max(.001, part.to - part.from)));
                dc.PushTransform(new TranslateTransform(x, y));
                dc.PushTransform(new ScaleTransform(r.scale, r.scale));
                Geometry shape;
                if (!shapes.TryGetValue(ft, out shape))
                {
                    if (shapes.Count > 128)
                        shapes.Clear();
                    shape = ft.BuildGeometry(new Point());
                    shape.Freeze();
                    shapes[ft] = shape;
                }

                PaintGlyph(dc, shape, true, filled, ft.Height);
                dc.Pop();
                dc.Pop();
                y += r.scale * ft.Height;
            }
        }
        else
        {
            double cy = y + r.mainHeight / 2;
            dc.PushTransform(new ScaleTransform(r.scale, r.scale, Pivot(width), cy));
            Draw(dc, r.text, size, cy, r.active, t, width, sample);
            dc.Pop();
            y += r.mainHeight;
        }

        if (r.tr != "")
        {
            double cy = y + r.subSize * Label(r.tr, size).Height * .5 + 2;
            dc.PushTransform(new ScaleTransform(r.subSize, r.subSize, Pivot(width), cy));
            dc.PushOpacity(.86);
            Draw(dc, r.tr, size, cy, null, t, width, sample);
            dc.Pop();
            dc.Pop();
        }
    }

    // Opacity and rotation are applied by the caller, outside the cached row.
    readonly Dictionary<Tuple<string,string,double,double,double,double,double>, Tuple<BitmapSource,Rect>> softRows =
        new Dictionary<Tuple<string,string,double,double,double,double,double>, Tuple<BitmapSource,Rect>>();
    int softPixels;
    int softLine = int.MinValue;
    bool CachedRow(DrawingContext dc, RowBox row, double width, double blur)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var id = Tuple.Create(row.text, row.tr, width, row.scale, row.subSize, blur, dpi);
        Tuple<BitmapSource,Rect> tile;
        if (!softRows.TryGetValue(id, out tile))
        {
            var content = new DrawingVisual();
            using (var c = content.RenderOpen())
            {
                c.PushTransform(new TranslateTransform(0, -row.y));
                DrawBox(c, row, width, 0, false);
                c.Pop();
            }
            var area = content.ContentBounds;
            if (area.IsEmpty) return true;
            area.Inflate(blur * 2 + 2, blur * 2 + 2);
            int w = (int)Math.Ceiling(area.Width * dpi), h = (int)Math.Ceiling(area.Height * dpi);
            if (w < 1 || h < 1 || w > 8192 || (long)w * h > 800000) return false;
            if (softPixels + w * h > 4000000 || softRows.Count >= 36) return false;
            content.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = blur };
            content.Offset = new Vector(-area.X, -area.Y);
            var root = new DrawingVisual();
            root.Children.Add(content);
            var bmp = new RenderTargetBitmap(w, h, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32);
            bmp.Render(root);
            bmp.Freeze();
            tile = Tuple.Create<BitmapSource,Rect>(bmp, new Rect(area.X, area.Y, w / dpi, h / dpi));
            softRows[id] = tile;
            softPixels += w * h;
        }
        Rect dest = tile.Item2;
        dest.Offset(0, row.y);
        dc.DrawImage(tile.Item1, dest);
        return true;
    }

    void ComposeRows(DrawingContext dc, IList<Line> list, int i, double t, double offset, double width, double height, int count, bool sample)
    {
        if (!sample && i != softLine)
        {
            softLine = i;
            softRows.Clear();
            softPixels = 0;
        }
        int v = N("vertical", 0), before = v == 1 ? 0 : v == 2 ? count - 1 : (count - 1) / 2;
        double space = width - 60;
        bool fan = B("rotate"), titleLine = !sample && ShowTitleRow;
        var boxes = new List<RowBox>();
        for (int j = i - before - 1; j <= i + count - before - 1; j++)
        {
            if (j < -1 || j >= list.Count || j < 0 && (titleLine || demo || sample))
                continue;
            double dist = j - i + offset, fade = Math.Min(1, Math.Min(dist + before + 1, count - before - dist));
            if (fade <= 0)
                continue;
            bool caption = j < 0 || j == 0 && titleLine;
            string str = caption ? Caption : list[j].s;
            if (string.IsNullOrWhiteSpace(str))
                continue;
            bool active = j == i && !caption;
            double focus = Math.Max(0, 1 - Math.Abs(dist));
            double scale = (N("neighbor", 72) + (N("scale", 100) - N("neighbor", 72)) * focus) / 100.0;
            var ft = Label(str, size);
            double w = Math.Max(1, ft.WidthIncludingTrailingWhitespace);
            var r = new RowBox
            {
                text = str,
                tr = "",
                active = active ? list[j] : null,
                dist = dist
            };
            if (j >= 0 && B("translate"))
                r.tr = sample ? (active ? "Light follows every beat" : "") : Translation(list[j]);
            if (!string.IsNullOrWhiteSpace(r.tr))
            {
                var sub = Label(r.tr, size);
                r.subSize = Math.Min(.51, space / Math.Max(1, sub.WidthIncludingTrailingWhitespace));
                r.h = sub.Height * r.subSize + 2;
            }
            else
                r.tr = "";
            int fit = N("fit", 0);
            if (active && fit == 2 && w * N("scale", 100) / 100.0 > space)
            {
                r.parts = BreakText(str, space * 100 / N("scale", 100));
                double natural = r.parts.Sum(p => p.text.Height);
                scale = Math.Min(scale, Math.Max(1, height - 14 - r.h - Math.Min(height * .65, (count - 1) * Step)) / natural);
                r.mainHeight = natural * scale;
            }
            else
            {
                if (!active || fit != 0 || w <= space)
                    scale = Math.Min(scale, space / w);
                else
                    scale = 1;
                r.mainHeight = ft.Height * scale;
            }

            r.h += r.mainHeight;
            r.scale = scale;
            double dim = Math.Max(.12, 1 - N("fade", 11) * .01 * Math.Abs(dist));
            r.alpha = fade * dim * (fan ? .52 + .48 * focus : 1);
            boxes.Add(r);
        }

        if (boxes.Count == 0)
            return;
        var center = boxes.Find(b => b.active != null) ?? boxes.OrderBy(b => Math.Abs(b.dist - offset)).First();
        int mid = boxes.IndexOf(center);
        double start = v == 1 ? 7 + center.h / 2 : v == 2 ? height - 7 - center.h / 2 : height / 2;
        center.y = start + center.dist * Step * (fan ? .72 : 1);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int k = mid + side; k >= 0 && k < boxes.Count; k += side)
            {
                var prev = boxes[k - side];
                var r = boxes[k];
                double delta = Math.Max(Step, (prev.h + r.h) * .5 + gap);
                if (fan)
                    delta = Math.Max((prev.h + r.h) * .47, delta * (prev.tr != "" || r.tr != "" ? .88 : .72));
                r.y = prev.y + side * delta;
            }
        }

        foreach (var r in boxes.OrderByDescending(b => b.active != null ? -1 : Math.Abs(b.dist)))
        {
            double angle = r.active == null ? Fan(r.dist) : 0;
            dc.PushOpacity(r.alpha);
            if (angle != 0)
                dc.PushTransform(new RotateTransform(angle, Pivot(width), r.y));
            double blur = Math.Min(N("maxBlur", 22), Math.Abs(r.dist) * N("blur", fan ? 7 : 0)) * .1;
            if (blur > .05 && r.active == null && !sample && offset == 0 && CachedRow(dc, r, width, blur))
            {
                if (angle != 0) dc.Pop();
                dc.Pop();
                continue;
            }
            if (blur > .05 && r.active == null)
            {
                var layer = new DrawingVisual
                {
                    Effect = new System.Windows.Media.Effects.BlurEffect
                    {
                        Radius = blur
                    }
                };
                using (var c = layer.RenderOpen())
                    DrawBox(c, r, width, t, sample);
                var bounds = layer.ContentBounds;
                if (!bounds.IsEmpty)
                {
                    bounds.Inflate(blur * 2, blur * 2);
                    dc.DrawRectangle(new VisualBrush(layer) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds }, null, bounds);
                }
            }
            else
                DrawBox(dc, r, width, t, sample);
            if (angle != 0)
                dc.Pop();
            dc.Pop();
        }
    }
}
