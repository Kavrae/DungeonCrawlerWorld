namespace Game.Modules.Actions.Activators;

/// <summary>An activator that casts a spell its record names: the item holding it takes its effects from that spell and has none of its own.</summary>
public interface ISpellHoldingActivator : IActionActivator
{
    /// <summary>The spell as the record names it: the Guid written back, whatever it resolves to.</summary>
    Guid SpellId { get; }

    /// <summary>The spell SpellId resolves to this session -- itself, or the end of its replacements.</summary>
    ActionDefinition Spell { get; }
}
