using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace BudsBar.Controls;

/// <summary>
/// Radio buttons side by side in equal cells, with a mark behind the chosen one. When it is fluid the mark is a drop of glass
/// that slides to its new place and can be dragged there.
/// </summary>
public sealed class LensPanel : Panel
{
    private const double DragStart = 4;

    /// <summary>How far the drop may be pulled out over the first and last cell.</summary>
    private const double Give = 0.1;

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(LensPanel), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsFluidProperty = DependencyProperty.Register(
        nameof(IsFluid), typeof(bool), typeof(LensPanel),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((LensPanel)d).Rest()));

    /// <summary>Where the drop is, counted in cells.</summary>
    private readonly Spring _place;

    /// <summary>1 while the drop is held, which lifts it off the panel.</summary>
    private readonly Spring _lift;

    private int _chosen = -1;
    private bool _isHeld, _isDragged;
    private double _pressedAt;

    public LensPanel()
    {
        _place = new Spring(0, OnMoved);
        _lift = new Spring(0, OnMoved) { Response = 0.26, Damping = 0.74 };
        AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnChoice));
        AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnChoice));
    }

    public Brush Fill { get => (Brush)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public bool IsFluid { get => (bool)GetValue(IsFluidProperty); set => SetValue(IsFluidProperty, value); }

    /// <summary>Corner radius of the mark.</summary>
    public double Radius { get; set; } = 10;

    private double CellWidth => ActualWidth / Math.Max(1, InternalChildren.Count);
    private bool IsMoving => IsFluid && (_place.Velocity != 0 || _place.Value != _place.Target || _lift.Value != 0);

    /// <summary>0 at rest, up to 1 when the drop is fast.</summary>
    private double Speed => IsFluid ? Math.Tanh(Math.Abs(_place.Velocity) / 9) : 0;

    private double Clearness => Math.Clamp(Math.Max(0.9 * Speed, _lift.Value), 0, 1);

    protected override Size MeasureOverride(Size available)
    {
        var cells = Math.Max(1, InternalChildren.Count);
        double width = 0, height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new(available.Width / cells, available.Height));
            width = Math.Max(width, child.DesiredSize.Width);
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new(width * cells, height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        var width = size.Width / Math.Max(1, InternalChildren.Count);
        for (var i = 0; i < InternalChildren.Count; i++)
            InternalChildren[i].Arrange(new(i * width, 0, width, size.Height));
        return size;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (_chosen < 0)
            return;
        // At rest it covers the button exactly, whose edges WPF has put on whole pixels.
        var button = InternalChildren[_chosen];
        var area = IsMoving
            ? GlassDrop.Stretch(new(_place.Value * CellWidth, 0, CellWidth, ActualHeight), 1 + 0.2 * Speed + 0.1 * _lift.Value, 1 - 0.08 * Speed + 0.12 * _lift.Value)
            : new Rect((Point)VisualTreeHelper.GetOffset(button), button.RenderSize);
        if (IsFluid)
            GlassDrop.Draw(dc, area, Radius, Fill, Clearness);
        else
            dc.DrawRoundedRectangle(Fill, null, area, Radius, Radius);
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        var x = e.GetPosition(this).X;
        if (!IsFluid || !CaptureMouse())
            return;
        // From here on this panel does what the buttons would do, because a button cannot be dragged.
        e.Handled = true;
        _isHeld = true;
        _isDragged = false;
        _pressedAt = x;
        if (CellAt(_pressedAt) == _chosen)
            _lift.Go(1);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var x = e.GetPosition(this).X;
        if (!_isHeld || CellAt(_pressedAt) != _chosen || (!_isDragged && Math.Abs(x - _pressedAt) < DragStart))
            return;
        _isDragged = true;
        (_place.Response, _place.Damping) = (0.14, 0.9);
        _place.Go(Math.Clamp(x / CellWidth - 0.5, -Give, InternalChildren.Count - 1 + Give));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isHeld)
            return;
        var button = (RadioButton)InternalChildren[CellAt(e.GetPosition(this).X)];
        LetGo();
        button.Focus();
        button.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_isHeld)
            LetGo();
    }

    private int CellAt(double x) => Math.Clamp((int)(x / CellWidth), 0, InternalChildren.Count - 1);

    private void LetGo()
    {
        _isHeld = false;
        ReleaseMouseCapture();
        (_place.Response, _place.Damping) = (0.38, 0.78);
        _lift.Go(0);
        if (_chosen >= 0)
            _place.Go(_chosen);
    }

    /// <summary>A change of mode reaches the buttons one after the other. Only the outcome counts.</summary>
    private void OnChoice(object sender, RoutedEventArgs e) => Dispatcher.BeginInvoke(DispatcherPriority.DataBind, Follow);

    private void Follow()
    {
        var chosen = InternalChildren.Cast<RadioButton>().ToList().FindIndex(b => b.IsChecked == true);
        if (chosen == _chosen)
            return;
        var isNew = _chosen < 0;
        _chosen = chosen;
        if (chosen < 0 || _isHeld)
            InvalidateVisual();
        else if (isNew || !IsFluid || !IsVisible)
            _place.Jump(chosen);
        else
            _place.Go(chosen);
    }

    private void Rest()
    {
        _lift.Jump(0);
        _place.Jump(Math.Max(0, _chosen));
    }

    private void OnMoved()
    {
        InvalidateVisual();
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var button = (RadioButton)InternalChildren[i];
            var closeness = Math.Max(0, 1 - Math.Abs(_place.Value - i));
            if (IsMoving && (closeness > 0 || button.IsChecked == true))
            {
                Blend(button, closeness);
            }
            else
            {
                // Out of reach of the drop the button looks after itself, and costs nothing.
                button.ClearValue(Control.ForegroundProperty);
                button.ClearValue(RenderTransformProperty);
            }
        }
    }

    /// <summary>Magnifies the button under the drop and keeps it readable on whatever the drop looks like right now.</summary>
    private void Blend(RadioButton button, double closeness)
    {
        var size = 1 + closeness * (0.05 * Speed + 0.13 * _lift.Value);
        button.RenderTransformOrigin = new(0.5, 0.5);
        button.RenderTransform = new ScaleTransform(size, size);

        var onGlass = Mix(ColorOf("Muted"), Colors.White, closeness * Clearness);
        var brush = new SolidColorBrush(Mix(onGlass, ColorOf("PanelBrush"), closeness * (1 - Math.Min(1, 1.35 * Clearness))));
        brush.Freeze();
        button.Foreground = brush;
    }

    private Color ColorOf(string brush) => ((SolidColorBrush)FindResource(brush)).Color;

    private static Color Mix(Color from, Color to, double share) => Color.Add(Color.Multiply(from, 1 - (float)share), Color.Multiply(to, (float)share));
}
