using Engine.Content;
using Engine.Tiles;
using Game.Content;
using Game.Effects;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Effects;
using Game.Modules.Core.Components;
using Game.Tags;

namespace Game.Modules.Actions;

/// <summary>Codecs for everything Actions owns: ActionDefinition and the specs it holds, every activator, and its own effect entries (Dodge, hotkey expansion); registered by ActionsModule.</summary>
internal static class ActionContentCodecs
{
    public const string ActionsTable = "Actions";

    /// <summary>An action's Core flag (ActionDefinition.Core), read into its summary without decoding it as well.</summary>
    public const string CoreKey = ActionContent.CoreKey;

    public static void Register(ContentTypeDeclarations contentTypes)
    {
        contentTypes.RegisterValue(new TargetingSpecCodec());
        contentTypes.RegisterValue(new ActionTimingCodec());
        contentTypes.RegisterValue(new ToggleSpecCodec());
        contentTypes.RegisterValue(new TogglePeriodicEffectsCodec());
        contentTypes.RegisterValue(new ActionDefinitionCodec());

        contentTypes.RegisterPolymorphic<IActionActivator, DirectAction>("Direct", new DirectActionCodec());
        contentTypes.RegisterPolymorphic<IActionActivator, SpellActivator>("Spell", new SpellActivatorCodec());
        contentTypes.RegisterPolymorphic<IActionActivator, PotionActivator>("Potion", new PotionActivatorCodec());
        contentTypes.RegisterPolymorphic<IActionActivator, ScrollActivator>("Scroll", new ScrollActivatorCodec());
        contentTypes.RegisterPolymorphic<IActionActivator, WandActivator>("Wand", new WandActivatorCodec());
        contentTypes.RegisterPolymorphic<IActionActivator, ToggleItemActivator>("ToggleItem", new ToggleItemActivatorCodec());
        contentTypes.RegisterPolymorphic<IActionActivator, ConsumableActivator>("Consumable", new ConsumableActivatorCodec());

        contentTypes.RegisterPolymorphic<IEffectEntry, DodgeActivation>(nameof(DodgeActivation), new DodgeActivationCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, HotkeyExpansionGrant>(nameof(HotkeyExpansionGrant), new HotkeyExpansionGrantCodec());
        contentTypes.RegisterPolymorphic<IEffectEntry, SpellGrant>(nameof(SpellGrant), new SpellGrantCodec());
    }

    private sealed class TargetingSpecCodec : ContentCodec<TargetingSpec>
    {
        public override ContentSchema Schema { get; } = new(nameof(TargetingSpec),
        [
            ContentField.Enum<TargetShape>(TargetingKeys.Shape, "Shape"),
            ContentField.Integer(TargetingKeys.MaximumRange, "Maximum range", 0),
            ContentField.Integer(TargetingKeys.AreaSize, "Area size", 0),
            ContentField.Enum(TargetingKeys.Modes, "Targeting modes", TargetingModes.Both),
            ContentField.Enum(TargetingKeys.TargetModeAffects, "Target mode affects", TargetModeAffects.Area),
            ContentField.Enum(TargetingKeys.Anchor, "Anchor", TargetAnchor.PathEnd),
            ContentField.Integer(TargetingKeys.MinimumRange, "Minimum range", 0),
            ContentField.Enum(TargetingKeys.Path, "Path", TargetPath.Placed),
            ContentField.Enum(TargetingKeys.PathEnd, "Projectile path end", ProjectilePathEnd.AtAimedTile),
            ContentField.Integer(TargetingKeys.ProjectileHitCount, "Projectile hit count (65535: every entity on the way)", 0, ushort.MaxValue),
            ContentField.Enum(TargetingKeys.AimLineOfSight, "Aim line of sight", LineOfSightRule.NotRequired),
            ContentField.Enum(TargetingKeys.PathWalls, "Path walls", PathWallRule.StopsAtWall),
            ContentField.Integer(TargetingKeys.WallBounceCount, "Wall bounce count", 0, byte.MaxValue),
            ContentField.Enum(TargetingKeys.ShapeLineOfSight, "Shape line of sight", LineOfSightRule.NotRequired),
            ContentField.Enum(TargetingKeys.CrossLayers, "Reaches between map layers", MapLayers.None),
            ContentField.Boolean(TargetingKeys.NeverMarksUser, "Never marks its user"),
        ]);

        public override void WriteProperties(ContentWriter writer, TargetingSpec value)
        {
            writer.Enum(TargetingKeys.Shape, value.Shape);
            writer.Integer(TargetingKeys.MaximumRange, value.MaximumRange);
            writer.Integer(TargetingKeys.AreaSize, value.AreaSize);
            writer.Enum(TargetingKeys.Modes, value.Modes, TargetingModes.Both);
            writer.Enum(TargetingKeys.TargetModeAffects, value.TargetModeAffects, TargetModeAffects.Area);
            writer.Enum(TargetingKeys.Anchor, value.Anchor, TargetAnchor.PathEnd);
            writer.Integer(TargetingKeys.MinimumRange, value.MinimumRange);
            writer.Enum(TargetingKeys.Path, value.Path, TargetPath.Placed);
            writer.Enum(TargetingKeys.PathEnd, value.PathEnd, ProjectilePathEnd.AtAimedTile);
            writer.Integer(TargetingKeys.ProjectileHitCount, value.ProjectileHitCount);
            writer.Enum(TargetingKeys.AimLineOfSight, value.AimLineOfSight, LineOfSightRule.NotRequired);
            writer.Enum(TargetingKeys.PathWalls, value.PathWalls, PathWallRule.StopsAtWall);
            writer.Integer(TargetingKeys.WallBounceCount, value.WallBounceCount);
            writer.Enum(TargetingKeys.ShapeLineOfSight, value.ShapeLineOfSight, LineOfSightRule.NotRequired);
            writer.Enum(TargetingKeys.CrossLayers, value.CrossLayers, MapLayers.None);
            writer.Boolean(TargetingKeys.NeverMarksUser, value.NeverMarksUser);
        }

        public override TargetingSpec Read(ContentObject element) => new(
            element.Enum<TargetShape>(TargetingKeys.Shape),
            ContentNumbers.Int32(element.Integer(TargetingKeys.MaximumRange), TargetingKeys.MaximumRange),
            ContentNumbers.Int32(element.Integer(TargetingKeys.AreaSize), TargetingKeys.AreaSize),
            element.Enum(TargetingKeys.Modes, TargetingModes.Both),
            element.Enum(TargetingKeys.TargetModeAffects, TargetModeAffects.Area),
            element.Enum(TargetingKeys.Anchor, TargetAnchor.PathEnd),
            ContentNumbers.Int32(element.Integer(TargetingKeys.MinimumRange), TargetingKeys.MinimumRange),
            element.Enum(TargetingKeys.Path, TargetPath.Placed),
            element.Enum(TargetingKeys.PathEnd, ProjectilePathEnd.AtAimedTile),
            ContentNumbers.UInt16(element.Integer(TargetingKeys.ProjectileHitCount), TargetingKeys.ProjectileHitCount),
            element.Enum(TargetingKeys.AimLineOfSight, LineOfSightRule.NotRequired),
            element.Enum(TargetingKeys.PathWalls, PathWallRule.StopsAtWall),
            ContentNumbers.Byte(element.Integer(TargetingKeys.WallBounceCount), TargetingKeys.WallBounceCount),
            element.Enum(TargetingKeys.ShapeLineOfSight, LineOfSightRule.NotRequired),
            element.Enum(TargetingKeys.CrossLayers, MapLayers.None),
            element.Boolean(TargetingKeys.NeverMarksUser));
    }

    private sealed class ActionTimingCodec : ContentCodec<ActionTiming>
    {
        public override ContentSchema Schema { get; } = new(nameof(ActionTiming),
        [
            ContentField.Enum<ActionTimingCategory>(ActionTimingKeys.Category, "Category"),
            ContentField.OptionalInteger(ActionTimingKeys.ActionLockFrames, "Action lock in frames (none: the entity's own)", 0, ushort.MaxValue),
            ContentField.Enum<ActionCooldownKind>(ActionTimingKeys.Cooldown, "Cooldown"),
            ContentField.OptionalInteger(ActionTimingKeys.CooldownFrames, "Cooldown in frames", 0, ushort.MaxValue) with { ReadWhen = ContentFieldCondition.On(ActionTimingKeys.Cooldown, isRequired: true, ActionCooldownKind.NumberOfFrames) },
            ContentField.Boolean(ActionTimingKeys.CancelsWindup, "Cancels the user's windup"),
        ]);

        public override void WriteProperties(ContentWriter writer, ActionTiming value)
        {
            writer.Enum(ActionTimingKeys.Category, value.Category);
            writer.OptionalInteger(ActionTimingKeys.ActionLockFrames, value.ActionLockFrames);
            writer.Enum(ActionTimingKeys.Cooldown, value.Cooldown);
            writer.OptionalInteger(ActionTimingKeys.CooldownFrames, value.CooldownFrames);
            writer.Boolean(ActionTimingKeys.CancelsWindup, value.CancelsWindup);
        }

        public override ActionTiming Read(ContentObject element)
        {
            var timing = new ActionTiming(
                element.Enum<ActionTimingCategory>(ActionTimingKeys.Category),
                ContentNumbers.UInt16(element.OptionalInteger(ActionTimingKeys.ActionLockFrames), ActionTimingKeys.ActionLockFrames),
                ContentNumbers.UInt16(element.OptionalInteger(ActionTimingKeys.CooldownFrames), ActionTimingKeys.CooldownFrames),
                element.Boolean(ActionTimingKeys.CancelsWindup),
                element.Enum<ActionCooldownKind>(ActionTimingKeys.Cooldown) == ActionCooldownKind.CostsMovement);
            return ActionTimingRules.ProblemWith(timing.Category, timing.Cooldown) is { } problem ? throw element.Problem(problem.FieldKey, problem.Message) : timing;
        }
    }

    /// <summary>A toggle; "{}" is one that only holds its effects (ToggleSpec.HoldsEffectsOnly).</summary>
    private sealed class ToggleSpecCodec : ContentCodec<ToggleSpec>
    {
        public override ContentSchema Schema { get; } = new(nameof(ToggleSpec), [ContentField.Object<TogglePeriodicEffects>("per", "Periodic effects")]);

        public override void WriteProperties(ContentWriter writer, ToggleSpec value) => writer.Object("per", value.Periodic);

        public override ToggleSpec Read(ContentObject element) =>
            element.Object<TogglePeriodicEffects>("per") is { } periodic ? new ToggleSpec(periodic) : ToggleSpec.HoldsEffectsOnly;
    }

    private sealed class TogglePeriodicEffectsCodec : ContentCodec<TogglePeriodicEffects>
    {
        public override ContentSchema Schema { get; } = new(nameof(TogglePeriodicEffects),
        [
            ContentField.ListOf<Effect>("fx", "Effects", ContentFieldKind.Object),
            ContentField.Integer("i", "Interval in frames", 1, ushort.MaxValue),
        ]);

        public override void WriteProperties(ContentWriter writer, TogglePeriodicEffects value)
        {
            writer.List("fx", value.Effects);
            writer.Integer("i", value.IntervalFrames);
        }

        public override TogglePeriodicEffects Read(ContentObject element) =>
            new(element.List<Effect>("fx"), ContentNumbers.UInt16(element.Integer("i"), "i"));
    }

    private sealed class ActionDefinitionCodec : ContentCodec<ActionDefinition>
    {
        public override ContentSchema Schema { get; } = new(nameof(ActionDefinition),
        [
            .. ActivatableContent.LeadingFields,
            ContentField.Polymorphic<IActionActivator>(ActivatableContent.ActivatorKey, "Activator", isRequired: true),
            .. ActivatableContent.TrailingFields,
            ContentField.Boolean(CoreKey, "Core (every crawler can use it, whatever its race and class)"),
        ]);

        public override void WriteProperties(ContentWriter writer, ActionDefinition value)
        {
            ActivatableContent.WriteLeading(writer, value);
            writer.Polymorphic(ActivatableContent.ActivatorKey, value.Activator);
            ActivatableContent.WriteTrailing(writer, value);
            writer.Boolean(CoreKey, value.Core);
        }

        public override ActionDefinition Read(ContentObject element)
        {
            var activator = element.Polymorphic<IActionActivator>(ActivatableContent.ActivatorKey)!;
            return new ActionDefinition(
                element.Guid(ContentTable.IdKey),
                element.String(ActivatableContent.NameKey),
                element.OptionalGuid(ActivatableContent.SpriteKey),
                element.String(ActivatableContent.GlyphKey),
                element.Color(ActivatableContent.GlyphColorKey),
                element.Tags(ActivatableContent.TagsKey),
                element.List<Effect>(ActivatableContent.EffectsKey),
                activator,
                element.String("d"),
                element.String("su"),
                element.Object<ToggleSpec>(ActivatableContent.ToggleKey))
            {
                ActivationEffects = element.List<Effect>(ActivatableContent.ActivationEffectsKey),
                Core = element.Boolean(CoreKey),
            };
        }
    }

    private sealed class DirectActionCodec : ContentCodec<DirectAction>
    {
        public override ContentSchema Schema { get; } = ActivatorContent.TargetedSchema(nameof(DirectAction));

        public override void WriteProperties(ContentWriter writer, DirectAction value) => ActivatorContent.WriteTargeted(writer, value.Targeting, value.Timing);

        public override DirectAction Read(ContentObject element) => new(ActivatorContent.Targeting(element), ActivatorContent.Timing(element));
    }

    private sealed class SpellActivatorCodec : ContentCodec<SpellActivator>
    {
        public override ContentSchema Schema { get; } = ActivatorContent.TargetedSchema(nameof(SpellActivator));

        public override void WriteProperties(ContentWriter writer, SpellActivator value) => ActivatorContent.WriteTargeted(writer, value.Targeting, value.Timing);

        public override SpellActivator Read(ContentObject element) => new(ActivatorContent.Targeting(element), ActivatorContent.Timing(element));
    }

    private sealed class PotionActivatorCodec : ContentCodec<PotionActivator>
    {
        public override ContentSchema Schema { get; } = ActivatorContent.TargetedSchema(nameof(PotionActivator));

        public override void WriteProperties(ContentWriter writer, PotionActivator value) => ActivatorContent.WriteTargeted(writer, value.Targeting, value.Timing);

        public override PotionActivator Read(ContentObject element) => new(ActivatorContent.Targeting(element), ActivatorContent.Timing(element));
    }

    /// <summary>A scroll is its spell and nothing else: the Guid as written, and the spell it resolves to through the content (a disabled one's replacement), which must exist.</summary>
    private sealed class ScrollActivatorCodec : ContentCodec<ScrollActivator>
    {
        private const string SpellKey = ActivatableContent.HeldSpellKey;

        public override ContentSchema Schema { get; } = new(nameof(ScrollActivator), [ContentField.Reference(SpellKey, "Spell (cast as it is, without its costs)", ActionsTable, isRequired: true)]);

        public override void WriteProperties(ContentWriter writer, ScrollActivator value) => writer.Guid(SpellKey, value.SpellId);

        public override ScrollActivator Read(ContentObject element) => new(element.Guid(SpellKey), element.Reference<ActionDefinition>(SpellKey));
    }

    /// <summary>The spell is named as a scroll names one (ScrollActivatorCodec). Charges and MaxCharges are omitted at 0, as authored.</summary>
    private sealed class WandActivatorCodec : ContentCodec<WandActivator>
    {
        private const string SpellKey = ActivatableContent.HeldSpellKey;

        public override ContentSchema Schema { get; } = new(nameof(WandActivator),
        [
            ContentField.Reference(SpellKey, "Spell (cast at a fixed power, without its costs)", ActionsTable, isRequired: true),
            ContentField.Object<ActionTiming>(ActivatableContent.TimingKey, "Timing", isRequired: true),
            ContentField.Integer("c", "Charges", 0, ushort.MaxValue),
            ContentField.Integer("mc", "Maximum charges", 0, ushort.MaxValue),
        ]);

        public override void WriteProperties(ContentWriter writer, WandActivator value)
        {
            writer.Guid(SpellKey, value.SpellId);
            writer.Object(ActivatableContent.TimingKey, value.Timing);
            writer.Integer("c", value.Charges);
            writer.Integer("mc", value.MaxCharges);
        }

        public override WandActivator Read(ContentObject element) => new(
            element.Guid(SpellKey),
            element.Reference<ActionDefinition>(SpellKey),
            ActivatorContent.Timing(element),
            ContentNumbers.UInt16(element.Integer("c"), "c"),
            ContentNumbers.UInt16(element.Integer("mc"), "mc"));
    }

    private sealed class ToggleItemActivatorCodec : ContentCodec<ToggleItemActivator>
    {
        public override ContentSchema Schema { get; } = new(nameof(ToggleItemActivator),
        [
            ContentField.Object<ActionTiming>(ActivatableContent.TimingKey, "Timing", isRequired: true),
            ContentField.Boolean("on", "Toggled on"),
        ]);

        public override void WriteProperties(ContentWriter writer, ToggleItemActivator value)
        {
            writer.Object(ActivatableContent.TimingKey, value.Timing);
            writer.Boolean("on", value.IsToggledOn);
        }

        public override ToggleItemActivator Read(ContentObject element) => new(ActivatorContent.Timing(element), element.Boolean("on"));
    }

    private sealed class ConsumableActivatorCodec : ContentCodec<ConsumableActivator>
    {
        public override ContentSchema Schema { get; } = ActivatorContent.TargetedSchema(nameof(ConsumableActivator));

        public override void WriteProperties(ContentWriter writer, ConsumableActivator value) => ActivatorContent.WriteTargeted(writer, value.Targeting, value.Timing);

        public override ConsumableActivator Read(ContentObject element) => new(ActivatorContent.Targeting(element), ActivatorContent.Timing(element));
    }

    /// <summary>The spell is written whole, not named by Guid: a spell made at runtime is in no table.</summary>
    private sealed class SpellGrantCodec : ContentCodec<SpellGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(SpellGrant), [ContentField.Object<ActionDefinition>("sp", "Spell", isRequired: true)]);

        public override void WriteProperties(ContentWriter writer, SpellGrant value) => writer.Object("sp", value.Spell);

        public override SpellGrant Read(ContentObject element) => new(element.Object<ActionDefinition>("sp")!);
    }

    private sealed class DodgeActivationCodec : ContentCodec<DodgeActivation>
    {
        public override ContentSchema Schema { get; } = new(nameof(DodgeActivation), []);

        public override void WriteProperties(ContentWriter writer, DodgeActivation value)
        {
        }

        public override DodgeActivation Read(ContentObject element) => new();
    }

    private sealed class HotkeyExpansionGrantCodec : ContentCodec<HotkeyExpansionGrant>
    {
        public override ContentSchema Schema { get; } = new(nameof(HotkeyExpansionGrant), [ContentField.Integer("n", "Slots", 0, byte.MaxValue)]);

        public override void WriteProperties(ContentWriter writer, HotkeyExpansionGrant value) => writer.Integer("n", value.Slots);

        public override HotkeyExpansionGrant Read(ContentObject element) => new(ContentNumbers.Byte(element.Integer("n"), "n"));
    }
}

/// <summary>The targeting and timing every targeted activator holds.</summary>
internal static class ActivatorContent
{
    public static ContentSchema TargetedSchema(string typeName, params ContentField[] extraFields) => new(typeName,
    [
        ContentField.Object<TargetingSpec>(ActivatableContent.TargetingKey, "Targeting", isRequired: true),
        ContentField.Object<ActionTiming>(ActivatableContent.TimingKey, "Timing", isRequired: true),
        .. extraFields,
    ]);

    public static void WriteTargeted(ContentWriter writer, TargetingSpec targeting, ActionTiming timing)
    {
        writer.Object(ActivatableContent.TargetingKey, targeting);
        writer.Object(ActivatableContent.TimingKey, timing);
    }

    public static TargetingSpec Targeting(ContentObject element) => element.Object<TargetingSpec>(ActivatableContent.TargetingKey)!;

    public static ActionTiming Timing(ContentObject element) => element.Object<ActionTiming>(ActivatableContent.TimingKey)!;
}

/// <summary>The keys of a TargetingSpec's record.</summary>
public static class TargetingKeys
{
    public const string Shape = "sh";

    public const string MaximumRange = "r";

    public const string AreaSize = "a";

    public const string Modes = "mo";

    public const string TargetModeAffects = "ta";

    public const string Anchor = "an";

    public const string MinimumRange = "mn";

    public const string Path = "pa";

    public const string PathEnd = "pe";

    public const string ProjectileHitCount = "ph";

    public const string AimLineOfSight = "al";

    public const string PathWalls = "pw";

    public const string WallBounceCount = "wb";

    public const string ShapeLineOfSight = "sl";

    public const string CrossLayers = "cl";

    public const string NeverMarksUser = "nu";
}

/// <summary>The keys of an ActionTiming's record.</summary>
public static class ActionTimingKeys
{
    public const string Category = "c";

    public const string ActionLockFrames = "lf";

    public const string Cooldown = "ck";

    public const string CooldownFrames = "cd";

    public const string CancelsWindup = "cw";
}

/// <summary>The keys of an action's record that items don't share.</summary>
public static class ActionContent
{
    /// <summary>An action's Core flag (ActionDefinition.Core).</summary>
    public const string CoreKey = "core";
}

/// <summary>The fields an ActionDefinition and an ItemDefinition share, written in the same order by both: identity and look first, then (after each type's own) text, toggle and activation effects.</summary>
/// <remarks>"t" is DeclaredTags -- the activator's implied tags are never written, since they follow the activator.</remarks>
public static class ActivatableContent
{
    public const string NameKey = "n";

    public const string SpriteKey = "sp";

    public const string GlyphKey = "g";

    public const string GlyphColorKey = "gc";

    public const string TagsKey = "t";

    public const string EffectsKey = "fx";

    public const string ActivationEffectsKey = "ae";

    /// <summary>The spell an activator names (ISpellHoldingActivator).</summary>
    public const string HeldSpellKey = "sp";

    public const string ToggleKey = "tog";

    /// <summary>An activator's targeting, in a kind that has its own.</summary>
    public const string TargetingKey = "tg";

    /// <summary>An activator's timing, in a kind that has its own.</summary>
    public const string TimingKey = "tm";

    /// <summary>The activator's key, which each type writes after the leading fields.</summary>
    public const string ActivatorKey = "ac";

    public static IReadOnlyList<ContentField> LeadingFields { get; } =
    [
        ContentField.Guid(ContentTable.IdKey, "Id", isRequired: true),
        ContentField.Text(NameKey, "Name (unique display name)", isRequired: true),
        ContentField.Reference(SpriteKey, "Sprite", GameContent.SpritesTable),
        ContentGlyphs.Field(GlyphKey, ContentGlyphs.DisplayName),
        ContentColors.Field(GlyphColorKey, "Glyph colour"),
        ContentField.TagSet(TagsKey, "Tags", GameTagDomains.Activation),
        ContentField.ListOf<Effect>(EffectsKey, "Effects (what using it does to its targets; what a toggle holds while on; a scroll's are its spell's)", ContentFieldKind.Object),
    ];

    public static IReadOnlyList<ContentField> TrailingFields { get; } =
    [
        ContentField.Markup("d", "Description") with { IsMultiline = true },
        ContentField.Markup("su", "Summary"),
        ContentField.Object<ToggleSpec>(ActivatableContent.ToggleKey, "Toggle"),
        ContentField.ListOf<Effect>(ActivationEffectsKey, "Activation effects (the costs on the user to activate it: applied to whoever uses it, all or nothing, before anything else -- a mana drain, a health drain)", ContentFieldKind.Object),
    ];

    /// <param name="writesEffects">False for a definition whose effects aren't its own (a scroll's are its spell's), so they never reach its record.</param>
    public static void WriteLeading(ContentWriter writer, ActivatableDefinition value, bool writesEffects = true)
    {
        writer.Guid(ContentTable.IdKey, value.Id);
        writer.String(NameKey, value.Name);
        writer.OptionalGuid(SpriteKey, value.SpriteId);
        writer.String(GlyphKey, value.Glyph);
        writer.Color(GlyphColorKey, value.GlyphColor);
        writer.Tags(TagsKey, value.DeclaredTags);
        if (writesEffects)
        {
            writer.List(EffectsKey, value.Effects);
        }
    }

    public static void WriteTrailing(ContentWriter writer, ActivatableDefinition value)
    {
        writer.String("d", value.Description);
        writer.String("su", value.Summary);
        writer.Object(ActivatableContent.ToggleKey, value.Toggle);
        writer.List(ActivationEffectsKey, value.ActivationEffects);
    }
}
