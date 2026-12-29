using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BudsBar.Controls;

/// <summary>
/// A number that follows its target like a weight on a damped spring. It keeps its speed when the target changes on the way,
/// and takes no processor time once it has settled.
/// </summary>
public sealed class Spring(double value, Action moved)
{
    /// <summary>Shortest time between two steps in seconds. Following a fast screen would only make the same motion cost more.</summary>
    private const double ShortestStep = 0.0125;

    /// <summary>Longest step, so that a hiccup does not skip the whole motion.</summary>
    private const double LongestStep = 0.1;

    private const double Settled = 0.001;

    private static readonly List<Spring> Moving = [];
    private static readonly Stopwatch SinceLastStep = new();

    public double Value { get; private set; } = value;
    public double Velocity { get; private set; }
    public double Target { get; private set; } = value;

    /// <summary>Length of one swing in seconds. Smaller is snappier.</summary>
    public double Response { get; set; } = 0.38;

    /// <summary>How quickly the swinging dies out: 1 does not swing at all, 0 never stops.</summary>
    public double Damping { get; set; } = 0.78;

    public void Go(double target)
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            Jump(target);
            return;
        }
        Target = target;
        if (Moving.Contains(this))
            return;
        Moving.Add(this);
        if (Moving.Count > 1)
            return;
        SinceLastStep.Restart();
        CompositionTarget.Rendering += OnFrame;
    }

    public void Jump(double target)
    {
        (Value, Velocity, Target) = (target, 0, target);
        moved();
    }

    /// <summary>
    /// Where a spring is after some time, from its distance to the target and its speed.
    /// This is the exact solution, so the motion is the same at any frame rate.
    /// </summary>
    internal static (double Distance, double Velocity) After(double seconds, double distance, double velocity, double response, double damping)
    {
        // The formula is for springs that swing at least a little.
        damping = Math.Min(damping, 0.999);
        var natural = 2 * Math.PI / response;
        var swing = natural * Math.Sqrt(1 - damping * damping);
        var decay = damping * natural;
        var b = (velocity + decay * distance) / swing;
        var (sin, cos) = Math.SinCos(swing * seconds);
        var rest = Math.Exp(-decay * seconds);
        return (rest * (distance * cos + b * sin), rest * ((b * swing - decay * distance) * cos - (distance * swing + decay * b) * sin));
    }

    /// <summary>All springs step together, so that they share the work of drawing.</summary>
    private static void OnFrame(object? sender, EventArgs e)
    {
        var elapsed = SinceLastStep.Elapsed.TotalSeconds;
        if (elapsed < ShortestStep)
            return;
        SinceLastStep.Restart();
        // Moving one spring may start or stop another.
        foreach (var spring in Moving.ToArray())
            spring.Step(Math.Min(elapsed, LongestStep));
        if (Moving.Count == 0)
            CompositionTarget.Rendering -= OnFrame;
    }

    private void Step(double seconds)
    {
        var (distance, velocity) = After(seconds, Value - Target, Velocity, Response, Damping);
        if (Math.Abs(distance) < Settled && Math.Abs(velocity) < 10 * Settled)
        {
            Moving.Remove(this);
            (distance, velocity) = (0, 0);
        }
        (Value, Velocity) = (Target + distance, velocity);
        moved();
    }
}

/// <summary>The same spring as a curve for WPF's own animations, which run for a fixed time.</summary>
public sealed class SpringEase : EasingFunctionBase
{
    public SpringEase() => EasingMode = EasingMode.EaseIn;

    /// <summary>Length of one swing as a share of the duration.</summary>
    public double Response { get; init; } = 0.7;

    public double Damping { get; init; } = 0.78;

    protected override double EaseInCore(double time) => time >= 1 ? 1 : 1 + Spring.After(time, -1, 0, Response, Damping).Distance;

    protected override Freezable CreateInstanceCore() => new SpringEase { Response = Response, Damping = Damping };
}
