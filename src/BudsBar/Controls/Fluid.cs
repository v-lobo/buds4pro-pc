using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BudsBar.Controls;

/// <summary>
/// Small motions that can be added to any control. They only run in a theme whose "IsFluid" is true;
/// in the other one everything changes at once.
/// </summary>
public static class Fluid
{
    /// <summary>Makes a control give way under the mouse and spring back.</summary>
    public static readonly DependencyProperty PressProperty = DependencyProperty.RegisterAttached("Press", typeof(bool), typeof(Fluid), new(false, OnPressChanged));

    /// <summary>Text of a TextBlock whose old value leaves on one side while the new one comes in from the other.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(Fluid), new("", OnTextChanged));

    /// <summary>The point a list grows out of when it opens, as a share of its size.</summary>
    public static readonly DependencyProperty GrowFromProperty = DependencyProperty.RegisterAttached("GrowFrom", typeof(Point?), typeof(Fluid), new(null, OnGrowFromChanged));

    private static readonly DependencyProperty SpringProperty = DependencyProperty.RegisterAttached("Spring", typeof(Spring), typeof(Fluid));

    private static readonly SpringEase Bounce = new() { Response = 0.75, Damping = 0.78 };
    private static readonly IEasingFunction Leave = new QuadraticEase { EasingMode = EasingMode.EaseIn };

    public static bool GetPress(DependencyObject d) => (bool)d.GetValue(PressProperty);
    public static void SetPress(DependencyObject d, bool value) => d.SetValue(PressProperty, value);
    public static string GetText(DependencyObject d) => (string)d.GetValue(TextProperty);
    public static void SetText(DependencyObject d, string value) => d.SetValue(TextProperty, value);
    public static Point? GetGrowFrom(DependencyObject d) => (Point?)d.GetValue(GrowFromProperty);
    public static void SetGrowFrom(DependencyObject d, Point? value) => d.SetValue(GrowFromProperty, value);

    private static bool IsOn(FrameworkElement element) =>
        element.IsVisible && SystemParameters.ClientAreaAnimation && element.TryFindResource("IsFluid") is true;

    private static void OnPressChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (Control)d;
        if (e.NewValue is not true)
            return;
        control.PreviewMouseLeftButtonDown += (_, _) =>
        {
            // Clicks in an open list pass through its control too.
            if (IsOn(control) && Face(control) is { IsMouseOver: true })
                Squeeze(control, 0.93, 0.18, 0.9);
        };
        control.PreviewMouseLeftButtonUp += (_, _) => Relax(control);
        control.MouseLeave += (_, _) => Relax(control);
    }

    private static void Relax(Control control)
    {
        if (control.GetValue(SpringProperty) is Spring { Target: not 1 })
            Squeeze(control, 1, 0.36, 0.45);
    }

    private static void Squeeze(Control control, double size, double response, double damping)
    {
        if (control.GetValue(SpringProperty) is not Spring spring)
        {
            var scale = new ScaleTransform();
            spring = new Spring(1, () => scale.ScaleX = scale.ScaleY = ((Spring)control.GetValue(SpringProperty)).Value);
            control.SetValue(SpringProperty, spring);
            // The control may have a transform of its own, like the arrow that turns.
            var face = Face(control)!;
            face.RenderTransformOrigin = new(0.5, 0.5);
            face.RenderTransform = scale;
        }
        (spring.Response, spring.Damping) = (response, damping);
        spring.Go(size);
    }

    private static FrameworkElement? Face(Control control) =>
        VisualTreeHelper.GetChildrenCount(control) > 0 ? VisualTreeHelper.GetChild(control, 0) as FrameworkElement : null;

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var block = (TextBlock)d;
        string from = e.OldValue as string ?? "", to = e.NewValue as string ?? "";
        if (!IsOn(block) || from.Length == 0 || to.Length == 0)
        {
            block.BeginAnimation(UIElement.OpacityProperty, null);
            block.RenderTransform = Transform.Identity;
            block.Text = to;
            return;
        }

        // Going back plays the other way round.
        var side = string.CompareOrdinal(to, from) > 0 ? 1 : -1;
        var place = new TranslateTransform();
        block.RenderTransform = place;
        place.BeginAnimation(TranslateTransform.XProperty, Animation(0, -10 * side, 90, Leave));
        var fade = Animation(1, 0, 90, Leave);
        fade.Completed += (_, _) =>
        {
            // By now the text may have changed again.
            if (block.RenderTransform != place)
                return;
            block.Text = GetText(block);
            place.BeginAnimation(TranslateTransform.XProperty, Animation(14 * side, 0, 280, Bounce));
            block.BeginAnimation(UIElement.OpacityProperty, Animation(0, 1, 140, null));
        };
        block.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    private static void OnGrowFromChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var list = (FrameworkElement)d;
        list.Loaded -= OnListLoaded;
        list.Loaded += OnListLoaded;
    }

    /// <summary>A list is loaded anew each time it opens.</summary>
    private static void OnListLoaded(object sender, RoutedEventArgs e)
    {
        var list = (FrameworkElement)sender;
        if (!IsOn(list) || GetGrowFrom(list) is not { } origin)
        {
            list.RenderTransform = Transform.Identity;
            return;
        }
        var scale = new ScaleTransform();
        list.RenderTransformOrigin = origin;
        list.RenderTransform = scale;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Animation(0.6, 1, 340, Bounce));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Animation(0.4, 1, 340, Bounce));
    }

    private static DoubleAnimation Animation(double from, double to, int milliseconds, IEasingFunction? ease) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds)) { EasingFunction = ease };
}
