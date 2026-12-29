using System.Windows;
using System.Windows.Media;

namespace BudsBar.Controls;

/// <summary>The drop of glass that marks a choice or a level: a color with light on it, which turns clear while it moves or is held.</summary>
internal static class GlassDrop
{
    private static readonly Brush Shine = Frozen(new LinearGradientBrush(
        [new(Color.FromArgb(0x50, 255, 255, 255), 0), new(Color.FromArgb(0x08, 255, 255, 255), 0.45), new(Color.FromArgb(0x1C, 0, 0, 0), 1)], 90));

    private static readonly Pen Rim = Frozen(new Pen(new LinearGradientBrush(
        [new(Color.FromArgb(0xD0, 255, 255, 255), 0), new(Color.FromArgb(0x30, 255, 255, 255), 0.5), new(Color.FromArgb(0x80, 255, 255, 255), 1)], 65), 1.2));

    /// <param name="clearness">0 shows the plain color, 1 almost only the glass.</param>
    public static void Draw(DrawingContext dc, Rect area, double radius, Brush fill, double clearness)
    {
        dc.DrawRoundedRectangle(Faded(fill, 1 - 0.7 * clearness), null, area, radius, radius);
        dc.DrawRoundedRectangle(Shine, null, area, radius, radius);
        area.Inflate(-Rim.Thickness / 2, -Rim.Thickness / 2);
        dc.DrawRoundedRectangle(null, Rim, area, radius - Rim.Thickness / 2, radius - Rim.Thickness / 2);
    }

    /// <summary>A see-through version of a brush. Pushing an opacity would make WPF draw through an extra bitmap.</summary>
    public static Brush Faded(Brush brush, double opacity)
    {
        if (opacity >= 1)
            return brush;
        var faded = brush.Clone();
        faded.Opacity *= opacity;
        faded.Freeze();
        return faded;
    }

    /// <summary>Moves the edges of a shape onto whole pixels, which keeps it sharp while it rests.</summary>
    public static Rect Snap(Visual visual, Rect area)
    {
        var scale = VisualTreeHelper.GetDpi(visual).DpiScaleX;
        return new(new Point(Round(area.Left), Round(area.Top)), new Point(Round(area.Right), Round(area.Bottom)));

        double Round(double edge) => Math.Round(edge * scale, MidpointRounding.AwayFromZero) / scale;
    }

    /// <summary>Grows a shape around its center.</summary>
    public static Rect Stretch(Rect area, double x, double y) =>
        new(area.X - area.Width * (x - 1) / 2, area.Y - area.Height * (y - 1) / 2, area.Width * x, area.Height * y);

    private static T Frozen<T>(T item) where T : Freezable
    {
        item.Freeze();
        return item;
    }
}
