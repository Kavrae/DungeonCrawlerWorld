using Game.Modules.Rarity;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>A rarity's frame filling its content area, drawn behind the icon added after it.</summary>
public sealed class RarityFrameElement(ElementServices services, SpriteSheetService spriteSheetService) : Element(services)
{
    private ItemRarity _rarity;

    public void Configure(ItemRarity rarity) => _rarity = rarity;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);
        CanUserFocus = false;
    }

    public override void DrawContent(GameTime gameTime) =>
        RarityFrameRenderer.Draw(Render.Batch, spriteSheetService, _rarity, Vector2.Zero, ContentSize, Color.White);
}
