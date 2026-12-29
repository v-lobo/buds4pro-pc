using System.Windows;
using System.Windows.Media;

namespace BudsBar.Controls;

/// <summary>
/// A soft shadow around a rounded rectangle of its own size. It paints nothing inside the rectangle, so it neither
/// darkens a see-through panel nor has to be composed again when something moves in there, unlike a DropShadowEffect.
/// </summary>
public sealed class PanelShadow : FrameworkElement
{
    private const double Reach = 16;
    private const double Strength = 0.25;

    public double Radius { get; set; }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight, inner = Radius;
        if (width < 2 * inner || height < 2 * inner)
            return;

        // From the panel outwards.
        dc.DrawRectangle(Fade(new(0, 1), new(0, 0)), null, new Rect(inner, -Reach, width - 2 * inner, Reach));
        dc.DrawRectangle(Fade(new(0, 0), new(0, 1)), null, new Rect(inner, height, width - 2 * inner, Reach));
        dc.DrawRectangle(Fade(new(1, 0), new(0, 0)), null, new Rect(-Reach, inner, Reach, height - 2 * inner));
        dc.DrawRectangle(Fade(new(0, 0), new(1, 0)), null, new Rect(width, inner, Reach, height - 2 * inner));

        var size = inner + Reach;
        DrawCorner(dc, new Rect(-Reach, -Reach, size, size), new(1, 1));
        DrawCorner(dc, new Rect(width - inner, -Reach, size, size), new(0, 1));
        DrawCorner(dc, new Rect(-Reach, height - inner, size, size), new(1, 0));
        DrawCorner(dc, new Rect(width - inner, height - inner, size, size), new(0, 0));
    }

    private void DrawCorner(DrawingContext dc, Rect area, Point center)
    {
        var edge = Radius / (Radius + Reach);
        var brush = new RadialGradientBrush(Falloff(edge)) { Center = center, GradientOrigin = center, RadiusX = 1, RadiusY = 1 };
        // Clear up to the rounded edge of the panel. The half pixel hides the seam between the two.
        brush.GradientStops.Insert(0, new(Colors.Transparent, edge - 0.5 / (Radius + Reach)));
        brush.Freeze();
        dc.DrawRectangle(brush, null, area);
    }

    private static LinearGradientBrush Fade(Point from, Point to)
    {
        var brush = new LinearGradientBrush(Falloff(0), from, to);
        brush.Freeze();
        return brush;
    }

    /// <summary>Fades quickly at first and then slowly, like a blur does.</summary>
    private static GradientStopCollection Falloff(double from)
    {
        var stops = new GradientStopCollection();
        for (var i = 0; i <= 4; i++)
        {
            var rest = 1 - i / 4.0;
            stops.Add(new(Color.FromArgb((byte)(255 * Strength * rest * rest), 0, 0, 0), from + (1 - from) * i / 4));
        }
        return stops;
    }
}
