using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace Cadence.Tests.UIEngine.Rendering;

[TestClass]
public sealed class DecodedSheetsTests
{
    [TestMethod]
    public void ASheet_IsDecodedOnceWhileItsPixelsAreHeld_AndAgainOnceCleared()
    {
        var decodedPaths = new List<string>();
        var sheets = new DecodedSheets(path =>
        {
            decodedPaths.Add(path);
            return new DecodedSheet([Color.White], 1, 1);
        });

        var first = sheets.Get("a.png");
        Assert.AreSame(first, sheets.Get("a.png"));
        Assert.AreNotSame(first, sheets.Get("b.png"));
        CollectionAssert.AreEqual(new[] { "a.png", "b.png" }, decodedPaths);

        sheets.Clear();

        Assert.AreNotSame(first, sheets.Get("a.png"));
        GC.KeepAlive(first);
    }
}
