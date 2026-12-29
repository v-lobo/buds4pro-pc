namespace BudsBar.Controls;

/// <summary>
/// Turns a picture of the desktop into dark frosted glass with a rounded rim that bends what is behind it.
/// Only arithmetic on 32-bit pixels, because this app draws without the GPU.
/// </summary>
public sealed class GlassPicture
{
    /// <summary>Width of the rounded rim, and how far it reaches inwards for what it shows.</summary>
    private const double Bezel = 15, Bend = 30;

    /// <summary>The rim is calculated from a picture shrunk this many times, the frosted middle from a smaller one.</summary>
    private const int RimShrink = 2, FrostShrink = 4;

    private const double FrostRadius = 11;

    private readonly double _scale, _radius;
    private readonly Layer _rimSource, _frostSource;
    private Layer _rim, _frost;

    /// <param name="desktop">What is behind the panel, as 0x00RRGGBB.</param>
    /// <param name="scale">Pixels per WPF unit.</param>
    /// <param name="radius">Corner radius in WPF units.</param>
    public GlassPicture(int[] desktop, int width, int height, double scale, double radius)
    {
        (Width, Height, _scale, _radius) = (width, height, scale, radius * scale);
        var half = new Layer(desktop, width, height).Shrunk(RimShrink);
        _rimSource = half.Blurred(1, 2);
        // Three passes over a box are hard to tell from a Gaussian blur.
        _frostSource = half.Shrunk(FrostShrink / RimShrink).Blurred(Math.Max(1, (int)Math.Round(FrostRadius * scale / FrostShrink)), 3);
        SetClarity(0.5);
    }

    public int Width { get; }
    public int Height { get; }

    /// <summary>
    /// How much of the desktop comes through, from 0 to 1. Its brightness is squeezed into a narrow dark range,
    /// so light text stays readable in front of a white window too.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_rim), nameof(_frost))]
    public void SetClarity(double clarity)
    {
        _rim = _rimSource.Toned(14, 50 + 118 * clarity, 0.4 + 0.56 * clarity);
        _frost = _frostSource.Toned(15, 8 + 56 * clarity, 0.1 + 0.52 * clarity);
    }

    /// <summary>
    /// Paints the first rows of a panel of a given height as premultiplied 0xAARRGGBB.
    /// Lower panels stand on the same bottom edge, like the panel does when it is collapsed.
    /// </summary>
    public void Paint(int[] target, int panelHeight, int rows) => Parallel.For(0, rows, y =>
    {
        for (var x = 0; x < Width; x++)
            target[y * Width + x] = PixelAt(x, y, panelHeight);
    });

    /// <summary>Color of the frosted glass at the bottom edge, as 0x00RRGGBB.</summary>
    public int BottomColor(double x)
    {
        var (red, green, blue) = _frost.At(x / FrostShrink, _frost.Height - 1);
        return Pack(255, red, green, blue) & 0xFFFFFF;
    }

    private int PixelAt(int x, int y, int panelHeight)
    {
        var (depth, nx, ny) = Edge(x + 0.5 - Width / 2.0, y + 0.5 - panelHeight / 2.0, Width / 2.0 - _radius, panelHeight / 2.0 - _radius);
        var opacity = Math.Clamp(depth + 0.5, 0, 1);
        if (opacity == 0)
            return 0;

        double left = x + 0.5, top = y + Height - panelHeight + 0.5;
        var (red, green, blue) = _frost.At(left / FrostShrink - 0.5, top / FrostShrink - 0.5);
        if (depth < Bezel * _scale)
        {
            // The closer to the rim, the steeper the glass and the further it bends. Blue bends a little more than red.
            var steep = 1 - Math.Max(depth, 0) / (Bezel * _scale);
            var bend = Bend * _scale * (1 - Math.Sqrt(1 - 0.98 * steep * steep));
            var clear = steep * steep * (3 - 2 * steep);
            red += (Rim(0.9).Red - red) * clear;
            green += (Rim(1).Green - green) * clear;
            blue += (Rim(1.1).Blue - blue) * clear;

            // Light falls in from the upper left, and less of it leaves at the lower right.
            var facing = -(0.55 * nx + 0.83 * ny);
            var light = facing * facing * (facing > 0 ? 1 : 0.45);
            var line = Math.Clamp(1.35 * _scale - depth, 0, 1) * (0.14 + 0.62 * light);
            var white = Math.Min(1, line + 0.16 * light * steep * steep * steep);
            red += (255 - red) * white;
            green += (255 - green) * white;
            blue += (255 - blue) * white;

            (double Red, double Green, double Blue) Rim(double strength) =>
                _rim.At((left - nx * bend * strength) / RimShrink - 0.5, (top - ny * bend * strength) / RimShrink - 0.5);
        }

        // A little noise keeps the soft gradients from showing steps.
        var noise = (((x * 7 + y * 13) & 15) - 7.5) / 16;
        return Pack(255 * opacity, (red + noise) * opacity, (green + noise) * opacity, (blue + noise) * opacity);
    }

    /// <summary>
    /// How far a point lies inside a rounded rectangle, and which way is out.
    /// The point counts from the center; the straight edges reach that far before the corners begin.
    /// </summary>
    private (double Depth, double X, double Y) Edge(double x, double y, double straightX, double straightY)
    {
        double overX = Math.Abs(x) - straightX, overY = Math.Abs(y) - straightY;
        if (overX > 0 && overY > 0)
        {
            var distance = Math.Sqrt(overX * overX + overY * overY);
            return (_radius - distance, Math.Sign(x) * overX / distance, Math.Sign(y) * overY / distance);
        }
        return overX > overY ? (_radius - overX, Math.Sign(x), 0) : (_radius - overY, 0, Math.Sign(y));
    }

    private static int Pack(double alpha, double red, double green, double blue) =>
        Byte(alpha) << 24 | Byte(red) << 16 | Byte(green) << 8 | Byte(blue);

    private static int Byte(double value) => (int)(Math.Clamp(value, 0, 255) + 0.5);

    /// <summary>A picture without transparency.</summary>
    private sealed class Layer(int[] pixels, int width, int height)
    {
        public int Height => height;

        /// <summary>The color between the four nearest pixels.</summary>
        public (double Red, double Green, double Blue) At(double x, double y)
        {
            x = Math.Clamp(x, 0, width - 1.001);
            y = Math.Clamp(y, 0, height - 1.001);
            int left = (int)x, top = (int)y, i = top * width + left;
            double right = x - left, below = y - top;
            double a = (1 - right) * (1 - below), b = right * (1 - below), c = (1 - right) * below, d = right * below;
            int p = pixels[i], q = pixels[i + 1], r = pixels[i + width], s = pixels[i + width + 1];
            return (Red(p) * a + Red(q) * b + Red(r) * c + Red(s) * d,
                Green(p) * a + Green(q) * b + Green(r) * c + Green(s) * d,
                Blue(p) * a + Blue(q) * b + Blue(r) * c + Blue(s) * d);
        }

        public Layer Shrunk(int times)
        {
            int newWidth = width / times, newHeight = height / times, count = times * times;
            var result = new int[newWidth * newHeight];
            for (var y = 0; y < newHeight; y++)
            {
                for (var x = 0; x < newWidth; x++)
                {
                    int red = 0, green = 0, blue = 0;
                    for (var i = 0; i < count; i++)
                    {
                        var p = pixels[(y * times + i / times) * width + x * times + i % times];
                        (red, green, blue) = (red + Red(p), green + Green(p), blue + Blue(p));
                    }
                    result[y * newWidth + x] = Rgb(red / count, green / count, blue / count);
                }
            }
            return new(result, newWidth, newHeight);
        }

        public Layer Blurred(int radius, int passes)
        {
            var result = this;
            for (var pass = 0; pass < passes; pass++)
                result = result.BlurredAndTurned(radius).BlurredAndTurned(radius);
            return result;
        }

        /// <summary>Blurs along the rows and swaps rows and columns, so doing it twice covers both directions.</summary>
        private Layer BlurredAndTurned(int radius)
        {
            var result = new int[pixels.Length];
            var count = 2 * radius + 1;
            for (var y = 0; y < height; y++)
            {
                int first = y * width, last = first + width - 1, red = 0, green = 0, blue = 0;
                for (var i = -radius; i <= radius; i++)
                    Add(pixels[Math.Clamp(first + i, first, last)], 1);
                for (var x = 0; x < width; x++)
                {
                    result[x * height + y] = Rgb(red / count, green / count, blue / count);
                    // The box moves on by one pixel, so its size does not matter for the time this takes.
                    Add(pixels[Math.Min(first + x + radius + 1, last)], 1);
                    Add(pixels[Math.Max(first + x - radius, first)], -1);
                }

                void Add(int p, int sign) => (red, green, blue) = (red + sign * Red(p), green + sign * Green(p), blue + sign * Blue(p));
            }
            return new(result, height, width);
        }

        /// <summary>Maps black to white onto a range of brightness, and keeps a share of the color.</summary>
        public Layer Toned(double darkest, double range, double color)
        {
            var result = new int[pixels.Length];
            for (var i = 0; i < pixels.Length; i++)
            {
                double red = Red(pixels[i]), green = Green(pixels[i]), blue = Blue(pixels[i]);
                var gray = 0.3 * red + 0.59 * green + 0.11 * blue;
                var toned = darkest + range * gray / 255;
                // More color than this would need a channel below black, and leave vivid colors brighter than the range allows.
                var share = Math.Min(color, toned / Math.Max(1, gray - Math.Min(red, Math.Min(green, blue))));
                result[i] = Pack(0, toned + (red - gray) * share, toned + (green - gray) * share, toned + (blue - gray) * share);
            }
            return new(result, width, height);
        }

        private static int Red(int p) => p >> 16 & 0xFF;
        private static int Green(int p) => p >> 8 & 0xFF;
        private static int Blue(int p) => p & 0xFF;
        private static int Rgb(int red, int green, int blue) => red << 16 | green << 8 | blue;
    }
}
