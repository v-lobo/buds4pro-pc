using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace BudsBar.Controls;

/// <summary>
/// The filled part and the thumb of the wide slider this is a part of. When it is fluid the thumb follows the mouse freely
/// and drops into the nearest step once it is let go.
/// </summary>
public sealed class LevelBar : FrameworkElement
{
    public const double ThumbWidth = 20;
    private const double Inset = 1, ThumbRadius = 7, FillRadius = 8;

    public static readonly DependencyProperty LevelProperty = Register(nameof(Level), 0.0, (d, _) => ((LevelBar)d).Follow());
    public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), 1.0, (d, _) => ((LevelBar)d).Follow());
    public static readonly DependencyProperty IsFluidProperty = Register(nameof(IsFluid), false, (d, _) => ((LevelBar)d).Follow());
    public static readonly DependencyProperty FillProperty = Register<Brush>(nameof(Fill), Brushes.Gray, (d, _) => ((LevelBar)d).InvalidateVisual());
    public static readonly DependencyProperty ThumbProperty = Register<Brush>(nameof(Thumb), Brushes.White, (d, _) => ((LevelBar)d).InvalidateVisual());

    /// <summary>Where the thumb is, from 0 to 1.</summary>
    private readonly Spring _place;

    /// <summary>1 while the thumb is held.</summary>
    private readonly Spring _lift;

    private bool _isHeld;

    public LevelBar()
    {
        _place = new Spring(0, InvalidateVisual);
        _lift = new Spring(0, InvalidateVisual) { Response = 0.26, Damping = 0.7 };
        IsHitTestVisible = false;
        Loaded += (_, _) => ListenTo(TemplatedParent as Slider);
    }

    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public double Maximum { get => (double)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public bool IsFluid { get => (bool)GetValue(IsFluidProperty); set => SetValue(IsFluidProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Thumb { get => (Brush)GetValue(ThumbProperty); set => SetValue(ThumbProperty, value); }

    private double Rest => Maximum > 0 ? Level / Maximum : 0;

    private static DependencyProperty Register<T>(string name, T value, PropertyChangedCallback changed) =>
        DependencyProperty.Register(name, typeof(T), typeof(LevelBar), new(value, changed));

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= ThumbWidth)
            return;
        var left = _place.Value * (ActualWidth - ThumbWidth);
        var height = ActualHeight - 2 * Inset;

        // Fades in from the left, and ends out of sight behind the thumb.
        var color = (Fill as SolidColorBrush)?.Color ?? Colors.Gray;
        var fade = new LinearGradientBrush(Color.FromArgb(0x28, color.R, color.G, color.B), Color.FromArgb(0xA0, color.R, color.G, color.B), 0)
        {
            MappingMode = BrushMappingMode.Absolute, StartPoint = new(Inset, 0), EndPoint = new(left + ThumbWidth / 2, 0),
        };
        fade.Freeze();
        dc.DrawRoundedRectangle(fade, null, GlassDrop.Snap(this, new(Inset, Inset, left + ThumbWidth - 3 * Inset, height)), FillRadius, FillRadius);

        var thumb = GlassDrop.Snap(this, new(left + Inset, Inset, ThumbWidth - 2 * Inset, height));
        if (!IsFluid)
        {
            dc.DrawRoundedRectangle(Thumb, null, thumb, ThumbRadius, ThumbRadius);
            return;
        }
        var speed = Math.Tanh(Math.Abs(_place.Velocity) / 3.5);
        thumb = GlassDrop.Stretch(thumb, 1 + 0.4 * speed + 0.3 * _lift.Value, 1 - 0.08 * speed + 0.14 * _lift.Value);
        GlassDrop.Draw(dc, thumb, ThumbRadius + _lift.Value, Thumb, Math.Clamp(_lift.Value, 0, 1));
    }

    private void Follow()
    {
        if (_isHeld)
            return;
        (_place.Response, _place.Damping) = (0.34, 0.76);
        if (IsFluid && IsVisible)
            _place.Go(Rest);
        else
            _place.Jump(Rest);
    }

    private void ListenTo(Slider? slider)
    {
        if (slider is null)
            return;
        slider.RemoveHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new DragStartedEventHandler(OnDragStarted));
        slider.RemoveHandler(System.Windows.Controls.Primitives.Thumb.DragDeltaEvent, new DragDeltaEventHandler(OnDrag));
        slider.RemoveHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted));
        slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent, new DragStartedEventHandler(OnDragStarted), true);
        slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragDeltaEvent, new DragDeltaEventHandler(OnDrag), true);
        slider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted), true);
    }

    private void OnDragStarted(object sender, DragStartedEventArgs e)
    {
        if (!IsFluid)
            return;
        _isHeld = true;
        (_place.Response, _place.Damping) = (0.13, 0.9);
        _lift.Go(1);
    }

    private void OnDrag(object sender, DragDeltaEventArgs e)
    {
        if (_isHeld)
            _place.Go(Math.Clamp((Mouse.GetPosition(this).X - ThumbWidth / 2) / (ActualWidth - ThumbWidth), 0, 1));
    }

    private void OnDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _isHeld = false;
        _lift.Go(0);
        Follow();
    }
}
