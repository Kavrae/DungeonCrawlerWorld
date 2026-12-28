namespace UIEngine.UI;

/// <summary>An element kept past the call it was given in, which reads as null once it has gone back to its pool.</summary>
/// <remarks>The pool hands the same instance out again as something else, so a plain reference would then act on that.</remarks>
internal readonly struct HeldElement(Element? element)
{
    private readonly Element? _element = element;
    private readonly int _poolReturnCount = element?.PoolReturnCount ?? 0;

    /// <summary>Whether an element was given, closed since or not.</summary>
    public bool WasGiven => _element is not null;

    /// <summary>The element, or null when none was given or it has been closed since.</summary>
    public Element? Current => _element is { } held && held.PoolReturnCount == _poolReturnCount ? held : null;
}
