using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class SliderTests
{
    private static readonly Vector2 SliderSize = new(209, 24);

    private ControlTestHarness _harness = null!;
    private readonly List<double> _changes = [];
    private readonly List<double> _commits = [];

    [TestInitialize]
    public void Initialize()
    {
        _harness = new ControlTestHarness();
        _harness.Pool.RegisterFactory(() => new Slider(TestElementServices.For(_harness.Pool)));
    }

    private Slider AddSlider(double value, Func<double, FormattedText>? formatValue = null)
    {
        var slider = _harness.AddRoot<Slider>(new Vector2(100, 100), SliderSize, slider => slider.Configure(value, 0, 10, 1, formatValue), new ElementChromeOptions { ShowBorder = false });
        Record(slider);
        _harness.Frame();
        return slider;
    }

    private void Record(Slider slider)
    {
        slider.ValueChanged += _changes.Add;
        slider.ValueCommitted += _commits.Add;
    }

    private static Point ThumbCenterOf(Slider slider) =>
        new(slider.ContentRectangle.X + slider.ThumbRectangle.Center.X, slider.ContentRectangle.Y + slider.ThumbRectangle.Center.Y);

    private static Point PointFor(Slider slider, double value)
    {
        var halfThumb = slider.ThumbRectangle.Width / 2d;
        var travel = slider.ContentRectangle.Width - slider.ThumbRectangle.Width;
        return new Point((int)System.Math.Round(slider.ContentRectangle.X + halfThumb + travel * value / 10), slider.ContentRectangle.Center.Y);
    }

    private void HoldKey(Slider slider, Keys key, int frames)
    {
        _harness.Input.FocusElement(slider);
        for (var frame = 0; frame < frames; frame++)
        {
            slider.HandleHotkeys(new KeyboardState(key), frame == 0 ? new KeyboardState() : new KeyboardState(key));
        }
    }

    [TestMethod]
    public void PressOnTheTrack_MovesTheThumbThere_FocusesTheSlider_AndCommitsOnRelease()
    {
        var slider = AddSlider(2);

        _harness.Hold(PointFor(slider, 7));
        Assert.AreEqual(7d, slider.Value);
        Assert.AreSame(slider, _harness.Input.FocusedElement);
        Assert.IsEmpty(_commits);

        _harness.Release();
        CollectionAssert.AreEqual(new[] { 7d }, _changes);
        CollectionAssert.AreEqual(new[] { 7d }, _commits);
    }

    [TestMethod]
    public void PressOnTheThumbsEdge_LeavesTheValue()
    {
        var slider = AddSlider(5);
        var thumb = slider.ThumbRectangle;

        _harness.Hold(new Point(slider.ContentRectangle.X + thumb.Left, slider.ContentRectangle.Center.Y));
        _harness.Release();
        _harness.Hold(new Point(slider.ContentRectangle.X + thumb.Right - 1, slider.ContentRectangle.Center.Y));
        _harness.Release();

        Assert.IsEmpty(_changes);
        Assert.IsEmpty(_commits);
    }

    [TestMethod]
    public void Drag_FollowsThePointer_ToTheLimitsAndNoFurther_CommittingOnce()
    {
        var slider = AddSlider(5);
        _harness.Hold(ThumbCenterOf(slider));

        _harness.MoveHeld(PointFor(slider, 6));
        _harness.MoveHeld(new Point(1900, 900));
        _harness.MoveHeld(new Point(0, 0));
        _harness.MoveHeld(PointFor(slider, 3));
        _harness.Release();

        CollectionAssert.AreEqual(new[] { 6d, 10d, 0d, 3d }, _changes);
        CollectionAssert.AreEqual(new[] { 3d }, _commits);
    }

    [TestMethod]
    public void Drag_BackToWhereItBegan_CommitsNothing()
    {
        var slider = AddSlider(5);
        _harness.Hold(ThumbCenterOf(slider));

        _harness.MoveHeld(PointFor(slider, 8));
        _harness.MoveHeld(PointFor(slider, 5));
        _harness.Release();

        CollectionAssert.AreEqual(new[] { 8d, 5d }, _changes);
        Assert.IsEmpty(_commits);
    }

    [TestMethod]
    public void AnOwnerPassingEachChangeBack_IsStillToldWhatADragSettlesOn()
    {
        var slider = AddSlider(5);
        slider.ValueChanged += slider.SetValue;

        _harness.Drag(ThumbCenterOf(slider), PointFor(slider, 9));

        CollectionAssert.AreEqual(new[] { 9d }, _commits);
    }

    [TestMethod]
    public void AnOwnerHoldingAChangeBelowALimit_IsToldTheValueADragSettlesOn()
    {
        var slider = AddSlider(5);
        slider.ValueChanged += value => slider.SetValue(System.Math.Min(value, 8));

        _harness.Drag(ThumbCenterOf(slider), PointFor(slider, 10));

        Assert.AreEqual(8d, slider.Value);
        CollectionAssert.AreEqual(new[] { 8d }, _commits);
    }

    [TestMethod]
    public void AnOwnerHoldingAChangeBelowALimit_IsToldTheValueTheWheelOrAKeySettlesOn()
    {
        var slider = AddSlider(5);
        slider.ValueChanged += value => slider.SetValue(System.Math.Min(value, 8));

        _harness.Input.FocusElement(slider);
        _harness.Press(Keys.End);
        CollectionAssert.AreEqual(new[] { 8d }, _commits);

        slider.SetValue(5);
        _harness.Wheel(PointFor(slider, 5), 4);
        CollectionAssert.AreEqual(new[] { 8d, 8d }, _commits);
    }

    [TestMethod]
    public void TabDuringADrag_CommitsNothingUntilTheRelease()
    {
        var window = _harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 200));
        var slider = AddSliderTo(window);
        var otherSlider = AddSliderTo(window, new Vector2(0, 50));
        Record(slider);
        _harness.Frame();
        _harness.Hold(PointFor(slider, 7));

        _harness.Press(Keys.Tab);
        Assert.AreSame(otherSlider, _harness.Input.FocusedElement);
        Assert.IsEmpty(_commits);

        _harness.MoveHeld(PointFor(slider, 4));
        _harness.Release();
        CollectionAssert.AreEqual(new[] { 4d }, _commits);
    }

    [TestMethod]
    public void ReleaseOnTheFrameThePointerMoves_SettlesWhereItWasReleased()
    {
        var slider = AddSlider(5);
        _harness.Hold(ThumbCenterOf(slider));
        _harness.MoveHeld(PointFor(slider, 6));

        _harness.ReleaseAt(PointFor(slider, 8));

        CollectionAssert.AreEqual(new[] { 6d, 8d }, _changes);
        CollectionAssert.AreEqual(new[] { 8d }, _commits);
    }

    [TestMethod]
    public void AFormRebuiltByTheCommitOfAClosingSlider_KeepsItsNewControls()
    {
        var form = _harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 200));
        var slider = AddSliderTo(form);
        var controlBefore = AddWindowTo(form);
        Window? controlAfter = null;
        slider.ValueCommitted += _ =>
        {
            _harness.Pool.CloseAllChildren(form);
            controlAfter = AddWindowTo(form);
        };
        HoldKey(slider, Keys.Right, 1);

        _harness.Pool.CloseAllChildren(form);

        Assert.AreSame(controlBefore, controlAfter, "The rebuild is handed the closed control again.");
        CollectionAssert.AreEqual(new Element[] { controlBefore }, form.ChildElements.ToArray());
        Assert.AreEqual(1, controlBefore.PoolReturnCount);
    }

    private Window AddWindowTo(Window form)
    {
        var window = _harness.Pool.CreateElement<Window>(form, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 50), Size = new Vector2(100, 24), DisplayMode = ElementDisplayMode.Fixed },
        });
        form.AddChild(window);
        return window;
    }

    [TestMethod]
    public void WindowClosedDuringADrag_CommitsTheValueShown_AndTheDragEnds()
    {
        var window = _harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 200));
        var slider = AddSliderTo(window);
        Record(slider);
        _harness.Frame();
        _harness.Hold(PointFor(slider, 4));

        window.Close();
        _harness.MoveHeld(new Point(1900, 900));
        _harness.Release();

        CollectionAssert.AreEqual(new[] { 4d }, _changes);
        CollectionAssert.AreEqual(new[] { 4d }, _commits);
    }

    private Slider AddSliderTo(Window window, Vector2 position = default)
    {
        var slider = _harness.Pool.CreateElement<Slider>(window, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = SliderSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false },
        });
        slider.Configure(0, 0, 10, 1);
        window.AddChild(slider);
        return slider;
    }

    [TestMethod]
    [DataRow(Keys.Right, 6d)]
    [DataRow(Keys.Up, 6d)]
    [DataRow(Keys.PageUp, 6d)]
    [DataRow(Keys.Left, 4d)]
    [DataRow(Keys.Down, 4d)]
    [DataRow(Keys.PageDown, 4d)]
    [DataRow(Keys.Home, 0d)]
    [DataRow(Keys.End, 10d)]
    public void AKey_ChangesTheValue_AndCommitsWhenReleased(Keys key, double expected)
    {
        var slider = AddSlider(5);
        _harness.Input.FocusElement(slider);

        _harness.Press(key);

        CollectionAssert.AreEqual(new[] { expected }, _changes);
        CollectionAssert.AreEqual(new[] { expected }, _commits);
    }

    [TestMethod]
    public void AHeldArrow_Repeats_AndCommitsNothingUntilFocusLeaves()
    {
        var slider = AddSlider(0);

        HoldKey(slider, Keys.Right, KeyRepeat.InitialDelayFrames + KeyRepeat.IntervalFrames + 1);
        CollectionAssert.AreEqual(new[] { 1d, 2d, 3d }, _changes);
        Assert.IsEmpty(_commits);

        _harness.Input.FocusElement(_harness.AddRoot<Window>(new Vector2(600, 600), new Vector2(100, 100)));
        CollectionAssert.AreEqual(new[] { 3d }, _commits);
    }

    [TestMethod]
    public void ItsKeys_GoNoFurther_AndOthersDo()
    {
        var window = _harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 200));
        var keysSeen = new List<Keys>();
        window.OnKeyPressed = key =>
        {
            keysSeen.Add(key);
            return true;
        };
        _harness.Input.FocusElement(AddSliderTo(window));

        _harness.Press(Keys.Home);
        _harness.Press(Keys.End);
        _harness.Press(Keys.Insert);

        CollectionAssert.AreEqual(new[] { Keys.Insert }, keysSeen);
    }

    [TestMethod]
    public void TheWheel_StepsIt_WithoutScrollingWhatHoldsIt_AtALimitToo()
    {
        var (window, slider) = AddSliderInAScrollingWindow();

        _harness.Wheel(PointFor(slider, 5), 1);
        Assert.AreEqual(1d, slider.Value);
        CollectionAssert.AreEqual(new[] { 1d }, _commits);

        _harness.Wheel(PointFor(slider, 5), -1);
        _harness.Wheel(PointFor(slider, 5), -1);

        Assert.AreEqual(0d, slider.Value);
        Assert.AreEqual(0f, window.ScrollOffset.Y);
    }

    [TestMethod]
    public void Disabled_ItIsNeitherDraggedNorATabStop_AndTheWheelScrollsWhatHoldsIt()
    {
        var (window, slider) = AddSliderInAScrollingWindow();
        slider.Enabled = false;

        _harness.Click(PointFor(slider, 5));
        Assert.IsFalse(slider.IsTabStop);
        Assert.AreNotSame(slider, _harness.Input.FocusedElement);

        _harness.Wheel(PointFor(slider, 5), -1);

        Assert.AreEqual(0d, slider.Value);
        Assert.IsGreaterThan(0f, window.ScrollOffset.Y);
    }

    private (Window Window, Slider Slider) AddSliderInAScrollingWindow()
    {
        var window = _harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 200), chrome: new ElementChromeOptions { ShowBorder = true, CanUserScrollVertical = true });
        var slider = AddSliderTo(window);
        Record(slider);
        var tallContent = _harness.Pool.CreateElement<Window>(window, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 50), Size = new Vector2(100, 1000), DisplayMode = ElementDisplayMode.Fixed },
        });
        window.AddChild(tallContent);
        _harness.Frame();
        return (window, slider);
    }

    [TestMethod]
    public void SetValue_ShowsTheNearestValue_RaisingNothing()
    {
        var slider = AddSlider(5, static value => $"{value:F0}%");

        slider.SetValue(7.2);

        Assert.AreEqual(7d, slider.Value);
        Assert.AreEqual("7%", slider.ValueText);
        Assert.IsEmpty(_changes);
        Assert.IsEmpty(_commits);
    }

    [TestMethod]
    public void TheValuesText_KeepsItsSpace_SoTheLimitsAreReachedAtTheSamePlaces()
    {
        var slider = AddSlider(0, static value => $"{value:F0}%");
        var atMinimum = slider.ThumbRectangle;

        slider.SetValue(10);
        var atMaximum = slider.ThumbRectangle;
        slider.SetValue(0);

        Assert.AreEqual(atMinimum, slider.ThumbRectangle);
        Assert.AreEqual(0, atMinimum.Left);
        Assert.IsLessThan(slider.ContentRectangle.Width - 10, atMaximum.Right);
    }

    [TestMethod]
    public void ASliderTooNarrowForItsThumb_KeepsItsValueWhenPressed()
    {
        var slider = _harness.AddRoot<Slider>(new Vector2(100, 100), new Vector2(6, 24), slider => slider.Configure(5, 0, 10, 1), new ElementChromeOptions { ShowBorder = false });

        _harness.Click(slider);

        Assert.AreEqual(5d, slider.Value);
    }
}
