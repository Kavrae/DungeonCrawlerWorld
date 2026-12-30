using Engine.Events;
using Game.Floors;

namespace Tests.GameTests.Floors;

[TestClass]
public sealed class FloorProgressTests
{
    [TestMethod]
    public void Complete_FinishesTheFloor_ThenEntersTheNext()
    {
        var eventBus = new EventBus();
        var floorProgress = new FloorProgress(eventBus);
        var seen = new List<string>();
        eventBus.Subscribe<FloorCompletedEvent>(completed => seen.Add($"completed {completed.FloorNumber} on {floorProgress.CurrentFloor}"));
        eventBus.Subscribe<FloorEnteredEvent>(entered => seen.Add($"entered {entered.FloorNumber} on {floorProgress.CurrentFloor}"));

        floorProgress.Enter(FloorBuilder.FirstFloorNumber);
        floorProgress.Complete();

        CollectionAssert.AreEqual(new[] { "entered 1 on 1", "completed 1 on 1", "entered 2 on 2" }, seen);
    }
}
