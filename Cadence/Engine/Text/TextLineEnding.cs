namespace Engine.Text;

/// <summary>What a laid-out line shows after its last character that the text doesn't hold.</summary>
public enum TextLineEnding : byte
{
    None,

    /// <summary>"-": the line's last word goes on on the next line.</summary>
    Hyphen,

    /// <summary>"...": the rest of the text isn't shown.</summary>
    Ellipsis,
}
