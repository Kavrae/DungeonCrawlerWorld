namespace UIEngine.UI;

/// <summary>The values a Slider can show, and where each sits along its track.</summary>
/// <remarks>
/// A value is minimum plus a whole number of steps, or maximum, which can always be reached even when the steps don't land
/// on it. Values are rounded to DecimalPlaces, so repeated steps of 0.1 give 0.3 rather than 0.30000000000000004.
/// </remarks>
internal readonly record struct SliderScale
{
    private const int DecimalPlaces = 10;
    private const double StepTolerance = 1e-6;
    private const double PageFraction = 0.1;

    /// <exception cref="ArgumentOutOfRangeException">minimum is above maximum, or step isn't above zero.</exception>
    public SliderScale(double minimum, double maximum, double step)
    {
        if (minimum > maximum)
        {
            throw new ArgumentOutOfRangeException(nameof(minimum), minimum, $"The minimum is above the maximum ({maximum}).");
        }

        if (!(step > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(step), step, "A step is above zero.");
        }

        Minimum = minimum;
        Maximum = maximum;
        Step = step;
    }

    public double Minimum { get; }

    public double Maximum { get; }

    public double Step { get; }

    /// <summary>How many steps Page Up and Page Down move: a tenth of the range, at least one.</summary>
    public int StepsPerPage => (int)System.Math.Max(1, System.Math.Round((Maximum - Minimum) * PageFraction / Step));

    /// <summary>The value nearest to value.</summary>
    public double Snap(double value)
    {
        var clamped = System.Math.Clamp(value, Minimum, Maximum);
        var lower = ValueOfStep(System.Math.Floor((clamped - Minimum) / Step));
        var upper = ValueOfStep(System.Math.Floor((clamped - Minimum) / Step) + 1);
        return clamped - lower < upper - clamped ? lower : upper;
    }

    /// <summary>The value steps steps from value (negative for down), held within the limits; from a maximum the steps don't land on, one step down is the last step below it.</summary>
    public double StepFrom(double value, int steps)
    {
        var position = (value - Minimum) / Step;
        var start = steps > 0 ? System.Math.Floor(position + StepTolerance) : System.Math.Ceiling(position - StepTolerance);
        return ValueOfStep(start + steps);
    }

    /// <summary>How far along the track value sits: 0 at the minimum, 1 at the maximum.</summary>
    public double FractionOf(double value) => Maximum > Minimum ? (value - Minimum) / (Maximum - Minimum) : 0;

    /// <summary>The value nearest to fraction of the way along the track, held within the limits.</summary>
    public double ValueAt(double fraction) => Snap(Minimum + System.Math.Clamp(fraction, 0, 1) * (Maximum - Minimum));

    private double ValueOfStep(double stepIndex) =>
        System.Math.Clamp(System.Math.Round(Minimum + stepIndex * Step, DecimalPlaces), Minimum, Maximum);
}
