using Presentation.UI;

namespace Tests.Presentation;

[TestClass]
public sealed class TimingTextTests
{
    [TestMethod]
    [DataRow(30, "0.5s")]
    [DataRow(15, "0.25s")]
    [DataRow(60, "1s")]
    [DataRow(300, "5s")]
    public void Seconds_AreNotRoundedToWholeOnes(int frames, string expected) => Assert.AreEqual(expected, TimingText.Seconds(frames));
}
