using UIEngine.Rendering;

namespace Tests.UIEngine.Rendering;

[TestClass]
public sealed class SpriteSheetServiceTests
{
    [TestMethod]
    [DataRow("no-such-sheet-anywhere.png")]
    [DataRow("../Fonts/no-such-sheet.png")]
    [DataRow("C:/no-such-sheet.png")]
    public void ASheetWhoseFileCantBeDrawn_HasNoTexture_RatherThanThrowing(string path)
    {
        var service = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);

        Assert.IsNull(service.GetTexture(new SpriteSheet(path)));
        Assert.IsNull(service.GetTexture(new SpriteSheet(path)), "A path that failed stays failed until ForgetTextures.");
    }
}
