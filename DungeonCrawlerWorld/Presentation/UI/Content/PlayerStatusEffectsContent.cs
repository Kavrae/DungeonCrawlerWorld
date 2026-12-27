using Engine.ECS.Systems;
using Engine.Tags;
using Engine.Text;
using FontStashSharp;
using Game.Content;
using Game.Modules.AbilityScores;
using Game.Modules.Actions.Activators;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatusEffects;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Content;

/// <summary>
/// The HUD's held effects, under the player's mana bar: everything the player holds as an icon, buffs on the top row and
/// debuffs on the bottom (the debuffs taking the top row while no buff is held), each row in the Health window's order --
/// status effects, then modifiers, then immunities (buffs) or the potion cooldown (debuffs), permanent before temporary.
/// </summary>
/// <remarks>
/// Modifiers other than ability-score ones (the Ability Score window's) share an icon by target, operation, condition tag
/// and polarity from any source; an immunity's icon is inside a shield; a status effect's stacks above one and the potion
/// cooldown's seconds are a badge in the icon's corner. A row that holds more than fits ends with a "+N" tile listing the
/// rest. Hovering an icon for PopupChrome.HoverTooltipDelayFrames shows the tooltip its Health window row shows
/// (HeldEffectTooltip). The rows are regrouped and reordered only when what is held changes (a signature of every held
/// effect without its time left); badges are refreshed in place every update.
/// </remarks>
/// <param name="simulationClock">"CurrentFrame" for every time left -- each is stored as an absolute deadline.</param>
public sealed class PlayerStatusEffectsContent(
    World world,
    HealthView healthView,
    StatModifierView statModifierView,
    ActionStateView actionStateView,
    ItemCatalog itemCatalog,
    GameplayTagRegistry gameplayTags,
    FontService fontService,
    SpriteSheetService spriteSheetService,
    StatusEffectDisplayRegistry statusEffectDisplays,
    SimulationClock simulationClock,
    ActionSourceNaming actionSourceNaming,
    TooltipController tooltipController,
    PointerState pointerState) : IElementContent
{
    /// <summary>An icon's side.</summary>
    public static readonly float IconSize = 24f;

    private const float IconSpacing = 1f;

    private const float RowSpacing = 2f;

    /// <summary>Always two rows tall, so the windows below never move.</summary>
    public static readonly Vector2 Size = new(PlayerResourceBarContent.Size.X, IconSize * 2f + RowSpacing);

    /// <summary>How many icons a row holds, a "+N" tile included.</summary>
    internal static int IconsPerRow => (int)((Size.X + IconSpacing) / (IconSize + IconSpacing));

    /// <summary>Neutral, so what is inside the shield is what stands out, in its own colour.</summary>
    private static readonly Color ImmunityShieldColor = new(210, 210, 220);

    /// <summary>The side of what an immunity's shield holds, as a share of the icon's.</summary>
    private const float ShieldedIconFraction = 0.54f;

    /// <summary>The side of the condition's icon in a modifier's corner: a size icons are made at.</summary>
    private const int ConditionIconPixels = 16;

    private const string BuffMarkGlyph = "▲";
    private const string DebuffMarkGlyph = "▼";

    private readonly EffectTextNames _names = new(gameplayTags, StatusEffects: statusEffectDisplays);

    private readonly List<StatusEffectType> _activeEffectTypes = [];
    private readonly List<StatModifierComponent> _statModifiers = [];
    private readonly List<ActiveImmunity> _immunities = [];
    private int _potionCooldownFramesRemaining;

    /// <summary>One held effect without its time left: what the rows are rebuilt on.</summary>
    private readonly record struct HeldSignature(HudHeldEffectKind Kind, StatusEffectType StatusEffect, StatModifierTarget Target, StatModifierOperation Operation, StatModifierPolarity Polarity, float Magnitude, GameplayTag ConditionTag, ActionSource Source, Guid ImmunityId, uint ExpiresAtFrame);

    private List<HeldSignature> _signature = [];
    private List<HeldSignature> _rowsBuiltFrom = [];

    private readonly List<HudHeldEffect> _topRow = [];
    private readonly List<HudHeldEffect> _bottomRow = [];

    private readonly List<HealthWindow.ModifierRow> _modifierRowsScratch = [];
    private readonly List<HealthWindow.ImmunityRow> _immunityRowsScratch = [];

    /// <summary>The top row's icons, in order, the "+N" tile's included.</summary>
    internal IReadOnlyList<HudHeldEffect> TopRow => _topRow;

    /// <summary>The bottom row's icons, in order.</summary>
    internal IReadOnlyList<HudHeldEffect> BottomRow => _bottomRow;

    /// <summary>A hovered icon: its row and column, and what it is (the "+N" tile when IsOverflow).</summary>
    private readonly record struct HoveredIcon(int Row, int Column, HudHeldEffect Effect, bool IsOverflow);

    private readonly HoverTimer<HoveredIcon?> _hoverTimer = new();

    private readonly KeyedCache<HeldEffectTooltip.StatusEffectKey, HeldEffectTooltipContent> _statusEffectPopup = new();
    private readonly KeyedCache<int, HeldEffectTooltipContent> _potionCooldownPopup = new();
    private readonly KeyedCache<(ImmunityDefinition Immunity, int? RemainingSeconds, long ShownSecond), HeldEffectTooltipContent> _immunityPopup = new();
    private readonly List<ActiveImmunity> _immunityInstancesScratch = [];

    /// <summary>The hovered modifier group's members as its popup was last built from: each with the time left as shown and no exact frames.</summary>
    private readonly List<HealthWindow.ModifierRow> _modifierPopupBuiltFrom = [];
    private readonly List<HealthWindow.ModifierRow> _modifierPopupMembers = [];
    private readonly List<HealthWindow.ModifierRow> _modifierPopupKey = [];
    private HeldEffectTooltipContent _modifierPopup;

    /// <summary>The icons the hovered "+N" tile stood for when its popup was last built.</summary>
    private readonly List<HudHeldEffect> _overflowPopupBuiltFrom = [];
    private readonly List<HudHeldEffect> _overflowPopupKey = [];
    private HeldEffectTooltipContent _overflowPopup;

    /// <summary>A badge's text and size, one per icon slot (row by column), the "+N" tile using the slot it stands in.</summary>
    private readonly KeyedCache<(int Number, bool IsOverflow), (string Text, Vector2 Size)>[] _badges =
        [.. Enumerable.Range(0, IconsPerRow * 2).Select(static _ => new KeyedCache<(int Number, bool IsOverflow), (string Text, Vector2 Size)>())];

    private Window _hostWindow = null!;
    private FontStashTextMeasurer _glyphFontMeasurer = null!;
    private FontStashTextMeasurer _shieldFontMeasurer = null!;
    private FontStashTextMeasurer _shieldedGlyphFontMeasurer = null!;
    private FontStashTextMeasurer _conditionGlyphFontMeasurer = null!;
    private SpriteFontBase _badgeFont = null!;
    private SpriteFontBase _markFont = null!;
    private Color _buffMarkColor;
    private Color _debuffMarkColor;

    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        _glyphFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(IconSize * GameFontChrome.PlayerStatusGlyphFontFraction)));
        _shieldFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(IconSize * GameFontChrome.PlayerStatusShieldFontFraction)));
        _shieldedGlyphFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(IconSize * GameFontChrome.PlayerStatusShieldedGlyphFontFraction)));
        _conditionGlyphFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont((int)(IconSize * GameFontChrome.PlayerStatusConditionGlyphFontFraction)));
        _badgeFont = fontService.GetFont((int)(IconSize * GameFontChrome.PlayerStatusBadgeFontFraction));
        _markFont = fontService.GetFont((int)(IconSize * GameFontChrome.PlayerStatusMarkFontFraction));
        _buffMarkColor = GameTextColors.ByName[GameTextColorNames.Positive];
        _debuffMarkColor = GameTextColors.ByName[GameTextColorNames.Negative];
    }

    public void Update(GameTime gameTime)
    {
        var playerEntityId = world.PlayerEntityId;
        if (playerEntityId < 0)
        {
            _activeEffectTypes.Clear();
            _statModifiers.Clear();
            _immunities.Clear();
            _potionCooldownFramesRemaining = 0;
        }
        else
        {
            StatusEffectQueries.GetActiveEffectTypes(statusEffectDisplays, playerEntityId, _activeEffectTypes);
            statModifierView.CopyStatModifiers(playerEntityId, _statModifiers);
            healthView.CopyImmunities(playerEntityId, _immunities);
            _potionCooldownFramesRemaining = actionStateView.TryGetPotionCooldown(playerEntityId, out var potionCooldown)
                ? PotionCooldownEffects.FramesRemaining(potionCooldown, simulationClock.CurrentFrame)
                : 0;
        }

        BuildSignature();
        if (!System.MemoryExtensions.SequenceEqual(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_signature), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_rowsBuiltFrom)))
        {
            (_signature, _rowsBuiltFrom) = (_rowsBuiltFrom, _signature);
            RebuildRows(playerEntityId);
        }

        RefreshBadges(_topRow, playerEntityId);
        RefreshBadges(_bottomRow, playerEntityId);
        UpdateHover(playerEntityId);
    }

    private void BuildSignature()
    {
        _signature.Clear();
        foreach (var effectType in _activeEffectTypes)
        {
            _signature.Add(new HeldSignature(HudHeldEffectKind.StatusEffect, effectType, default, default, default, 0f, default, default, Guid.Empty, 0));
        }

        foreach (var modifier in _statModifiers)
        {
            if (AbilityScoreMath.FromStatModifierTarget(modifier.Target) is null)
            {
                _signature.Add(new HeldSignature(HudHeldEffectKind.Modifier, default, modifier.Target, modifier.Operation, modifier.Polarity, modifier.Magnitude, modifier.ConditionTag, modifier.Source, Guid.Empty, modifier.ExpiresAtFrame));
            }
        }

        foreach (var immunity in _immunities)
        {
            _signature.Add(new HeldSignature(HudHeldEffectKind.Immunity, default, default, default, default, 0f, default, default, immunity.Immunity.Id, immunity.ExpiresAtFrame));
        }

        if (_potionCooldownFramesRemaining > 0)
        {
            _signature.Add(new HeldSignature(HudHeldEffectKind.PotionCooldown, default, default, default, default, 0f, default, default, Guid.Empty, 0));
        }
    }

    /// <summary>Groups and orders what is held into the two rows, as the Health window's Buffs and Debuffs columns order it.</summary>
    private void RebuildRows(int playerEntityId)
    {
        var now = simulationClock.CurrentFrame;
        var buffs = new List<(int KindOrder, HealthWindow.ColumnOrderKey Key, HudHeldEffect Effect)>();
        var debuffs = new List<(int KindOrder, HealthWindow.ColumnOrderKey Key, HudHeldEffect Effect)>();

        foreach (var effectType in _activeEffectTypes)
        {
            var row = HealthWindow.StatusEffectRowOf(statusEffectDisplays.TryGet(effectType, out var display) ? display : null, effectType, playerEntityId, now);
            var polarity = StatusEffectTypeFacts.PolarityOf(effectType);
            (polarity == StatModifierPolarity.Buff ? buffs : debuffs).Add((0, HealthWindow.ColumnOrderKeyOf(row),
                new HudHeldEffect(HudHeldEffectKind.StatusEffect, HeldEffectIcons.StatusEffect(effectType), polarity, StatusEffect: effectType)));
        }

        AddModifierGroups(buffs, StatModifierPolarity.Buff, now);
        AddModifierGroups(debuffs, StatModifierPolarity.Debuff, now);

        HealthWindow.BuildImmunityRows(_immunityRowsScratch, _immunities, now);
        foreach (var row in _immunityRowsScratch)
        {
            buffs.Add((2, HealthWindow.ColumnOrderKeyOf(row), new HudHeldEffect(HudHeldEffectKind.Immunity, HeldEffectIcons.Immunity(row.Immunity), StatModifierPolarity.Buff, Immunity: row.Immunity)));
        }

        if (_potionCooldownFramesRemaining > 0)
        {
            debuffs.Add((2, new HealthWindow.ColumnOrderKey(_potionCooldownFramesRemaining, string.Empty, StatModifierOperation.Additive, 0f),
                new HudHeldEffect(HudHeldEffectKind.PotionCooldown, default, StatModifierPolarity.Debuff)));
        }

        _topRow.Clear();
        _bottomRow.Clear();
        AddInOrder(buffs.Count > 0 ? _topRow : _bottomRow, buffs);
        AddInOrder(buffs.Count > 0 ? _bottomRow : _topRow, debuffs);
    }

    /// <summary>The polarity's modifiers, one icon per target, operation and condition tag whatever their source: ordered by the first member in the Health window's order, permanent while any member is.</summary>
    private void AddModifierGroups(List<(int KindOrder, HealthWindow.ColumnOrderKey Key, HudHeldEffect Effect)> destination, StatModifierPolarity polarity, long now)
    {
        HealthWindow.BuildModifierRows(_modifierRowsScratch, _statModifiers, polarity, now);
        _modifierRowsScratch.Sort((first, second) => HealthWindow.ColumnOrder.Instance.Compare(HealthWindow.ColumnOrderKeyOf(first, _names), HealthWindow.ColumnOrderKeyOf(second, _names)));

        var firstGroupIndex = destination.Count;
        foreach (var row in _modifierRowsScratch)
        {
            var groupIndex = -1;
            for (var index = firstGroupIndex; index < destination.Count; index++)
            {
                var effect = destination[index].Effect;
                if (effect.IsGroupOf(row))
                {
                    groupIndex = index;
                    break;
                }
            }

            if (groupIndex < 0)
            {
                var first = row with { RemainingSeconds = null, RemainingDurationFrames = null };
                destination.Add((1, HealthWindow.ColumnOrderKeyOf(row, _names),
                    new HudHeldEffect(HudHeldEffectKind.Modifier, HeldEffectIcons.Modifier(row.Target, polarity, row.ConditionTag), polarity, FirstModifier: first, ModifierCount: 1, ConditionIcon: HeldEffectIcons.DamageType(row.ConditionTag))));
                continue;
            }

            var (kindOrder, key, groupEffect) = destination[groupIndex];
            var remainingFrames = key.RemainingFrames is { } groupFrames && row.RemainingDurationFrames is { } rowFrames ? System.Math.Max(groupFrames, rowFrames) : (int?)null;
            destination[groupIndex] = (kindOrder, key with { RemainingFrames = remainingFrames }, groupEffect with { ModifierCount = groupEffect.ModifierCount + 1 });
        }
    }

    private static void AddInOrder(List<HudHeldEffect> row, List<(int KindOrder, HealthWindow.ColumnOrderKey Key, HudHeldEffect Effect)> entries)
    {
        foreach (var entry in entries.OrderBy(static entry => entry.KindOrder).ThenBy(static entry => entry.Key, HealthWindow.ColumnOrder.Instance))
        {
            row.Add(entry.Effect);
        }
    }

    private void RefreshBadges(List<HudHeldEffect> row, int playerEntityId)
    {
        for (var index = 0; index < row.Count; index++)
        {
            var effect = row[index];
            var refreshed = effect.Kind switch
            {
                HudHeldEffectKind.StatusEffect => RefreshStatusEffect(effect, playerEntityId),
                HudHeldEffectKind.PotionCooldown => effect with { Badge = PotionCooldownEffects.RemainingSeconds(_potionCooldownFramesRemaining) },
                _ => effect,
            };

            if (refreshed != effect)
            {
                row[index] = refreshed;
            }
        }
    }

    private HudHeldEffect RefreshStatusEffect(HudHeldEffect effect, int playerEntityId)
    {
        var stackCount = playerEntityId < 0 ? 0 : StatusEffectQueries.CountStacks(statusEffectDisplays, playerEntityId, effect.StatusEffect);
        var showsCount = statusEffectDisplays.TryGet(effect.StatusEffect, out var display) && display.MaxStacks > 1 && stackCount > 1;
        return effect with { StackCount = stackCount, Badge = showsCount ? stackCount : null };
    }

    private static int VisibleCount(IReadOnlyList<HudHeldEffect> row) => row.Count <= IconsPerRow ? row.Count : IconsPerRow - 1;

    private IReadOnlyList<HudHeldEffect> RowAt(int rowIndex) => rowIndex == 0 ? _topRow : _bottomRow;

    /// <summary>Shows the hovered icon's tooltip once it has been hovered for PopupChrome.HoverTooltipDelayFrames, and hides it as soon as the cursor leaves or the effect is gone.</summary>
    private void UpdateHover(int playerEntityId)
    {
        var hoveredIcon = FindHoveredIcon();
        var hoveredFrames = _hoverTimer.Update(hoveredIcon);

        if (hoveredIcon is not { } icon || hoveredFrames < PopupChrome.HoverTooltipDelayFrames || !TryGetPopup(icon, playerEntityId, out var popup))
        {
            tooltipController.Hide(this);
            return;
        }

        tooltipController.Show(this, IconScreenRectangle(icon.Row, icon.Column), PopupAnchor.South, PopupChrome.AbilityScorePopupGap, ModifierDisplayFormatting.SourcePopupMaximumSize, popup.Body, popup.Title, popup.Rows, useFixedWidth: true);
    }

    /// <summary>The icon under the cursor, or null when the cursor is over none (between icons, past a row's last, or off this window).</summary>
    private HoveredIcon? FindHoveredIcon()
    {
        if (!_hostWindow.IsPointerOver)
        {
            return null;
        }

        var cursor = _hostWindow.ToContentLocal(new Vector2(pointerState.CursorPosition.X, pointerState.CursorPosition.Y));
        if (cursor.X < 0 || cursor.Y < 0)
        {
            return null;
        }

        var rowStride = IconSize + RowSpacing;
        var rowIndex = (int)(cursor.Y / rowStride);
        var columnStride = IconSize + IconSpacing;
        var column = (int)(cursor.X / columnStride);
        if (rowIndex > 1 || cursor.Y - rowIndex * rowStride >= IconSize || cursor.X - column * columnStride >= IconSize)
        {
            return null;
        }

        var row = RowAt(rowIndex);
        var visibleCount = VisibleCount(row);
        if (column < visibleCount)
        {
            return new HoveredIcon(rowIndex, column, row[column].Identity, IsOverflow: false);
        }

        return column == visibleCount && row.Count > visibleCount ? new HoveredIcon(rowIndex, column, default, IsOverflow: true) : null;
    }

    private bool TryGetPopup(HoveredIcon icon, int playerEntityId, out HeldEffectTooltipContent popup)
    {
        popup = default;
        if (icon.IsOverflow)
        {
            popup = OverflowPopup(RowAt(icon.Row));
            return true;
        }

        if (playerEntityId < 0)
        {
            return false;
        }

        switch (icon.Effect.Kind)
        {
            case HudHeldEffectKind.StatusEffect:
                if (!HeldEffectTooltip.TryDescribeStatusEffect(statusEffectDisplays, actionSourceNaming, playerEntityId, icon.Effect.StatusEffect, simulationClock.CurrentFrame, out var statusEffectKey))
                {
                    return false;
                }

                popup = _statusEffectPopup.Get(statusEffectKey, actionSourceNaming, static (key, naming) => HeldEffectTooltip.StatusEffect(key, naming));
                return true;

            case HudHeldEffectKind.Modifier:
                return TryGetModifierPopup(icon.Effect, playerEntityId, out popup);

            case HudHeldEffectKind.Immunity:
                return TryGetImmunityPopup(icon.Effect.Immunity!, playerEntityId, out popup);

            case HudHeldEffectKind.PotionCooldown:
                if (_potionCooldownFramesRemaining == 0)
                {
                    return false;
                }

                popup = _potionCooldownPopup.Get(PotionCooldownEffects.RemainingSeconds(_potionCooldownFramesRemaining), itemCatalog, static (seconds, catalog) => HeldEffectTooltip.PotionCooldown(catalog, seconds));
                return true;

            default:
                return false;
        }
    }

    /// <summary>The group's tooltip from its members as of now, rebuilt only when a member or the time it shows changes.</summary>
    private bool TryGetModifierPopup(HudHeldEffect group, int playerEntityId, out HeldEffectTooltipContent popup)
    {
        popup = default;
        HealthWindow.BuildModifierRows(_modifierRowsScratch, _statModifiers, group.Polarity, simulationClock.CurrentFrame);

        _modifierPopupMembers.Clear();
        _modifierPopupKey.Clear();
        foreach (var row in _modifierRowsScratch)
        {
            if (group.IsGroupOf(row))
            {
                _modifierPopupMembers.Add(row);
                _modifierPopupKey.Add(row with { RemainingSeconds = ModifierDisplayFormatting.RemainingSecondsShown(row.RemainingDurationFrames), RemainingDurationFrames = null });
            }
        }

        if (_modifierPopupMembers.Count == 0)
        {
            return false;
        }

        if (!_modifierPopupKey.SequenceEqual(_modifierPopupBuiltFrom))
        {
            _modifierPopupBuiltFrom.Clear();
            _modifierPopupBuiltFrom.AddRange(_modifierPopupKey);
            _modifierPopupMembers.Sort((first, second) => HealthWindow.ColumnOrder.Instance.Compare(HealthWindow.ColumnOrderKeyOf(first, _names), HealthWindow.ColumnOrderKeyOf(second, _names)));
            _modifierPopup =HeldEffectTooltip.ModifierGroup(_modifierPopupMembers, playerEntityId, actionSourceNaming, _names);
        }

        popup = _modifierPopup;
        return true;
    }

    private bool TryGetImmunityPopup(ImmunityDefinition immunity, int playerEntityId, out HeldEffectTooltipContent popup)
    {
        popup = default;
        var now = simulationClock.CurrentFrame;
        foreach (var held in _immunities)
        {
            if (held.Immunity.Id != immunity.Id)
            {
                continue;
            }

            var remainingSeconds = held.ExpiresAtFrame == FrameDeadline.Never ? (int?)null : (int)System.Math.Ceiling(FrameDeadline.Remaining(held.ExpiresAtFrame, now) / (float)Game.GameFrameRate.FramesPerSecond);
            popup = _immunityPopup.Get((held.Immunity, remainingSeconds, now / Game.GameFrameRate.FramesPerSecond), (this, playerEntityId), static (key, context) => context.Item1.BuildImmunityPopup(key.Immunity, key.RemainingSeconds, context.playerEntityId));
            return true;
        }

        return false;
    }

    private HeldEffectTooltipContent BuildImmunityPopup(ImmunityDefinition immunity, int? remainingSeconds, int playerEntityId)
    {
        healthView.CopyImmunityInstances(playerEntityId, immunity.Id, _immunityInstancesScratch);
        return HeldEffectTooltip.Immunity(immunity, remainingSeconds, HealthWindow.BuildImmunitySourceRows(_immunityInstancesScratch, actionSourceNaming, playerEntityId, simulationClock.CurrentFrame), _names);
    }

    /// <summary>The "+N" tile's tooltip: "N more", then the title of each icon it stands for, one line each.</summary>
    private HeldEffectTooltipContent OverflowPopup(IReadOnlyList<HudHeldEffect> row)
    {
        _overflowPopupKey.Clear();
        for (var index = VisibleCount(row); index < row.Count; index++)
        {
            _overflowPopupKey.Add(row[index]);
        }

        if (!_overflowPopupKey.SequenceEqual(_overflowPopupBuiltFrom))
        {
            _overflowPopupBuiltFrom.Clear();
            _overflowPopupBuiltFrom.AddRange(_overflowPopupKey);

            var body = new FormattedTextBuilder();
            for (var index = 0; index < _overflowPopupKey.Count; index++)
            {
                if (index > 0)
                {
                    body.Append("\n");
                }

                body.Append(TitleOf(_overflowPopupKey[index]));
            }

            _overflowPopup = new HeldEffectTooltipContent($"{_overflowPopupKey.Count} more", body.Build(), []);
        }

        return _overflowPopup;
    }

    /// <summary>An icon's name as its tooltip's title words it.</summary>
    internal FormattedText TitleOf(HudHeldEffect effect) => effect.Kind switch
    {
        HudHeldEffectKind.StatusEffect => HealthWindow.FormatStatusEffectRow(new HealthWindow.StatusEffectRow(effect.StatusEffect, RemainingSeconds: null, effect.StackCount)),
        HudHeldEffectKind.Modifier when effect.ModifierCount == 1 => HealthWindow.FormatModifierRow(effect.FirstModifier, _names),
        HudHeldEffectKind.Modifier => HeldEffectTooltip.TitleOfModifier(effect.ModifierTarget, effect.FirstModifier.Operation, effect.FirstModifier.Magnitude, effect.ConditionTag, _names),
        HudHeldEffectKind.Immunity => EffectFormatting.FormatImmunity(effect.Immunity!),
        _ => HealthWindow.FormatPotionCooldown(itemCatalog),
    };

    private static Vector2 IconLocalPosition(int rowIndex, int column) =>
        new(column * (IconSize + IconSpacing), rowIndex * (IconSize + RowSpacing));

    private Rectangle IconScreenRectangle(int rowIndex, int column)
    {
        var origin = _hostWindow.ContentDrawOrigin + IconLocalPosition(rowIndex, column);
        return new Rectangle((int)origin.X, (int)origin.Y, (int)IconSize, (int)IconSize);
    }

    public void DrawContent(GameTime gameTime)
    {
        var spriteBatch = _hostWindow.Render.Batch;
        DrawRow(spriteBatch, 0, _topRow);
        DrawRow(spriteBatch, 1, _bottomRow);
    }

    private void DrawRow(SpriteEffectBatch spriteBatch, int rowIndex, List<HudHeldEffect> row)
    {
        var size = new Vector2(IconSize, IconSize);
        var visibleCount = VisibleCount(row);
        for (var column = 0; column < visibleCount; column++)
        {
            DrawIcon(spriteBatch, IconLocalPosition(rowIndex, column), size, row[column], BadgeOf(rowIndex, column));
        }

        if (row.Count > visibleCount)
        {
            var origin = IconLocalPosition(rowIndex, visibleCount);
            DrawIconBackground(spriteBatch, origin, size);
            var (text, textSize) = BadgeOf(rowIndex, visibleCount).Get((row.Count - visibleCount, true), _badgeFont, BuildBadge);
            ContrastTextRenderer.Draw(spriteBatch, _badgeFont, text, origin + (size - textSize) / 2f);
        }
    }

    private KeyedCache<(int Number, bool IsOverflow), (string Text, Vector2 Size)> BadgeOf(int rowIndex, int column) => _badges[rowIndex * IconsPerRow + column];

    private static (string Text, Vector2 Size) BuildBadge((int Number, bool IsOverflow) key, SpriteFontBase font)
    {
        var text = key.IsOverflow ? $"+{key.Number}" : key.Number.ToString();
        return (text, font.MeasureString(text));
    }

    private void DrawIcon(SpriteEffectBatch spriteBatch, Vector2 origin, Vector2 size, HudHeldEffect effect, KeyedCache<(int Number, bool IsOverflow), (string Text, Vector2 Size)> badgeCache)
    {
        DrawIconBackground(spriteBatch, origin, size);

        if (effect.Kind == HudHeldEffectKind.PotionCooldown)
        {
            if (itemCatalog.TryGet(BuiltInItemIds.HealthPotion, out var healthPotion))
            {
                SpriteOrGlyphRenderer.DrawSmall(spriteBatch, spriteSheetService, spriteSheetService.Sprites.FirstOrNull(healthPotion.SpriteId), _glyphFontMeasurer, healthPotion.Glyph, healthPotion.GlyphColor, origin, size);
            }
        }
        else if (effect.Icon.Mark == HeldEffectIconMark.InsideShield)
        {
            DrawInsideShield(spriteBatch, origin, size, effect.Icon);
        }
        else
        {
            SpriteOrGlyphRenderer.DrawSmall(spriteBatch, spriteSheetService, spriteSheetService.Sprites.FirstOrNull(effect.Icon.SpriteId), _glyphFontMeasurer, effect.Icon.Glyph, effect.Icon.Color, origin, size);
        }

        switch (effect.Icon.Mark)
        {
            case HeldEffectIconMark.Buff:
                DrawMark(spriteBatch, origin, size, BuffMarkGlyph, _buffMarkColor);
                break;
            case HeldEffectIconMark.Debuff:
                DrawMark(spriteBatch, origin, size, DebuffMarkGlyph, _debuffMarkColor);
                break;
        }

        if (effect.ConditionIcon is { } conditionIcon)
        {
            DrawConditionIcon(spriteBatch, origin, size, conditionIcon);
        }

        if (effect.Badge is { } badge)
        {
            var (text, textSize) = badgeCache.Get((badge, false), _badgeFont, BuildBadge);
            ContrastTextRenderer.Draw(spriteBatch, _badgeFont, text, origin + size - textSize);
        }
    }

    /// <summary>Whether a modifier helps or hurts, as a small arrow in the icon's top-right corner.</summary>
    private void DrawMark(SpriteEffectBatch spriteBatch, Vector2 origin, Vector2 size, string glyph, Color color)
    {
        var markSize = new Vector2(size.X * GameFontChrome.PlayerStatusMarkFontFraction, size.Y * GameFontChrome.PlayerStatusMarkFontFraction);
        ContrastTextRenderer.Draw(spriteBatch, _markFont, glyph, new Vector2(origin.X + size.X - markSize.X, origin.Y), fillColor: color);
    }

    /// <summary>The damage type a modifier is limited to, on a dark patch in the icon's bottom-left corner, so it reads over the modifier's own sprite.</summary>
    private void DrawConditionIcon(SpriteEffectBatch spriteBatch, Vector2 origin, Vector2 size, HeldEffectIcon conditionIcon)
    {
        var conditionSize = new Vector2(ConditionIconPixels, ConditionIconPixels);
        var conditionOrigin = new Vector2(origin.X, origin.Y + size.Y - conditionSize.Y);
        spriteBatch.FillRectangle(new Rectangle((int)conditionOrigin.X, (int)conditionOrigin.Y, (int)conditionSize.X, (int)conditionSize.Y), WindowPalette.PanelBackgroundColor);
        SpriteOrGlyphRenderer.DrawSmall(spriteBatch, spriteSheetService, spriteSheetService.Sprites.FirstOrNull(conditionIcon.SpriteId), _conditionGlyphFontMeasurer, conditionIcon.Glyph, conditionIcon.Color, conditionOrigin, conditionSize);
    }

    /// <summary>An immunity's shield, with what it stops inside: a little above the middle, where the shield is widest.</summary>
    private void DrawInsideShield(SpriteEffectBatch spriteBatch, Vector2 origin, Vector2 size, HeldEffectIcon icon)
    {
        SpriteOrGlyphRenderer.DrawSmall(spriteBatch, spriteSheetService, spriteSheetService.Sprites.FirstOrNull(PresentationSpriteIds.ImmunityShield), _shieldFontMeasurer, HeldEffectIcons.ShieldGlyph, ImmunityShieldColor, origin, size);

        var shieldedSize = new Vector2(MathF.Round(size.X * ShieldedIconFraction), MathF.Round(size.Y * ShieldedIconFraction));
        var shieldedOrigin = origin + new Vector2(MathF.Round((size.X - shieldedSize.X) / 2f), MathF.Round((size.Y - shieldedSize.Y) / 2f) - 1f);
        SpriteOrGlyphRenderer.DrawSmall(spriteBatch, spriteSheetService, spriteSheetService.Sprites.FirstOrNull(icon.SpriteId), _shieldedGlyphFontMeasurer, icon.Glyph, icon.Color, shieldedOrigin, shieldedSize);
    }

    /// <summary>The square dark tile with a 1px grey border under every icon, so an icon reads in the colour its name is written in on the game's dark panels (HeldEffectIcon.Color).</summary>
    private static void DrawIconBackground(SpriteEffectBatch spriteBatch, Vector2 origin, Vector2 size)
    {
        var outerRectangle = new Rectangle((int)origin.X, (int)origin.Y, (int)size.X, (int)size.Y);
        spriteBatch.FillRectangle(outerRectangle, WindowPalette.GridSquareBase);
        spriteBatch.FillRectangle(new Rectangle(outerRectangle.X + 1, outerRectangle.Y + 1, outerRectangle.Width - 2, outerRectangle.Height - 2), WindowPalette.PanelBackgroundColor);
    }
}
