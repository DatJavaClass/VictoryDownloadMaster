/* File Name: PieChart | Creator: VDM | Associated Files: DownloadWindow | Exposed Vars: Value | Exposed Funcs: None | Desc: One pie per stream. It fills clockwise from the top, 0 to 1. */
using System.Windows;
using System.Windows.Media;

namespace VDM.App;

public sealed class PieChart : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(PieChart), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    protected override void OnRender(DrawingContext pen)
    {
        double r = Math.Min(ActualWidth, ActualHeight) / 2, angle = Math.Clamp(Value, 0, 1) * 2 * Math.PI;
        Point mid = new(ActualWidth / 2, ActualHeight / 2), top = new(mid.X, mid.Y - r), end = new(mid.X + r * Math.Sin(angle), mid.Y - r * Math.Cos(angle));
        Brush fill = (Brush)FindResource("Fill");

        pen.DrawEllipse((Brush)FindResource("Grey"), null, mid, r, r);
        if (Value >= 0.9999) pen.DrawEllipse(fill, null, mid, r, r); // an arc can't close itself
        else if (Value > 0) pen.DrawGeometry(fill, null, new PathGeometry([new PathFigure(mid, [new LineSegment(top, false), new ArcSegment(end, new Size(r, r), 0, angle > Math.PI, SweepDirection.Clockwise, false)], true)]));
    }
}
