using Engine.ECS.Systems;

namespace Cadence.Tests.EngineTests.ECS.Systems;

[TestClass]
public sealed class FrameEventBufferLastFrameTests
{
    [TestMethod]
    public void LastFrameItemSpan_IsWhatTheLastFinishedFrameRecorded_AndMarksNothingRead()
    {
        var buffer = new FrameEventBuffer<int>();
        buffer.Record(1);
        buffer.Record(2);
        Assert.IsTrue(buffer.LastFrameItemSpan.IsEmpty, "The frame isn't over.");

        buffer.ClearFrame();
        Assert.IsTrue(buffer.LastFrameItemSpan.SequenceEqual([1, 2]));
        buffer.Record(3);
        Assert.IsTrue(buffer.LastFrameItemSpan.SequenceEqual([1, 2]));

        buffer.ClearFrame();
        Assert.IsTrue(buffer.LastFrameItemSpan.SequenceEqual([3]));
        buffer.ClearFrame();
        Assert.IsTrue(buffer.LastFrameItemSpan.IsEmpty);
    }
}
