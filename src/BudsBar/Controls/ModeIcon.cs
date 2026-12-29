using System.Windows;
using System.Windows.Media;
using BudsBar.Protocol;

namespace BudsBar.Controls;

/// <summary>A listener and how much of the outside reaches them, one drawing per noise mode.</summary>
public sealed class ModeIcon : FrameworkElement
{
    private const double Design = 24;

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(NoiseMode), typeof(ModeIcon), new FrameworkPropertyMetadata(NoiseMode.Off, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = System.Windows.Documents.TextElement.ForegroundProperty.AddOwner(
        typeof(ModeIcon), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Geometry Shoulders = Geometry.Parse("M5.6,20.4 C5.6,16.6 8.2,14.8 12,14.8 C15.8,14.8 18.4,16.6 18.4,20.4 Z");
    private static readonly Geometry Arc = Geometry.Parse("M4.2,13.6 A8.6,8.6 0 1 1 19.8,13.6");

    public NoiseMode Mode { get => (NoiseMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        dc.PushTransform(new ScaleTransform(ActualWidth / Design, ActualHeight / Design));
        if (Mode == NoiseMode.Adaptive)
        {
            // Leaves room for the level bars on the right.
            dc.PushTransform(new TranslateTransform(-3, 0));
            DrawPerson(dc);
            dc.Pop();
            var bar = Pen(1.7);
            dc.DrawLine(bar, new(17.4, 11.4), new(17.4, 15));
            dc.DrawLine(bar, new(20, 7.6), new(20, 18.8));
            dc.DrawLine(bar, new(22.6, 10.4), new(22.6, 16));
        }
        else
        {
            DrawPerson(dc);
            if (Mode == NoiseMode.Ambient)
                dc.DrawGeometry(null, Pen(1.9, new DashStyle([0, 1.95], 0)), Arc);
            if (Mode == NoiseMode.Anc)
                dc.DrawGeometry(null, Pen(1.8), Arc);
        }
        dc.Pop();
    }

    private void DrawPerson(DrawingContext dc)
    {
        dc.DrawEllipse(Foreground, null, new(12, 10.4), 3, 3);
        dc.DrawGeometry(Foreground, null, Shoulders);
    }

    private Pen Pen(double thickness, DashStyle? dash = null) => new(Foreground, thickness)
    {
        StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, DashCap = PenLineCap.Round, DashStyle = dash ?? DashStyles.Solid,
    };
}
