using System.Text.Json;
using BudsBar.Controls;

namespace BudsBar.Tests;

public class ThemeTests
{
    [Fact]
    public void Settings_from_before_the_themes_stay_solid_and_keep_their_transparency()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"ShowBatteryInTray":true,"Transparency":35}""")!;

        Assert.Equal(PanelTheme.Solid, settings.Theme);
        Assert.Equal(35, settings.Transparency);
        Assert.Equal(50, settings.GlassTransparency);
    }

    [Fact]
    public void Theme_survives_saving()
    {
        var settings = new AppSettings { Theme = PanelTheme.Glass, GlassTransparency = 65 };

        var loaded = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;

        Assert.Equal(PanelTheme.Glass, loaded.Theme);
        Assert.Equal(65, loaded.GlassTransparency);
    }

    [Theory]
    [InlineData(0x000000)]
    [InlineData(0x808080)]
    [InlineData(0xFFFFFF)]
    [InlineData(0xFFFF00)]
    [InlineData(0x00FF00)]
    [InlineData(0x00FFFF)]
    public void Text_stays_readable_on_glass_in_front_of_any_window(int desktop)
    {
        var picture = Picture(desktop);
        picture.SetClarity(1);

        // 7 to 1 is the strictest contrast that the accessibility guidelines ask for.
        Assert.InRange(Contrast(0xF2F0EB, Center(picture)), 7, 21);
    }

    [Theory]
    [InlineData(566)]
    [InlineData(361)]
    public void Glass_is_cut_out_with_round_corners_at_any_height(int height)
    {
        var picture = Picture(0x406080);
        var pixels = new int[picture.Width * picture.Height];
        picture.Paint(pixels, height, height);

        int Alpha(int x, int y) => pixels[y * picture.Width + x] >> 24 & 0xFF;
        Assert.Equal(0, Alpha(0, 0));
        Assert.Equal(0, Alpha(picture.Width - 1, height - 1));
        Assert.Equal(255, Alpha(picture.Width / 2, 1));
        Assert.Equal(255, Alpha(1, height / 2));
    }

    [Fact]
    public void Spring_moves_the_same_at_any_frame_rate()
    {
        var once = Spring.After(0.3, -1, 0, 0.38, 0.78);

        var steps = (Distance: -1.0, Velocity: 0.0);
        for (var i = 0; i < 30; i++)
            steps = Spring.After(0.01, steps.Distance, steps.Velocity, 0.38, 0.78);

        Assert.Equal(once.Distance, steps.Distance, 9);
        Assert.Equal(once.Velocity, steps.Velocity, 9);
    }

    [Theory]
    [InlineData(0.45)]
    [InlineData(1)]
    public void Spring_comes_to_rest(double damping)
    {
        var (distance, velocity) = Spring.After(3, -1, 0, 0.36, damping);

        Assert.Equal(0, distance, 3);
        Assert.Equal(0, velocity, 3);
    }

    /// <summary>A panel in front of a desktop of a single color.</summary>
    private static GlassPicture Picture(int desktop)
    {
        const int width = 360, height = 566;
        var pixels = new int[width * height];
        Array.Fill(pixels, desktop);
        return new GlassPicture(pixels, width, height, 1, 20);
    }

    private static int Center(GlassPicture picture)
    {
        var pixels = new int[picture.Width * picture.Height];
        picture.Paint(pixels, picture.Height, picture.Height);
        return pixels[picture.Height / 2 * picture.Width + picture.Width / 2];
    }

    private static double Contrast(int light, int dark) => (Luminance(light) + 0.05) / (Luminance(dark) + 0.05);

    private static double Luminance(int color)
    {
        return 0.2126 * Linear(color >> 16) + 0.7152 * Linear(color >> 8) + 0.0722 * Linear(color);

        static double Linear(int channel)
        {
            var value = (channel & 0xFF) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
    }
}
