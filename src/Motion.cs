using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Controls.Primitives;

partial class Luma
{
    static DoubleAnimation Tween(double from, double to, int ms)
    {
        return new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(ms))
        {
            EasingFunction = new CubicEase
            {
                EasingMode = EasingMode.EaseOut
            },
            FillBehavior = FillBehavior.Stop
        };
    }

    static void Appear(UIElement element, int direction, int order)
    {
        var move = new TranslateTransform();
        element.RenderTransform = move;
        int delay = order * 28;
        var slide = Tween(direction * (9 + order * 2), 0, 195);
        var fade = Tween(.20, 1, 160);
        // Keep the initial keyframe until each successive card starts moving.
        var progress = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop
        };
        progress.KeyFrames.Add(new DiscreteDoubleKeyFrame(.2, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        progress.KeyFrames.Add(new LinearDoubleKeyFrame(.2, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        progress.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + 160)), fade.EasingFunction));
        element.BeginAnimation(UIElement.OpacityProperty, progress);
        var offset = new DoubleAnimationUsingKeyFrames
        {
            FillBehavior = FillBehavior.Stop
        };
        offset.KeyFrames.Add(new DiscreteDoubleKeyFrame(slide.From.Value, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        offset.KeyFrames.Add(new LinearDoubleKeyFrame(slide.From.Value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
        offset.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + 195)), slide.EasingFunction));
        move.BeginAnimation(TranslateTransform.YProperty, offset);
    }

    static void ScaleTo(ScaleTransform transform, double target, int ms)
    {
        double start = transform.ScaleX;
        transform.ScaleX = transform.ScaleY = target;
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, Tween(start, target, ms));
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, Tween(start, target, ms));
    }

    static void AddMotion(Window w, ListBox nav)
    {
        var marker = (Border)w.FindName("SelectedMark");
        var host = (Grid)w.FindName("NavHost");
        var shift = new TranslateTransform();
        marker.RenderTransform = shift;
        int last = -1;
        Action show = () =>
        {
            int i = nav.SelectedIndex;
            if (i < 0 || !nav.IsLoaded)
                return;
            var item = (ListBoxItem)nav.Items[i];
            var y = item.TranslatePoint(new Point(0, (item.ActualHeight - marker.Height) / 2), host).Y;
            double old = shift.Y;
            shift.Y = y;
            if (SystemParameters.ClientAreaAnimation)
            {
                if (last >= 0)
                    shift.BeginAnimation(TranslateTransform.YProperty, Tween(old, y, 210));
                int direction = i < last ? -1 : 1;
                Appear((UIElement)w.FindName("PageTitle"), direction, 0);
                var body = (StackPanel)w.FindName("Page" + i);
                int order = 0;
                foreach (UIElement block in body.Children)
                    Appear(block, direction, ++order);
            }

            last = i;
        };
        host.SizeChanged += (s, e) =>
        {
            if (!nav.IsLoaded || nav.SelectedIndex != nav.Items.Count - 1) return;
            var footer = (ListBoxItem)nav.SelectedItem;
            shift.BeginAnimation(TranslateTransform.YProperty, null);
            shift.Y = footer.TranslatePoint(new Point(0, (footer.ActualHeight - marker.Height) / 2), host).Y;
        };
        w.Loaded += (s, e) => show();
        nav.SelectionChanged += (s, e) => show();
        if (!SystemParameters.ClientAreaAnimation)
            return;
        // Control templates are created lazily, including controls on initially hidden pages.
        AttachFeedback((DependencyObject)w.Content);
    }

    static void AttachFeedback(DependencyObject root)
    {
        var control = root as FrameworkElement;
        if (control is Button || control is Slider)
        {
            bool slider = control is Slider;
            var scale = new ScaleTransform();
            Action bind = () =>
            {
                FrameworkElement target = control;
                if (slider)
                {
                    var track = ((Slider)control).Template.FindName("PART_Track", control) as Track;
                    if (track == null || track.Thumb == null)
                        return;
                    target = track.Thumb;
                }

                target.RenderTransformOrigin = new Point(.5, .5);
                target.RenderTransform = scale;
            };
            control.Loaded += (s, e) => bind();
            control.MouseEnter += (s, e) => ScaleTo(scale, slider ? 1.18 : 1.035, 140);
            control.MouseLeave += (s, e) => ScaleTo(scale, 1, 145);
            control.PreviewMouseLeftButtonDown += (s, e) => ScaleTo(scale, slider ? .9 : .95, 75);
            control.PreviewMouseLeftButtonUp += (s, e) => ScaleTo(scale, control.IsMouseOver ? (slider ? 1.18 : 1.035) : 1, 155);
            control.LostMouseCapture += (s, e) => ScaleTo(scale, control.IsMouseOver ? (slider ? 1.18 : 1.035) : 1, 140);
        }

        foreach (object child in LogicalTreeHelper.GetChildren(root))
        {
            var next = child as DependencyObject;
            if (next != null)
                AttachFeedback(next);
        }
    }
}
