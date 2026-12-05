using Microsoft.Xna.Framework;

namespace UIEngine.UI;

/// <summary>An element placed somewhere for a while (Element.PlaceTemporarily): disposing it puts back the placement the element had before.</summary>
/// <remarks>
/// MoveTo places the element again without recording anything, so what Dispose restores is always the placement from
/// before the first. An element holds one at a time. An element that closes while placed ends its handle without
/// restoring -- it is pooled, and may already be someone else's -- and Dispose afterwards does nothing.
/// </remarks>
public sealed class TemporaryPlacement : IDisposable
{
    private Element? _element;

    internal TemporaryPlacement(Element element, ElementPlacement original)
    {
        _element = element;
        Original = original;
    }

    /// <summary>The placement Dispose restores.</summary>
    public ElementPlacement Original { get; }

    /// <summary>Whether the element is still placed by this handle: false once disposed, or once the element closed.</summary>
    public bool IsActive => _element is not null;

    /// <summary>Places the element at position, Fixed at size, as PlaceTemporarily did -- nothing once the handle has ended.</summary>
    public void MoveTo(Vector2 position, Vector2 size) => _element?.ApplyTemporaryBounds(position, size);

    /// <summary>Restores the original placement, in one layout pass -- nothing once the handle has ended.</summary>
    public void Dispose()
    {
        if (_element is not { } element)
        {
            return;
        }

        _element = null;
        element.EndTemporaryPlacement(this);
    }

    /// <summary>The element closed: the handle lets go of it without restoring anything.</summary>
    internal void Abandon() => _element = null;
}
