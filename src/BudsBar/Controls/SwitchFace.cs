using System.Windows;
using System.Windows.Media;

namespace BudsBar.Controls;

/// <summary>What an on/off switch looks like. When it is fluid the knob is elastic.</summary>
public sealed class SwitchFace : FrameworkElement
{
    private const double KnobWidth = 24, KnobHeight = 16, Gap = 3;

    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool?), typeof(SwitchFace), new((d, _) => ((SwitchFace)d).Follow()));

    public static readonly DependencyProperty IsFluidProperty = DependencyProperty.Register(nameof(IsFluid), typeof(bool), typeof(SwitchFace), new(false));

    public static readonly DependencyProperty TrackProperty = RegisterBrush(nameof(Track));
    public static readonly DependencyProperty FillProperty = RegisterBrush(nameof(Fill));
    public static readonly DependencyProperty KnobProperty = RegisterBrush(nameof(Knob));

    private readonly Spring _place;

    public SwitchFace() => _place = new Spring(0, InvalidateVisual);

    public bool? IsOn { get => (bool?)GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public bool IsFluid { get => (bool)GetValue(IsFluidProperty); set => SetValue(IsFluidProperty, value); }
    public Brush Track { get => (Brush)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }
    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush Knob { get => (Brush)GetValue(KnobProperty); set => SetValue(KnobProperty, value); }

    private static DependencyProperty RegisterBrush(string name) => DependencyProperty.Register(
        name, typeof(Brush), typeof(SwitchFace), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override void OnRender(DrawingContext dc)
    {
        var area = new Rect(RenderSize);
        var radius = ActualHeight / 2;
        dc.DrawRoundedRectangle(Track, null, area, radius, radius);
        if (_place.Value > 0)
            dc.DrawRoundedRectangle(GlassDrop.Faded(Fill, _place.Value), null, area, radius, radius);

        var speed = IsFluid ? Math.Tanh(Math.Abs(_place.Velocity) / 9) : 0;
        var knob = new Rect(Gap + _place.Value * (ActualWidth - KnobWidth - 2 * Gap), (ActualHeight - KnobHeight) / 2, KnobWidth, KnobHeight);
        knob = _place.Velocity == 0 ? GlassDrop.Snap(this, knob) : GlassDrop.Stretch(knob, 1 + 0.28 * speed, 1 - 0.12 * speed);
        dc.DrawRoundedRectangle(Knob, null, knob, KnobHeight / 2, KnobHeight / 2);
    }

    private void Follow()
    {
        var place = IsOn == true ? 1 : 0;
        if (!IsVisible)
        {
            _place.Jump(place);
            return;
        }
        (_place.Response, _place.Damping) = IsFluid ? (0.36, 0.68) : (0.2, 1);
        _place.Go(place);
    }
}
