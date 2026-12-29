using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BudsBar.Controls;

/// <summary>
/// The glass of the panel. It takes a picture of what is behind it once, when the panel opens.
/// From then on it is a still image, so an open panel costs no more than one with a solid background.
/// </summary>
public sealed class GlassPane : FrameworkElement
{
    private GlassPicture? _picture;
    private int[] _pixels = [];
    private BitmapSource? _full;
    private WriteableBitmap? _top;
    private double _scale = 1;
    private double _clarity = 0.5;

    // The picture is made for the pixels of the screen. Looking for colors in between would only blur it.
    public GlassPane() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);

    /// <summary>Corner radius.</summary>
    public double Radius { get; set; }

    /// <summary>How much of the desktop comes through, from 0 to 1.</summary>
    public double Clarity
    {
        get => _clarity;
        set
        {
            _clarity = value;
            _picture?.SetClarity(value);
            Develop();
        }
    }

    /// <summary>Takes the picture.</summary>
    /// <param name="window">Window to leave out of it.</param>
    /// <param name="area">Where the panel is when it has its full height, in screen pixels.</param>
    /// <param name="scale">Pixels per WPF unit.</param>
    public void Take(nint window, Int32Rect area, double scale)
    {
        SetWindowDisplayAffinity(window, ExcludeFromCapture);
        var desktop = Capture(area);
        SetWindowDisplayAffinity(window, 0);
        Show(new GlassPicture(desktop, area.Width, area.Height, scale, Radius), scale);
    }

    /// <summary>Gives the memory back until the next picture.</summary>
    public void Release() => (_picture, _pixels, _full, _top) = (null, [], null, null);

    /// <summary>A brush that continues the bottom edge at a horizontal position, for the arrow below it.</summary>
    public Brush BottomBrush(double x)
    {
        var color = _picture?.BottomColor(x * _scale) ?? 0;
        var brush = new SolidColorBrush(Color.FromRgb((byte)(color >> 16), (byte)(color >> 8), (byte)color));
        brush.Freeze();
        return brush;
    }

    internal void Show(GlassPicture picture, double scale)
    {
        (_picture, _scale) = (picture, scale);
        picture.SetClarity(_clarity);
        Develop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_picture is null || _full is null)
            return;
        double width = _picture.Width / _scale, fullHeight = _picture.Height / _scale;
        var height = (int)Math.Round(ActualHeight * _scale);
        var full = new Rect(0, ActualHeight - fullHeight, width, fullHeight);
        if (height >= _picture.Height)
        {
            dc.DrawImage(_full, full);
            return;
        }

        // The sides and the bottom are the same at any height, so a panel that is folding up only needs a new top edge.
        var rows = Math.Min((int)Math.Ceiling(Radius * _scale) + 1, height);
        if (rows < 1)
            return;
        _picture.Paint(_pixels, height, rows);
        if (_top?.PixelHeight != rows)
            _top = new WriteableBitmap(_picture.Width, rows, 96, 96, PixelFormats.Pbgra32, null);
        _top.WritePixels(new Int32Rect(0, 0, _picture.Width, rows), _pixels, _picture.Width * sizeof(int), 0);
        var top = new Rect(0, ActualHeight - height / _scale, width, rows / _scale);
        // One row of overlap, so that no gap can show between the two.
        var seam = top.Bottom - 1 / _scale;
        dc.PushClip(new RectangleGeometry(new Rect(0, seam, width, Math.Max(0, ActualHeight - seam))));
        dc.DrawImage(_full, full);
        dc.Pop();
        dc.DrawImage(_top, top);
    }

    private void Develop()
    {
        if (_picture is null)
            return;
        if (_pixels.Length != _picture.Width * _picture.Height)
            _pixels = new int[_picture.Width * _picture.Height];
        _picture.Paint(_pixels, _picture.Height, _picture.Height);
        _full = BitmapSource.Create(_picture.Width, _picture.Height, 96, 96, PixelFormats.Pbgra32, null, _pixels, _picture.Width * sizeof(int));
        _full.Freeze();
        InvalidateVisual();
    }

    private static int[] Capture(Int32Rect area)
    {
        var pixels = new int[area.Width * area.Height];
        var info = new BitmapInfo { Size = 40, Width = area.Width, Height = -area.Height, Planes = 1, BitsPerPixel = 32 };
        var screen = GetDC(0);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateDIBSection(memory, ref info, 0, out var bits, 0, 0);
        if (bitmap != 0)
        {
            var previous = SelectObject(memory, bitmap);
            BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, SourceCopy);
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            SelectObject(memory, previous);
            DeleteObject(bitmap);
        }
        DeleteDC(memory);
        ReleaseDC(0, screen);
        return pixels;
    }

    private const uint ExcludeFromCapture = 0x11, SourceCopy = 0x00CC0020;

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public int Size, Width, Height;
        public short Planes, BitsPerPixel;
        public int Compression, ImageSize, PixelsPerMeterX, PixelsPerMeterY, ColorsUsed, ColorsImportant, Colors;
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint dc);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint bits, nint section, uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint dc, nint item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint item);

    [DllImport("gdi32.dll")]
    private static extern bool BitBlt(nint target, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);
}
