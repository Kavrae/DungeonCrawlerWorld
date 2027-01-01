using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class SliderScaleTests
{
    [TestMethod]
    [DataRow(-5d, 0d)]
    [DataRow(1.4d, 0d)]
    [DataRow(1.6d, 3d)]
    [DataRow(9.4d, 9d)]
    [DataRow(9.6d, 10d)]
    [DataRow(50d, 10d)]
    public void Snap_GivesTheNearestStep_OrTheMaximumTheStepsMiss(double value, double expected) =>
        Assert.AreEqual(expected, new SliderScale(0, 10, 3).Snap(value));

    [TestMethod]
    [DataRow(10d, -1, 9d)]
    [DataRow(9d, 1, 10d)]
    [DataRow(9d, -1, 6d)]
    [DataRow(10d, 1, 10d)]
    [DataRow(0d, -1, 0d)]
    [DataRow(0d, 2, 6d)]
    public void StepFrom_StaysOnTheSteps_AndWithinTheLimits(double value, int steps, double expected) =>
        Assert.AreEqual(expected, new SliderScale(0, 10, 3).StepFrom(value, steps));

    [TestMethod]
    public void StepFrom_RepeatedWithATenth_NeverDrifts()
    {
        var scale = new SliderScale(-1, 1, 0.1);
        var value = -1d;

        for (var step = 1; step <= 20; step++)
        {
            value = scale.StepFrom(value, 1);
            Assert.AreEqual(System.Math.Round(-1 + step * 0.1, 1), value);
        }
    }

    [TestMethod]
    public void EveryValue_IsFoundAgainAtItsOwnFraction()
    {
        var scale = new SliderScale(-20, 1000, 7);

        for (var value = scale.Minimum; value < scale.Maximum; value = scale.StepFrom(value, 1))
        {
            Assert.AreEqual(value, scale.ValueAt(scale.FractionOf(value)));
        }

        Assert.AreEqual(scale.Maximum, scale.ValueAt(1));
    }

    [TestMethod]
    [DataRow(-0.5d, 0d)]
    [DataRow(1.5d, 10d)]
    public void ValueAt_PastEitherEnd_IsThatLimit(double fraction, double expected) =>
        Assert.AreEqual(expected, new SliderScale(0, 10, 1).ValueAt(fraction));

    [TestMethod]
    public void EqualLimits_HaveOneValue()
    {
        var scale = new SliderScale(4, 4, 1);

        Assert.AreEqual(0d, scale.FractionOf(4));
        Assert.AreEqual(4d, scale.ValueAt(0.7));
        Assert.AreEqual(4d, scale.StepFrom(4, 1));
        Assert.AreEqual(1, scale.StepsPerPage);
    }

    [TestMethod]
    [DataRow(0d, 100d, 1d, 10)]
    [DataRow(0d, 5d, 1d, 1)]
    public void StepsPerPage_IsATenthOfTheRange_AtLeastOne(double minimum, double maximum, double step, int expected) =>
        Assert.AreEqual(expected, new SliderScale(minimum, maximum, step).StepsPerPage);

    [TestMethod]
    [DataRow(5d, 4d, 1d)]
    [DataRow(0d, 1d, 0d)]
    [DataRow(0d, 1d, -1d)]
    public void LimitsTheWrongWayRound_OrAStepOfNothing_AreRefused(double minimum, double maximum, double step) =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SliderScale(minimum, maximum, step));
}
