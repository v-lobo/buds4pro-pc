using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using BudsBar.Protocol;

namespace BudsBar.Controls;

/// <summary>
/// The outside sound around the earbuds: it runs in from both sides and reaches the middle in ambient mode,
/// or goes flat before it gets there when noise cancelling is on.
/// </summary>
public sealed class SoundField : FrameworkElement
{
    private const int Lines = 9;
    private const double Step = 5;
    private const double FramesPerSecond = 24;

    public static readonly DependencyProperty ModeProperty = Register(nameof(Mode), NoiseMode.Off);
    public static readonly DependencyProperty LevelProperty = Register(nameof(Level), 1.0);
    public static readonly DependencyProperty IsLiveProperty = Register(nameof(IsLive), false);
    public static readonly DependencyProperty StrokeProperty = Register(nameof(Stroke), Brushes.Gray);

    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Pen[] _pens = new Pen[Lines];
    private (Brush Stroke, bool IsLive, double Width) _penKey;
    private double _last;

    // Eased values, so that switching modes looks like the sound itself changing.
    private double _reach, _strength;

    public SoundField()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromSeconds(1.0 / FramesPerSecond) };
        _timer.Tick += (_, _) => InvalidateVisual();
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    public NoiseMode Mode { get => (NoiseMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }

    /// <summary>Strength of the current mode, 0 to 1.</summary>
    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }

    public bool IsLive { get => (bool)GetValue(IsLiveProperty); set => SetValue(IsLiveProperty, value); }
    public Brush Stroke { get => (Brush)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }

    private static DependencyProperty Register<T>(string name, T value) => DependencyProperty.Register(
        name, typeof(T), typeof(SoundField),
        new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((SoundField)d).UpdateTimer()));

    private void UpdateTimer() => _timer.IsEnabled = IsVisible && IsLive && SystemParameters.ClientAreaAnimation;

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width < 1 || height < 1)
            return;

        var time = _clock.Elapsed.TotalSeconds;
        var (reach, strength) = Target(time);
        var ease = _timer.IsEnabled ? 1 - Math.Exp(-Math.Min(time - _last, 0.1) * 5) : 1;
        _last = time;
        _reach += (reach - _reach) * ease;
        _strength += (strength - _strength) * ease;

        UpdatePens(width);
        for (var line = 0; line < Lines; line++)
            dc.DrawGeometry(null, _pens[line], Wave(OffsetOf(line), line, time, width, height));
    }

    /// <summary>Where a line runs, from -1 at the top to 1 at the bottom.</summary>
    private static double OffsetOf(int line) => (line - (Lines - 1) / 2.0) / ((Lines - 1) / 2.0);

    /// <summary>
    /// The pens fade out at both ends by themselves. An opacity mask would look the same,
    /// but it makes WPF draw every frame through extra bitmaps.
    /// </summary>
    private void UpdatePens(double width)
    {
        var key = (Stroke, IsLive, width);
        if (key == _penKey)
            return;
        _penKey = key;

        var color = (Stroke as SolidColorBrush)?.Color ?? Colors.Gray;
        for (var line = 0; line < Lines; line++)
        {
            var opacity = (0.16 + 0.5 * (1 - Math.Abs(OffsetOf(line)))) * (IsLive ? 1 : 0.35);
            var solid = Color.FromArgb((byte)(255 * opacity), color.R, color.G, color.B);
            var clear = Color.FromArgb(0, color.R, color.G, color.B);
            var fade = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, StartPoint = new(0, 0), EndPoint = new(width, 0),
                GradientStops = { new(clear, 0), new(solid, 0.22), new(solid, 0.78), new(clear, 1) },
            };
            _pens[line] = new Pen(fade, 1.1);
            _pens[line].Freeze();
        }
    }

    /// <summary>How close to the middle the sound gets (0 to 1) and how strong it is.</summary>
    private (double Reach, double Strength) Target(double time) => !IsLive ? (0, 0) : Mode switch
    {
        NoiseMode.Ambient => (1, 0.45 + 0.55 * Level),
        NoiseMode.Anc => (0.42 - 0.3 * Level, 0.9),
        NoiseMode.Adaptive => (0.45 + 0.3 * Math.Sin(time * 0.9), 0.8),
        _ => (0.6, 0.45),
    };

    private StreamGeometry Wave(double offset, int line, double time, double width, double height)
    {
        var geometry = new StreamGeometry();
        using var ctx = geometry.Open();
        for (double x = 0; x <= width + Step; x += Step)
        {
            // About 0 in the middle and 1 at the edges, rounded off so the lines do not kink in the middle.
            var side = (x - width / 2) / (width / 2);
            var distance = Math.Sqrt(side * side + 0.02);
            var gate = SmoothStep(1 - _reach - 0.35, 1 - _reach + 0.15, distance);
            var phase = distance * 15 + time * 3.4 + line * 0.7;
            var ripple = Math.Sin(phase) + 0.45 * Math.Sin(phase * 1.9 + line);
            var spread = offset * height * 0.4 * (0.35 + 0.65 * distance);
            var point = new Point(x, height / 2 + spread + ripple * gate * _strength * height * 0.055);
            if (x == 0)
                ctx.BeginFigure(point, false, false);
            else
                ctx.LineTo(point, true, true);
        }
        geometry.Freeze();
        return geometry;
    }

    private static double SmoothStep(double from, double to, double x)
    {
        var t = Math.Clamp((x - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
