using Game;
using Engine.ECS.Systems;
using Engine.Tags;
using Engine.Text;
using FontStashSharp;
using Game.Modules.AbilityScores;
using Game.Modules.Actions.Activators;
using Game.Modules.Burning;
using Game.Modules.Burning.Components;
using Game.Modules.Health;
using Game.Modules.Inventory;
using Game.Modules.Immunity;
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
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI;

/// <summary>
/// The click-opened detail counterpart to the player health bar's own hover popup
/// (PlayerHealthHoverContent). Three independently-scrolling columns (built the same "fixed-size
/// sub-window, own ChildElementTileMode.Vertical" way AbilityScoreWindow.BuildColumns builds its
/// own 5): the first is one section per body part (a resource bar below each part's own TextDivider
/// header), with no header of its own since the window's title already says Health; Buffs is the buff
/// status effects, then the buff modifiers and immunities; Debuffs is the debuff status effects, then the
/// potion cooldown, then the debuff modifiers -- a status effect's column is its polarity
/// (StatusEffectTypeFacts.PolarityOf), so no row is coloured for it: every row is white body text in
/// Item Details' words (EffectFormatting.FormatModifier/FormatStatusEffect), only its keyword coloured,
/// and every header is white. Every row is one line, cut with "..." if the column can't hold it, and reads as the line Item Details grants the same effect with, its duration in brackets ("5 Poison (18s)", "Fire Immunity (5m)"). Buffs and Debuffs list permanent effects first, then a gap, then temporary ones (ColumnOrder). Section-divider
/// style borrowed from ItemDetailsWindow (dark PanelBackgroundColor background,
/// TextDivider headers), the same template every future detail window in this
/// codebase should reach for. The Debuffs column's status effects are the entity-scoped effects
/// (StatusEffectQueries/StatusEffectDisplayRegistry -- Poison, Paralysis, entity-scoped Burning)
/// plus, appended after them, an active potion cooldown (PotionCooldownComponent isn't a
/// StatusEffectType/stacking status effect at all -- see PlayerStatusEffectsContent's own doc
/// comment -- so it gets its own line, keyed to the Health Potion's colour, rather than a
/// StatusEffectRow); a body-part-scoped Burning instead shows its own line under that one part's own bar,
/// not repeated under every part. Buffs/Debuffs list every active StatModifierComponent on the
/// entity except one targeting an ability score -- those are AbilityScoreWindow's own territory
/// (see AbilityScoreModifierFormatter), shown there instead of duplicated here. The Buffs section
/// also lists every immunity the entity holds, once each, with the time its longest-lasting instance has left; its popup says what it stops (EffectFormatting.DescribeImmunity, the tooltip its grant's line carries) and lists every source holding it, each with its own time left (BuildImmunitySourceRows) (immunity has no Debuffs-section
/// counterpart -- it's unconditionally beneficial). The Buffs and Debuffs headers are always shown,
/// even with nothing active under them. Hovering a stat-modifier, status-effect or immunity row (a body part's burning line
/// included) shows where it came from, in the popup AbilityScoreWindow shows for a modifier.
/// </summary>
/// <param name="simulationClock">"CurrentFrame" for every remaining-duration line -- timers store absolute deadlines.</param>
public sealed class HealthWindow(
    ElementServices services,
    HealthView healthView,
    StatModifierView statModifierView,
    ActionStateView actionStateView,
    EntityBodyParts bodyParts,
    StatusEffectDisplayRegistry statusEffectDisplays,
    ItemCatalog itemCatalog,
    GameplayTagRegistry gameplayTags,
    SimulationClock simulationClock,
    ActionSourceNaming actionSourceNaming,
    TooltipController tooltipController)
    : Window(services)
{
    private static readonly Color BodyTextColor = Color.White;


    private long CurrentFrame => simulationClock.CurrentFrame;

    private const float RowHeight = 18f;
    private const float BarHeight = 14f;

    /// <summary>Matches InspectionWindowContent.BuildHealthRowIfPresent's own bar-narrower-than-its-row convention, just centered at a wider fraction since this bar has nothing to sit beside (the part's name lives in its own TextDivider header above, not next to the bar).</summary>
    private const float BarWidthFraction = 0.9f;

    /// <summary>Small breathing room between one body part's bar and the next part's own TextDivider header -- not added before the first part or after the last, only between consecutive ones.</summary>
    private const float BodyPartSpacing = 6f;

    /// <summary>Gap between a body part's own TextDivider header and its bar below -- fixes the two visually overlapping at RowHeight/BarHeight's default tiling.</summary>
    private const float BodyPartBarTopSpacing = 2f;

    /// <summary>Gap above every TextDivider (section header or body part header alike) -- extra breathing room from whatever content precedes it, on top of BodyPartSpacing's own between-parts gap.</summary>
    private const float DividerTopSpacing = 4f;

    /// <summary>Section-divider width fraction and label text position -- the exact values ItemDetailsWindow.BuildDivider's own labeled call sites (Effects/Activation) use, reused here so both windows' headers read as the same visual language.</summary>
    private const float DividerWidthFraction = 0.95f;
    private const float DividerLabelTextPosition = 0.125f;

    /// <summary>Text-refresh cadence for live remaining-duration numbers and bar fractions -- same cadence InspectionWindowContent's own admin dump uses (AdminDumpRefreshInterval), since both refresh continuously-changing component values without needing to rebuild structure every frame.</summary>
    private const int TextRefreshInterval = 10;

    /// <summary>Gap between neighbouring columns -- same role as AbilityScoreWindow.ColumnGap, just between 3 columns instead of 5.</summary>
    private const float ColumnGap = 6f;

    private const int ColumnCount = 3;

    /// <summary>TextWindow.ContentFont defaults to 12 only the first time a pooled instance is ever truly constructed -- a settable property, not reset by Build/Configure, so a recycled instance keeps whatever size its *previous* consumer last set (see Dropdown/GridControl/TabbedContent's own ".ContentFont = _font" call sites, each with the same "must match" comment). Cached once and assigned explicitly in AddTextRow so a row's size never depends on what the pool handed back.</summary>
    private readonly SpriteFontBase _bodyFont = services.FontService.GetFont(FontChrome.DefaultFontSize);

    private readonly EntityBodyParts _bodyParts = bodyParts;

    private readonly EffectTextNames _names = new(gameplayTags, StatusEffects: statusEffectDisplays);

    private readonly List<StatModifierComponent> _statModifiersScratch = [];
    private readonly List<BodyPartBurningTimerComponent> _bodyPartBurningTimersScratch = [];
    private readonly List<ActiveImmunity> _immunitiesScratch = [];

    private readonly List<BodyPartRow> _bodyPartRows = [];
    private readonly List<StatusEffectRow> _buffStatusEffectRows = [];
    private readonly List<StatusEffectRow> _debuffStatusEffectRows = [];
    private readonly List<ModifierRow> _buffRows = [];
    private readonly List<ModifierRow> _debuffRows = [];
    private readonly List<ImmunityRow> _immunityRows = [];
    private readonly List<StatusEffectType> _activeEffectTypesScratch = [];
    private readonly List<FractionBarElement> _bodyPartBars = [];
    private readonly List<TextWindow> _buffStatusEffectRowWindows = [];
    private readonly List<TextWindow> _debuffStatusEffectRowWindows = [];
    private readonly List<TextWindow> _buffRowWindows = [];
    private readonly List<TextWindow> _debuffRowWindows = [];
    private readonly List<TextWindow> _immunityRowWindows = [];
    private readonly List<TextWindow?> _bodyPartStatusEffectRowWindows = [];
    private TextWindow? _potionCooldownRowWindow;

    // Last-seen structural signature for each section, compared (not version-watched -- see
    // Update's own comment for why) every frame to decide whether a real rebuild is warranted.
    private readonly List<StatusEffectType> _previousActiveEffectTypes = [];
    private readonly List<byte> _activeBurningPartIdsScratch = [];
    private readonly List<byte> _previousActiveBurningPartIds = [];
    private readonly List<ModifierSignature> _activeModifierSignatureScratch = [];
    private readonly List<ModifierSignature> _previousModifierSignature = [];
    private readonly List<Guid> _activeImmunityTypesScratch = [];
    private readonly List<Guid> _previousActiveImmunityTypes = [];
    private bool _previousHasPotionCooldown;

    private Window _healthColumn = null!;
    private Window _buffColumn = null!;
    private Window _debuffColumn = null!;

    private int _entityId;

    private const long NotRead = -1;

    /// <summary>How many times Update has run: what the immunity reads below are kept for, so each is read once an update however many rows and popups ask.</summary>
    private long _updateCount;

    private long _immunitiesReadOnUpdate = NotRead;

    private long _immunityRowsBuiltOnUpdate = NotRead;
    private int _framesSinceLastTextRefresh;

    private HoveredRow? _hoveredRow;
    private int _hoveredFrames;

    /// <summary>Which list a hovered row is in.</summary>
    private enum HoveredRowKind
    {
        BuffStatusEffect,
        DebuffStatusEffect,
        BodyPartBurning,
        Buff,
        Debuff,

        Immunity,

        /// <summary>Highlighted on hover, but records no source, so it has no popup.</summary>
        PotionCooldown,
    }

    /// <summary>The row currently drawn with the hover highlight, to clear it when the cursor moves on.</summary>
    private TextWindow? _highlightedRowWindow;

    /// <summary>A row under the cursor, by where it sits rather than by its element, so the popup stays up across a rebuild that leaves the row in place.</summary>
    private readonly record struct HoveredRow(HoveredRowKind Kind, int Index);

    /// <summary>Just records entityId -- must be called after CreateElement but before Initialize, same contract as AbilityScoreWindow.Configure.</summary>
    public void Configure(int entityId)
    {
        _entityId = entityId;
        _immunitiesReadOnUpdate = NotRead;
        _immunityRowsBuiltOnUpdate = NotRead;
    }

    private IReadOnlyList<StatModifierComponent> ReadStatModifiers()
    {
        statModifierView.CopyStatModifiers(_entityId, _statModifiersScratch);
        return _statModifiersScratch;
    }

    private IReadOnlyList<BodyPartBurningTimerComponent> ReadBodyPartBurningTimers()
    {
        healthView.CopyBodyPartBurningTimers(_entityId, _bodyPartBurningTimersScratch);
        return _bodyPartBurningTimersScratch;
    }

    private IReadOnlyList<ActiveImmunity> ReadImmunities()
    {
        if (_immunitiesReadOnUpdate != _updateCount)
        {
            healthView.CopyImmunities(_entityId, _immunitiesScratch);
            _immunitiesReadOnUpdate = _updateCount;
        }

        return _immunitiesScratch;
    }

    private PotionCooldownComponent? ReadPotionCooldown() => actionStateView.TryGetPotionCooldown(_entityId, out var potionCooldown) ? potionCooldown : null;

    /// <summary>
    /// Built here, not in Configure, for the same reason AbilityScoreWindow.BuildColumns is --
    /// ContentSize isn't real until Element.Initialize's own MeasureAndArrange has run. Primes
    /// the previous-signature snapshots against this same initial build so Update's own
    /// change-check doesn't immediately see the priming call itself as a change and rebuild a
    /// second time -- same priming AbilityScoreWindow.OnChildrenInitialized does for its own
    /// watchers.
    /// </summary>
    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();

        BuildColumns();
        RebuildContent();
        StatusEffectQueries.GetActiveEffectTypes(statusEffectDisplays, _entityId, _previousActiveEffectTypes);
        BuildBurningPartIds(_previousActiveBurningPartIds, _bodyParts, ReadBodyPartBurningTimers(), _entityId, CurrentFrame);
        BuildModifierSignature(_previousModifierSignature, ReadStatModifiers());
        BuildActiveImmunityTypes(_previousActiveImmunityTypes, ReadImmunities());
        _previousHasPotionCooldown = TryGetPotionCooldownLine(ReadPotionCooldown(), itemCatalog, CurrentFrame, out _);
    }

    /// <summary>
    /// Three fixed-size, independently-scrolling sub-windows sitting side by side -- built once,
    /// here, not re-created by RebuildContent (only their own children churn as content changes).
    /// Mirrors AbilityScoreWindow.BuildColumns' own reasoning for why this can't happen any
    /// earlier than OnChildrenInitialized (ContentSize isn't real before MeasureAndArrange has
    /// run). Also subscribes to this window's own Resized here (not unsubscribed on close -- see
    /// ElementPoolService.CloseElement's own reflection-based event cleanup) so a user drag-resize
    /// (Element.SetBounds, changing this window's own OriginalSize directly) reflows every column
    /// too -- see HandleResized's own doc comment for why that's required, not optional polish.
    /// </summary>
    private void BuildColumns()
    {
        _healthColumn = BuildColumn(0);
        _buffColumn = BuildColumn(1);
        _debuffColumn = BuildColumn(2);

        Resized += HandleResized;
        Closed += _ => tooltipController.Hide(this);
    }

    /// <summary>
    /// Every column is Fixed-size/Fixed-position -- they don't reflow on their own just because
    /// this window's own ContentSize changed. A user drag-resize sets this window's own
    /// OriginalSize directly (Element.SetBounds, via UiInputController's resize-drag handling),
    /// which only reaches a child as the space Measure offers it, clamped against that child's own
    /// still-stale OriginalSize/RelativePosition -- it never actually moves or regrows the child.
    /// Left unfixed: shrinking this window left a later column's stale (too-large) RelativePosition.X
    /// in place, driving its own available width negative and corrupting its Measure/RetileChildren
    /// pass (the reported bug -- column scrolling breaking, rows overlapping); growing this window
    /// just left dead space with neither column any bigger. So the same layout math re-runs on every
    /// Resized and pushes it into every column via SetBounds.
    /// </summary>
    private void HandleResized(Element _)
    {
        ApplyColumnLayout(_healthColumn, 0);
        ApplyColumnLayout(_buffColumn, 1);
        ApplyColumnLayout(_debuffColumn, 2);
    }

    private void ApplyColumnLayout(Window column, int columnIndex)
    {
        var (position, columnSize) = ComputeColumnLayout(columnIndex);
        column.SetBounds(position, columnSize);
    }

    private Window BuildColumn(int columnIndex)
    {
        var (position, columnSize) = ComputeColumnLayout(columnIndex);

        var column = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = columnSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        AddChild(column);
        return column;
    }

    private (Vector2 Position, Vector2 ColumnSize) ComputeColumnLayout(int columnIndex)
    {
        var columnWidth = (ContentSize.X - ColumnGap * (ColumnCount - 1)) / ColumnCount;
        var columnSize = new Vector2(columnWidth, ContentSize.Y);
        return (new Vector2((columnWidth + ColumnGap) * columnIndex, 0), columnSize);
    }

    /// <summary>
    /// Rebuilds only when the *set* of visible rows actually changed (an effect type or a
    /// burning part appearing/disappearing), not on every raw pool mutation -- unlike
    /// MultiComponentPool.GetEntityVersion (what this used to watch via VersionWatcher), which
    /// bumps on every Add *and* Remove, including the routine "consume one stack, decrement the
    /// count" Remove every BurningSystem/PoisonSystem/BodyPartBurningSystem tick already does
    /// while an effect is simply ticking along unchanged. That made RebuildContent (which closes
    /// and recreates every divider/bar/row) fire on every ~1-second tick of any active effect
    /// instead of only on a real grant/expiry, starving the cheaper RefreshRowValues text-only
    /// path of ever actually running while this window was open. GetActiveEffectTypes/
    /// BuildBurningPartIds are both keyed off presence (a type is or isn't active; a part is or
    /// isn't currently burning), so they're stable frame to frame across a tick that only changes
    /// a stack count, and only actually differ on a genuine appearance/disappearance.
    /// </summary>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        _updateCount++;

        RefreshContent();
        UpdateHover();
    }

    private void RefreshContent()
    {
        StatusEffectQueries.GetActiveEffectTypes(statusEffectDisplays, _entityId, _activeEffectTypesScratch);
        BuildBurningPartIds(_activeBurningPartIdsScratch, _bodyParts, ReadBodyPartBurningTimers(), _entityId, CurrentFrame);
        BuildModifierSignature(_activeModifierSignatureScratch, ReadStatModifiers());
        BuildActiveImmunityTypes(_activeImmunityTypesScratch, ReadImmunities());
        var hasPotionCooldownNow = TryGetPotionCooldownLine(ReadPotionCooldown(), itemCatalog, CurrentFrame, out _);

        var statusEffectsChanged = !SequenceEqual(_activeEffectTypesScratch, _previousActiveEffectTypes);
        var bodyPartStatusEffectsChanged = !SequenceEqual(_activeBurningPartIdsScratch, _previousActiveBurningPartIds);
        var modifiersChanged = !SequenceEqual(_activeModifierSignatureScratch, _previousModifierSignature);
        var immunitiesChanged = !SequenceEqual(_activeImmunityTypesScratch, _previousActiveImmunityTypes);
        var potionCooldownChanged = hasPotionCooldownNow != _previousHasPotionCooldown;
        if (statusEffectsChanged || bodyPartStatusEffectsChanged || modifiersChanged || immunitiesChanged || potionCooldownChanged)
        {
            _previousActiveEffectTypes.Clear();
            _previousActiveEffectTypes.AddRange(_activeEffectTypesScratch);
            _previousActiveBurningPartIds.Clear();
            _previousActiveBurningPartIds.AddRange(_activeBurningPartIdsScratch);
            _previousModifierSignature.Clear();
            _previousModifierSignature.AddRange(_activeModifierSignatureScratch);
            _previousActiveImmunityTypes.Clear();
            _previousActiveImmunityTypes.AddRange(_activeImmunityTypesScratch);
            _previousHasPotionCooldown = hasPotionCooldownNow;

            RebuildContent();
            _framesSinceLastTextRefresh = 0;
            return;
        }

        _framesSinceLastTextRefresh++;
        if (_framesSinceLastTextRefresh < TextRefreshInterval)
        {
            return;
        }

        _framesSinceLastTextRefresh = 0;
        RefreshRowValues();
    }

    /// <summary>Shows the source popup for the row under the cursor once it has been hovered for PopupChrome.HoverTooltipDelayFrames, and hides it as soon as the cursor leaves or the row's effect is gone.</summary>
    /// <remarks>The row is the one UiInputController finds under the pointer (Element.IsPointerOver). The source, the effect and its duration are read here each frame the popup is up, never kept on the row.</remarks>
    private void UpdateHover()
    {
        var hoveredRow = FindHoveredRow(out var rowWindow);
        var rowRectangle = rowWindow?.Rectangle ?? default;

        // The highlight is immediate; only the popup waits for the delay.
        if (!ReferenceEquals(rowWindow, _highlightedRowWindow))
        {
            _highlightedRowWindow?.SetContentColor(Color.Transparent);
            rowWindow?.SetContentColor(WindowPalette.HighlightColor);
            _highlightedRowWindow = rowWindow;
        }

        if (hoveredRow == _hoveredRow)
        {
            _hoveredFrames++;
        }
        else
        {
            _hoveredRow = hoveredRow;
            _hoveredFrames = hoveredRow is null ? 0 : 1;
        }

        if (hoveredRow is not { } row
            || _hoveredFrames < PopupChrome.HoverTooltipDelayFrames
            || !TryDescribeRowSource(row, out var sourcePopupKey))
        {
            tooltipController.Hide(this);
            return;
        }

        var popup = _sourcePopup.Get(sourcePopupKey, this, static (key, window) => window.BuildSourcePopup(key));
        tooltipController.Show(this, rowRectangle, PopupAnchor.East, PopupChrome.AbilityScorePopupGap, ModifierDisplayFormatting.SourcePopupMaximumSize, popup.Body, popup.Title, popup.Rows, useFixedWidth: true);
    }

    /// <summary>The status-effect, buff or debuff row the pointer is over, if any -- never one scrolled out of view or under another window.</summary>
    private HoveredRow? FindHoveredRow(out TextWindow? rowWindow)
    {
        if (_healthColumn.IsPointerOver)
        {
            if (FindRowAt(_bodyPartStatusEffectRowWindows, out rowWindow) is { } bodyPartIndex)
            {
                return new HoveredRow(HoveredRowKind.BodyPartBurning, bodyPartIndex);
            }
        }
        else if (_buffColumn.IsPointerOver)
        {
            if (FindRowAt(_buffStatusEffectRowWindows, out rowWindow) is { } buffStatusEffectIndex)
            {
                return new HoveredRow(HoveredRowKind.BuffStatusEffect, buffStatusEffectIndex);
            }

            if (FindRowAt(_buffRowWindows, out rowWindow) is { } buffIndex)
            {
                return new HoveredRow(HoveredRowKind.Buff, buffIndex);
            }

            if (FindRowAt(_immunityRowWindows, out rowWindow) is { } immunityIndex)
            {
                return new HoveredRow(HoveredRowKind.Immunity, immunityIndex);
            }
        }
        else if (_debuffColumn.IsPointerOver)
        {
            if (FindRowAt(_debuffStatusEffectRowWindows, out rowWindow) is { } debuffStatusEffectIndex)
            {
                return new HoveredRow(HoveredRowKind.DebuffStatusEffect, debuffStatusEffectIndex);
            }

            if (_potionCooldownRowWindow is { } potionCooldownRow && potionCooldownRow.IsPointerOver)
            {
                rowWindow = potionCooldownRow;
                return new HoveredRow(HoveredRowKind.PotionCooldown, 0);
            }

            if (FindRowAt(_debuffRowWindows, out rowWindow) is { } debuffIndex)
            {
                return new HoveredRow(HoveredRowKind.Debuff, debuffIndex);
            }
        }

        rowWindow = null;
        return null;
    }

    private static int? FindRowAt<TRow>(List<TRow> rowWindows, out TextWindow? rowWindow)
        where TRow : TextWindow?
    {
        for (var index = 0; index < rowWindows.Count; index++)
        {
            if (rowWindows[index] is { } candidate && candidate.IsPointerOver)
            {
                rowWindow = candidate;
                return index;
            }
        }

        rowWindow = null;
        return null;
    }

    /// <summary>Everything the source popup for a row is built from: the entity the window shows, the row's source, whether that source is the entity itself, the effect with no duration (a modifier row or a status effect row), and the remaining duration as shown -- the cache key for that popup, so it's rebuilt once a second, not every frame.</summary>
    private readonly record struct SourcePopupKey(int EntityId, ActionSource Source, ModifierRow? Modifier, StatusEffectRow? StatusEffect, int? RemainingSeconds, bool IsOwnSource, ImmunityRow? Immunity = null, long ShownSecond = 0, int? PotionCooldownSeconds = null);

    private HeldEffectTooltipContent BuildSourcePopup(SourcePopupKey key)
    {
        if (key.PotionCooldownSeconds is { } potionCooldownSeconds)
        {
            return HeldEffectTooltip.PotionCooldown(itemCatalog, potionCooldownSeconds);
        }

        if (key.Immunity is { } immunityRow)
        {
            return BuildImmunitySourcesPopup(key.EntityId, immunityRow.Immunity, key.RemainingSeconds);
        }

        if (key.Modifier is not { } modifierRow)
        {
            return HeldEffectTooltip.StatusEffect(new HeldEffectTooltip.StatusEffectKey(key.EntityId, key.Source, key.StatusEffect!.Value, key.RemainingSeconds, key.IsOwnSource), actionSourceNaming);
        }

        return HeldEffectTooltip.Modifier(modifierRow, key.EntityId, key.RemainingSeconds, actionSourceNaming, _names);
    }

    private readonly List<ActiveImmunity> _immunityInstancesScratch = [];

    /// <summary>An immunity row's popup (HeldEffectTooltip.Immunity), its rows every source holding it, each with its own time left, longest-lasting first.</summary>
    private HeldEffectTooltipContent BuildImmunitySourcesPopup(int entityId, ImmunityDefinition immunity, int? remainingSeconds)
    {
        healthView.CopyImmunityInstances(entityId, immunity.Id, _immunityInstancesScratch);
        return HeldEffectTooltip.Immunity(immunity, remainingSeconds, BuildImmunitySourceRows(_immunityInstancesScratch, actionSourceNaming, entityId, CurrentFrame), _names);
    }

    /// <summary>One tooltip row per instance of an immunity, in the order given: its source as ActionSourceNaming.Describe names it, and its time left ("Permanent" for one held for good or by a toggle).</summary>
    internal static List<TooltipRow> BuildImmunitySourceRows(IReadOnlyList<ActiveImmunity> instances, ActionSourceNaming actionSourceNaming, int entityId, long now)
    {
        var rows = new List<TooltipRow>(instances.Count);
        foreach (var instance in instances)
        {
            var remainingFrames = instance.ExpiresAtFrame == FrameDeadline.Never ? (int?)null : (int)FrameDeadline.Remaining(instance.ExpiresAtFrame, now);
            rows.Add(new TooltipRow(actionSourceNaming.Describe(instance.Source, entityId), ModifierDisplayFormatting.FormatDuration(remainingFrames), WindowPalette.TitleTextColor));
        }

        return rows;
    }

    private SourcePopupKey SourcePopupKeyFor(ActionSource source, ModifierRow? Modifier, StatusEffectRow? StatusEffect, int? remainingSeconds) =>
        new(_entityId, source, Modifier, StatusEffect, remainingSeconds, actionSourceNaming.IsOwnSource(source, _entityId));

    /// <summary>The hovered row's source popup -- see SourcePopupKey.</summary>
    private readonly KeyedCache<SourcePopupKey, HeldEffectTooltipContent> _sourcePopup = new();

    /// <summary>What the row shows as of now, as the source popup's key (see SourcePopupKey). False when the row's effect is gone or records no source.</summary>
    private bool TryDescribeRowSource(HoveredRow row, out SourcePopupKey key)
    {
        key = default;

        switch (row.Kind)
        {
            case HoveredRowKind.Buff:
            case HoveredRowKind.Debuff:
                {
                    var modifierRows = row.Kind == HoveredRowKind.Buff ? _buffRows : _debuffRows;
                    ReadModifierRows(modifierRows, row.Kind == HoveredRowKind.Buff ? StatModifierPolarity.Buff : StatModifierPolarity.Debuff);
                    if (row.Index >= modifierRows.Count)
                    {
                        return false;
                    }

                    var modifierRow = modifierRows[row.Index];
                    key = SourcePopupKeyFor(
                        modifierRow.Source,
                        modifierRow with { RemainingSeconds = null, RemainingDurationFrames = null },
                        StatusEffect: null,
                        ModifierDisplayFormatting.RemainingSecondsShown(modifierRow.RemainingDurationFrames));
                    return true;
                }

            case HoveredRowKind.BuffStatusEffect:
            case HoveredRowKind.DebuffStatusEffect:
                {
                    var polarity = row.Kind == HoveredRowKind.BuffStatusEffect ? StatModifierPolarity.Buff : StatModifierPolarity.Debuff;
                    var statusEffectRows = polarity == StatModifierPolarity.Buff ? _buffStatusEffectRows : _debuffStatusEffectRows;
                    ReadStatusEffectRows(statusEffectRows, polarity);
                    if (row.Index >= statusEffectRows.Count
                        || !HeldEffectTooltip.TryDescribeStatusEffect(statusEffectDisplays, actionSourceNaming, _entityId, statusEffectRows[row.Index].Type, CurrentFrame, out var statusEffectKey))
                    {
                        return false;
                    }

                    key = new SourcePopupKey(statusEffectKey.EntityId, statusEffectKey.Source, Modifier: null, statusEffectKey.Effect, statusEffectKey.RemainingSeconds, statusEffectKey.IsOwnSource);
                    return true;
                }

            case HoveredRowKind.Immunity:
                {
                    ReadImmunityRows();
                    if (row.Index >= _immunityRows.Count)
                    {
                        return false;
                    }

                    var immunityRow = _immunityRows[row.Index];
                    key = SourcePopupKeyFor(immunityRow.Source, Modifier: null, StatusEffect: null, immunityRow.RemainingSeconds) with { Immunity = immunityRow with { RemainingSeconds = null }, ShownSecond = CurrentFrame / GameFrameRate.FramesPerSecond };
                    return true;
                }

            case HoveredRowKind.PotionCooldown:
                {
                    if (ReadPotionCooldown() is not { } potionCooldown)
                    {
                        return false;
                    }

                    var framesRemaining = PotionCooldownEffects.FramesRemaining(potionCooldown, CurrentFrame);
                    if (framesRemaining == 0)
                    {
                        return false;
                    }

                    key = new SourcePopupKey(_entityId, default, Modifier: null, StatusEffect: null, RemainingSeconds: null, IsOwnSource: false, PotionCooldownSeconds: PotionCooldownEffects.RemainingSeconds(framesRemaining));
                    return true;
                }

            case HoveredRowKind.BodyPartBurning:
                {
                    if (row.Index >= _bodyPartRows.Count)
                    {
                        return false;
                    }

                    var partId = _bodyPartRows[row.Index].PartId;
                    foreach (var timer in ReadBodyPartBurningTimers())
                    {
                        if (timer.PartId != partId)
                        {
                            continue;
                        }

                        key = SourcePopupKeyFor(
                            timer.Source,
                            Modifier: null,
                            new StatusEffectRow(StatusEffectType.Burning, RemainingSeconds: null, timer.StackCount),
                            ModifierDisplayFormatting.RemainingSecondsShown(BurningModule.RemainingFrames(timer.NextTickFrame, timer.StackCount, CurrentFrame)));
                        return true;
                    }

                    return false;
                }

            default:
                return false;
        }
    }

    /// <summary>Full rebuild -- status effect types actually appearing/disappearing is rare enough (a stack granted/expiring) that closing and re-adding every row is simpler and safer than an in-place structural diff. Only clears each column's own children, not the column sub-windows themselves (those are built once by BuildColumns and persist across opens).</summary>
    private void RebuildContent()
    {
        ElementPoolService.CloseAllChildren(_healthColumn);
        ElementPoolService.CloseAllChildren(_buffColumn);
        ElementPoolService.CloseAllChildren(_debuffColumn);
        _buffStatusEffectRowWindows.Clear();
        _debuffStatusEffectRowWindows.Clear();
        _buffRowWindows.Clear();
        _debuffRowWindows.Clear();
        _immunityRowWindows.Clear();
        _bodyPartBars.Clear();
        _bodyPartStatusEffectRowWindows.Clear();
        _potionCooldownRowWindow = null;
        _highlightedRowWindow = null;

        BuildBodyPartSection(_healthColumn);

        BuildDivider(_buffColumn, _buffColumn.ContentSize.X, "Buffs");
        BuildHeldEffectsSection(_buffColumn, StatModifierPolarity.Buff);

        BuildDivider(_debuffColumn, _debuffColumn.ContentSize.X, "Debuffs");
        BuildHeldEffectsSection(_debuffColumn, StatModifierPolarity.Debuff);
    }

    /// <summary>Fills destination with the PartId of every body part currently showing an active body-part-scoped Burning line -- the per-part-section counterpart to StatusEffectQueries.GetActiveEffectTypes, in the same stable (dense body-part-chain) order every call, so Update's own frame-to-frame comparison only reports a change on a genuine appear/disappear, not on an ordinary tick's stack-count decrement.</summary>
    private static void BuildBurningPartIds(List<byte> destination, EntityBodyParts bodyParts, IReadOnlyList<BodyPartBurningTimerComponent> bodyPartBurningTimers, int entityId, long now)
    {
        destination.Clear();

        foreach (var part in bodyParts.Parts(entityId))
        {
            var partId = (byte)part.PartId;
            if (TryGetBodyPartBurningLine(bodyPartBurningTimers, partId, now, out _))
            {
                destination.Add(partId);
            }
        }
    }

    private static bool SequenceEqual<T>(List<T> first, List<T> second)
    {
        if (first.Count != second.Count)
        {
            return false;
        }

        var comparer = EqualityComparer<T>.Default;
        for (var index = 0; index < first.Count; index++)
        {
            if (!comparer.Equals(first[index], second[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// A Buffs or Debuffs column's rows, of polarity: its status effects and modifiers (one row per
    /// modifier instance, since two can change the same thing from different sources), then the Buffs
    /// column's immunities or the Debuffs column's potion cooldown, all in one order (ColumnOrder):
    /// permanent first, a row's height of space, then temporary by remaining duration. Each kind's rows are
    /// kept in that same order (ReadModifierRows and the rest), so each kind's windows are added, and
    /// later refreshed, in its rows' order.
    /// </summary>
    private void BuildHeldEffectsSection(Window parent, StatModifierPolarity polarity)
    {
        var entries = new List<(ColumnOrderKey Key, FormattedText Text, List<TextWindow>? Windows)>();

        var statusEffectRows = polarity == StatModifierPolarity.Buff ? _buffStatusEffectRows : _debuffStatusEffectRows;
        var statusEffectWindows = polarity == StatModifierPolarity.Buff ? _buffStatusEffectRowWindows : _debuffStatusEffectRowWindows;
        ReadStatusEffectRows(statusEffectRows, polarity);
        foreach (var row in statusEffectRows)
        {
            entries.Add((ColumnOrderKeyOf(row), FormatStatusEffectRow(row), statusEffectWindows));
        }

        var modifierRows = polarity == StatModifierPolarity.Buff ? _buffRows : _debuffRows;
        var modifierWindows = polarity == StatModifierPolarity.Buff ? _buffRowWindows : _debuffRowWindows;
        ReadModifierRows(modifierRows, polarity);
        foreach (var row in modifierRows)
        {
            entries.Add((ColumnOrderKeyOf(row, _names), FormatModifierRow(row, _names), modifierWindows));
        }

        if (polarity == StatModifierPolarity.Buff)
        {
            ReadImmunityRows();
            foreach (var row in _immunityRows)
            {
                entries.Add((ColumnOrderKeyOf(row), FormatImmunityRow(row), _immunityRowWindows));
            }
        }
        else if (ReadPotionCooldown() is { } potionCooldown
            && TryGetPotionCooldownLine(potionCooldown, itemCatalog, CurrentFrame, out var potionCooldownText))
        {
            var potionCooldownKey = new ColumnOrderKey((int)PotionCooldownEffects.FramesRemaining(potionCooldown, CurrentFrame), PotionCooldownSubject, StatModifierOperation.Additive, 0f);
            entries.Add((potionCooldownKey, potionCooldownText, null));
        }

        TextWindow? lastPermanentRow = null;
        var temporaryRowsStarted = false;
        foreach (var entry in entries.OrderBy(static entry => entry.Key, ColumnOrder.Instance))
        {
            var isPermanent = entry.Key.RemainingFrames is null;
            if (!isPermanent && !temporaryRowsStarted)
            {
                temporaryRowsStarted = true;
                lastPermanentRow?.SetSpacingAfter(RowHeight);
            }

            var rowWindow = AddTextRow(parent, entry.Text);
            if (entry.Windows is { } windows)
            {
                windows.Add(rowWindow);
            }
            else
            {
                _potionCooldownRowWindow = rowWindow;
            }

            if (isPermanent)
            {
                lastPermanentRow = rowWindow;
            }
        }
    }

    private const string PotionCooldownSubject = "Potion Cooldown";

    /// <summary>modifierRows as the column lists them: the polarity's modifiers, in ColumnOrder.</summary>
    private void ReadModifierRows(List<ModifierRow> modifierRows, StatModifierPolarity polarity)
    {
        BuildModifierRows(modifierRows, ReadStatModifiers(), polarity, CurrentFrame);
        SortForColumn(modifierRows, row => ColumnOrderKeyOf(row, _names));
    }

    /// <summary>statusEffectRows as the column lists them: the polarity's status effects, in ColumnOrder.</summary>
    private void ReadStatusEffectRows(List<StatusEffectRow> statusEffectRows, StatModifierPolarity polarity)
    {
        BuildStatusEffectRows(statusEffectRows, _activeEffectTypesScratch, _entityId, statusEffectDisplays, CurrentFrame, polarity);
        SortForColumn(statusEffectRows, static row => ColumnOrderKeyOf(row));
    }

    /// <summary>The immunities as the Buffs column lists them, in ColumnOrder., built once an update.</summary>
    private void ReadImmunityRows()
    {
        if (_immunityRowsBuiltOnUpdate == _updateCount)
        {
            return;
        }

        BuildImmunityRows(_immunityRows, ReadImmunities(), CurrentFrame);
        SortForColumn(_immunityRows, static row => ColumnOrderKeyOf(row));
        _immunityRowsBuiltOnUpdate = _updateCount;
    }

    /// <summary>Orders rows by ColumnOrder, keeping rows that tie in the order they came, so every read of the same rows orders them the same way.</summary>
    private static void SortForColumn<TRow>(List<TRow> rows, Func<TRow, ColumnOrderKey> keyOf)
    {
        if (rows.Count < 2)
        {
            return;
        }

        var sorted = rows.OrderBy(keyOf, ColumnOrder.Instance).ToList();
        rows.Clear();
        rows.AddRange(sorted);
    }

    /// <summary>What a Buffs or Debuffs row is ordered by (ColumnOrder).</summary>
    /// <param name="RemainingFrames">Null for a permanent effect.</param>
    /// <param name="Subject">What it changes, as its row words it after the amount ("damage", "Toxic Resist", "Burning").</param>
    internal readonly record struct ColumnOrderKey(int? RemainingFrames, string Subject, StatModifierOperation Operation, float Magnitude);

    /// <summary>Permanent rows first, then temporary ones, each by what they change (alphabetically), additive before multiplicative, then by amount -- never by time left, so rows don't shuffle as their time runs down.</summary>
    internal sealed class ColumnOrder : IComparer<ColumnOrderKey>
    {
        public static readonly ColumnOrder Instance = new();

        public int Compare(ColumnOrderKey first, ColumnOrderKey second)
        {
            if (first.RemainingFrames.HasValue != second.RemainingFrames.HasValue)
            {
                return first.RemainingFrames.HasValue ? 1 : -1;
            }

            var bySubject = string.Compare(first.Subject, second.Subject, StringComparison.OrdinalIgnoreCase);
            if (bySubject != 0)
            {
                return bySubject;
            }

            return first.Operation != second.Operation ? first.Operation.CompareTo(second.Operation) : first.Magnitude.CompareTo(second.Magnitude);
        }
    }

    /// <summary>A modifier's order key: its subject is the name its row shows after the amount and icon (EffectFormatting.ModifierNameOf), so it sorts by what the player reads.</summary>
    internal static ColumnOrderKey ColumnOrderKeyOf(ModifierRow row, EffectTextNames names) =>
        new(row.RemainingDurationFrames, EffectFormatting.ModifierNameOf(row.Target, row.Operation, row.Magnitude, row.ConditionTag, names).Name, row.Operation, row.Magnitude);

    /// <summary>A status effect's order key: always temporary unless it has no known duration.</summary>
    internal static ColumnOrderKey ColumnOrderKeyOf(StatusEffectRow row) =>
        new(row.RemainingSeconds * GameFrameRate.FramesPerSecond, StatusEffectTypeFacts.DisplayNameOf(row.Type), StatModifierOperation.Additive, row.StackCount);

    internal static ColumnOrderKey ColumnOrderKeyOf(ImmunityRow row) =>
        new(row.RemainingSeconds * GameFrameRate.FramesPerSecond, $"{row.Immunity.Name} Immunity", StatModifierOperation.Additive, 0f);

    private void BuildBodyPartSection(Window parent)
    {
        BuildBodyPartRows(_bodyPartRows, _entityId, healthView, _bodyParts, statModifierView);

        var width = parent.ContentSize.X;
        for (var index = 0; index < _bodyPartRows.Count; index++)
        {
            var row = _bodyPartRows[index];
            BuildDivider(parent, width, row.Name, extraSpacingBefore: index > 0 ? BodyPartSpacing : 0f, spacingAfter: BodyPartBarTopSpacing);
            _bodyPartBars.Add(AddBarRow(parent, width, row));

            _bodyPartStatusEffectRowWindows.Add(TryGetBodyPartBurningLine(ReadBodyPartBurningTimers(), row.PartId, CurrentFrame, out var text)
                ? AddBodyPartStatusRow(parent, width, text)
                : null);
        }
    }

    /// <summary>Refreshes bar fractions/remaining-duration text in place, by index position -- mirrors InspectionWindowContent.RefreshAdminDump's own "refresh in place, don't rebuild" approach and its same accepted limitation if row count ever drifted between refreshes (it doesn't here -- structural changes go through RebuildContent instead, gated by Update's own signature comparison above).</summary>
    private void RefreshRowValues()
    {
        BuildBodyPartRows(_bodyPartRows, _entityId, healthView, _bodyParts, statModifierView);
        var bodyPartCount = System.Math.Min(_bodyPartRows.Count, _bodyPartBars.Count);
        for (var index = 0; index < bodyPartCount; index++)
        {
            _bodyPartBars[index].Configure(ComputeFraction(_bodyPartRows[index]), hasResource: true, HealthBarPalette.OutlineColor, HealthBarPalette.FractionColor, DisplayedValues(_bodyPartRows[index]));

            if (index < _bodyPartStatusEffectRowWindows.Count
                && _bodyPartStatusEffectRowWindows[index] is { } bodyPartStatusEffectRow
                && TryGetBodyPartBurningLine(ReadBodyPartBurningTimers(), _bodyPartRows[index].PartId, CurrentFrame, out var text))
            {
                bodyPartStatusEffectRow.UpdateText(text);
            }
        }

        RefreshStatusEffectRows(StatModifierPolarity.Buff, _buffStatusEffectRows, _buffStatusEffectRowWindows);
        RefreshStatusEffectRows(StatModifierPolarity.Debuff, _debuffStatusEffectRows, _debuffStatusEffectRowWindows);

        if (_potionCooldownRowWindow is { } potionCooldownRow && TryGetPotionCooldownLine(ReadPotionCooldown(), itemCatalog, CurrentFrame, out var potionCooldownText))
        {
            potionCooldownRow.UpdateText(potionCooldownText);
        }

        ReadModifierRows(_buffRows, StatModifierPolarity.Buff);
        var buffCount = System.Math.Min(_buffRows.Count, _buffRowWindows.Count);
        for (var index = 0; index < buffCount; index++)
        {
            _buffRowWindows[index].UpdateText(FormatModifierRow(_buffRows[index], _names));
        }

        ReadModifierRows(_debuffRows, StatModifierPolarity.Debuff);
        var debuffCount = System.Math.Min(_debuffRows.Count, _debuffRowWindows.Count);
        for (var index = 0; index < debuffCount; index++)
        {
            _debuffRowWindows[index].UpdateText(FormatModifierRow(_debuffRows[index], _names));
        }

        ReadImmunityRows();
        var immunityCount = System.Math.Min(_immunityRows.Count, _immunityRowWindows.Count);
        for (var index = 0; index < immunityCount; index++)
        {
            _immunityRowWindows[index].UpdateText(FormatImmunityRow(_immunityRows[index]));
        }
    }

    private static float ComputeFraction(BodyPartRow row) => row.MaximumHealth > 0 ? MathHelper.Clamp(row.CurrentHealth / row.MaximumHealth, 0f, 1f) : 0f;

    private static (int Current, int Maximum) DisplayedValues(BodyPartRow row) => (ResourceBarRounding.DisplayedHealth(row.CurrentHealth), ResourceBarRounding.DisplayedMaximum(row.MaximumHealth));

    /// <summary>
    /// Section-opening divider -- a single labeled TextDivider row, the same 95%-width/12.5%-label-position
    /// shape ItemDetailsWindow.BuildDivider's own Effects/Activation headers use, so this window reads as
    /// the same visual language. Added to parent (one of the three columns), not this window directly -- see
    /// BuildColumns' own doc comment. Leads with DividerTopSpacing's own gap, set as the preceding
    /// sibling's SpacingAfter so a divider never sits flush against whatever content precedes it -- a
    /// no-op when this is the column's very first child, since there's no preceding sibling to carry that
    /// gap; the column's own top ContentPadding covers that case instead. extraSpacingBefore adds on top
    /// of DividerTopSpacing (see BuildBodyPartSection's own between-parts BodyPartSpacing); spacingAfter is
    /// set on the divider itself, for whatever needs extra room right after it (see BuildBodyPartSection's
    /// own BodyPartBarTopSpacing before its bar row).
    /// </summary>
    private void BuildDivider(Window parent, float width, string label, float extraSpacingBefore = 0f, float spacingAfter = 0f)
    {
        if (parent.ChildElements.Count > 0)
        {
            parent.ChildElements[^1].SetSpacingAfter(DividerTopSpacing + extraSpacingBefore);
        }

        var divider = ElementPoolService.CreateElement<TextDivider>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed, SpacingAfter = spacingAfter },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        parent.AddChild(divider);
        divider.Configure(label, BodyTextColor, DividerWidthFraction, DividerLabelTextPosition);
    }

    private TextWindow AddTextRow(Window parent, FormattedText text)
    {
        var row = CreateTextRow(parent, text, new ElementLayoutOptions { Size = new Vector2(parent.ContentSize.X, RowHeight), DisplayMode = ElementDisplayMode.Fixed });
        parent.AddChild(row);
        return row;
    }

    /// <summary>A body part's status line under its bar: a full-width row, as AddBarRow's, holding the line at the bar's left edge, so its glyph starts where the bar does.</summary>
    private TextWindow AddBodyPartStatusRow(Window parent, float width, FormattedText text)
    {
        var row = ElementPoolService.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.ContentPadding = new Vector2(WindowChrome.Padding, 0f);
        parent.AddChild(row);

        // A text line draws ControlTextInset inside its own edge, so the line starts that far before the bar.
        var lineX = BarIndent(width) - WindowChrome.ControlTextInset;
        var line = CreateTextRow(row, text, new ElementLayoutOptions { RelativePosition = new Vector2(lineX, 0f), Size = new Vector2(width - WindowChrome.Padding * 2 - lineX, RowHeight), DisplayMode = ElementDisplayMode.Fixed });
        row.AddChild(line);
        return line;
    }

    private TextWindow CreateTextRow(Element parent, FormattedText text, ElementLayoutOptions layout)
    {
        var row = ElementPoolService.CreateElement<TextWindow>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = layout,
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = BodyTextColor, SingleLine = true },
        });
        row.ContentFont = _bodyFont; // Must match the font Size/MaximumSize above were computed for -- see _bodyFont's own doc comment for why this can't be left to TextWindow's own default.
        return row;
    }

    /// <summary>How far a body part's bar sits inside its row's padding (AddBarRow): the bar is BarWidthFraction of the row's content width, centred.</summary>
    private static float BarIndent(float width) => (width - WindowChrome.Padding * 2) * (1f - BarWidthFraction) / 2f;

    /// <summary>
    /// Wraps the actual bar in a full-width, untiled row -- the same shape InspectionWindowContent.
    /// BuildHealthRowIfPresent uses -- so the bar itself can be narrower than the row (BarWidthFraction)
    /// and centered within it, without disturbing this window's own vertical child tiling (which
    /// only ever sees the outer row's full width). row's outer width is a hard constraint (must not
    /// exceed the column's own width), so the bar's width shrinks to fit inside row's own padded
    /// content area instead; row's outer height is not similarly constrained, so it grows by
    /// WindowChrome.Padding on top and bottom instead, letting the bar keep its original BarHeight
    /// exactly, with real breathing room around it rather than being squeezed into a smaller box.
    /// </summary>
    private FractionBarElement AddBarRow(Window parent, float width, BodyPartRow bodyPartRow)
    {
        var rowHeight = BarHeight + WindowChrome.Padding * 2;
        var row = ElementPoolService.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, rowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        parent.AddChild(row);

        var barWidth = (width - WindowChrome.Padding * 2) * BarWidthFraction;
        var barX = BarIndent(width);

        var bar = ElementPoolService.CreateElement<FractionBarElement>(row, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(barX, 0), Size = new Vector2(barWidth, BarHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.AddChild(bar);
        bar.Configure(ComputeFraction(bodyPartRow), hasResource: true, HealthBarPalette.OutlineColor, HealthBarPalette.FractionColor, DisplayedValues(bodyPartRow));
        return bar;
    }

    private void RefreshStatusEffectRows(StatModifierPolarity polarity, List<StatusEffectRow> rows, List<TextWindow> rowWindows)
    {
        ReadStatusEffectRows(rows, polarity);
        var count = System.Math.Min(rows.Count, rowWindows.Count);
        for (var index = 0; index < count; index++)
        {
            rowWindows[index].UpdateText(FormatStatusEffectRow(rows[index]));
        }
    }

    /// <summary>"5 Poison (18s)", "Burning" -- the words a StatusEffectGrant line grants it with (EffectFormatting.FormatHeldStatusEffect).</summary>
    internal static FormattedText FormatStatusEffectRow(StatusEffectRow row) =>
        EffectFormatting.FormatHeldStatusEffect(row.Type, row.StackCount, row.RemainingSeconds);

    /// <summary>A held modifier in the words Item Details grants it with (EffectFormatting.FormatModifier), then its remaining duration: "+50% damage (12s)", "50% Fire Resist (10m)".</summary>
    internal static FormattedText FormatModifierRow(ModifierRow row, EffectTextNames names) =>
        EffectFormatting.FormatModifier(row.Target, row.Operation, row.Magnitude, row.ConditionTag, names, EffectFormatting.RemainingSuffix(row.RemainingSeconds));

    /// <summary>"Fire Immunity (5m)", as an ImmunityGrant line words it; what it stops is its tooltip (EffectFormatting.DescribeImmunity).</summary>
    internal static FormattedText FormatImmunityRow(ImmunityRow row) =>
        EffectFormatting.FormatImmunity(row.Immunity, EffectFormatting.RemainingSuffix(row.RemainingSeconds));

    internal readonly record struct BodyPartRow(string Name, float CurrentHealth, float MaximumHealth, byte PartId);

    internal readonly record struct StatusEffectRow(StatusEffectType Type, int? RemainingSeconds, int StackCount);

    /// <param name="RemainingDurationFrames">The exact duration RemainingSeconds was rounded from, for the hover popup.</param>
    internal readonly record struct ModifierRow(StatModifierTarget Target, StatModifierOperation Operation, StatModifierPolarity Polarity, float Magnitude, GameplayTag ConditionTag, int? RemainingSeconds, ActionSource Source = default, int? RemainingDurationFrames = null);

    /// <summary>Identity used only to detect a modifier appearing/disappearing (see Update's own comment on why RemainingSeconds is excluded here -- ticking down every frame would otherwise look like a structural change every frame).</summary>
    private readonly record struct ModifierSignature(StatModifierTarget Target, StatModifierOperation Operation, StatModifierPolarity Polarity, float Magnitude, GameplayTag ConditionTag, ActionSource Source);

    internal readonly record struct ImmunityRow(ImmunityDefinition Immunity, int? RemainingSeconds, ActionSource Source = default);

    /// <summary>
    /// Pure data assembly, no rendering -- split out so a test can assert row assembly headlessly,
    /// without a GraphicsDevice-backed SpriteBatch (mirrors InspectionWindowContent.
    /// ReplaceHealthEntriesWithEffectiveMaximum/PlayerHealthHoverContent.BuildRows's own shape).
    /// Simple-first-else-Complex dispatch mirrors HealthQueries.TryGetTotals, but (unlike that
    /// summed total) keeps each body part as its own row. Every current/maximum value is run
    /// through StatModifierMath.GetEffectiveValue -- never a raw MaximumHealth field -- so a
    /// MaximumHealth buff always reads correctly here.
    /// </summary>
    internal static void BuildBodyPartRows(
        List<BodyPartRow> destination,
        int entityId,
        HealthView healthView,
        EntityBodyParts bodyParts,
        StatModifierView statModifierView)
    {
        destination.Clear();

        if (healthView.TryGetSimpleHealth(entityId, out var health))
        {
            var effectiveMaximum = statModifierView.GetEffectiveValue(entityId, StatModifierTarget.MaximumHealth, health.BaseMaximumHealth);
            destination.Add(new BodyPartRow("HP", health.CurrentHealth, effectiveMaximum, PartId: 0));
            return;
        }

        foreach (var part in bodyParts.Parts(entityId))
        {
            var effectiveMaximum = statModifierView.GetEffectiveValue(entityId, StatModifierTarget.MaximumHealth, part.BaseMaximumHealth);
            destination.Add(new BodyPartRow(part.Name, part.CurrentHealth, effectiveMaximum, (byte)part.PartId));
        }
    }

    /// <summary>True (with "5 Burning", as FormatStatusEffectRow words the entity-scoped effect) if entityId's partId currently has an active body-part-scoped Burning timer.</summary>
    /// <remarks>
    /// Pure data assembly, no rendering -- see BuildBodyPartRows' own doc comment for why (static,
    /// explicit parameters, directly testable). Reads BodyPartBurningTimerComponent's own
    /// FramesUntilNextTick/StackCount directly (the same formula BurningModule registers for the
    /// entity-scoped BurningTimerComponent case) rather than through IStatusEffectDisplay, since
    /// that interface's GetRemainingDurationFrames takes no partId.
    /// </remarks>
    internal static bool TryGetBodyPartBurningLine(IReadOnlyList<BodyPartBurningTimerComponent> bodyPartBurningTimers, byte partId, long now, out FormattedText text)
    {
        text = FormattedText.Empty;

        foreach (var timer in bodyPartBurningTimers)
        {
            if (timer.PartId != partId)
            {
                continue;
            }

            text = EffectFormatting.FormatHeldStatusEffect(StatusEffectType.Burning, timer.StackCount, remainingSeconds: null);
            return true;
        }

        return false;
    }

    /// <summary>
    /// True, with "Potion Cooldown (12s)", if entityId currently has an active potion cooldown.
    /// PotionCooldownComponent isn't a StatusEffectType/stacking status effect at all -- see
    /// PlayerStatusEffectsContent's own doc comment for why it gets its own icon there rather
    /// than folding into StatusEffectQueries -- so this reads it directly and keys its keyword's
    /// colour to the Health Potion's own ItemDefinition, same fixed choice
    /// PlayerStatusEffectsContent already makes for its icon (the cooldown is shared
    /// across every PotionActivator, not per-potion).
    /// </summary>
    internal static bool TryGetPotionCooldownLine(PotionCooldownComponent? potionCooldown, ItemCatalog itemCatalog, long now, out FormattedText text)
    {
        text = FormattedText.Empty;

        if (potionCooldown is not { } cooldown)
        {
            return false;
        }

        var framesRemaining = PotionCooldownEffects.FramesRemaining(cooldown, now);
        if (framesRemaining == 0)
        {
            return false;
        }

        text = FormatPotionCooldown(itemCatalog, EffectFormatting.RemainingSuffix(PotionCooldownEffects.RemainingSeconds(framesRemaining)));
        return true;
    }

    /// <summary>"Potion Cooldown" in the Health Potion's colour, then after: the row and its tooltip's title.</summary>
    internal static FormattedText FormatPotionCooldown(ItemCatalog itemCatalog, string after = "")
    {
        var color = itemCatalog.TryGet(BuiltInItemIds.HealthPotion, out var healthPotion) ? healthPotion.GlyphColor : BodyTextColor;
        return new FormattedTextBuilder()
            .Append(PotionCooldownSubject, new Engine.Text.TextStyle(TextEmphasis.Bold, TextColorReference.FromPackedRgba(color.PackedValue)))
            .Append(after)
            .Build();
    }

    /// <summary>Pure data assembly, no rendering -- see BuildBodyPartRows' own doc comment for why. One row per StatusEffectQueries.GetActiveEffectTypes entry of polarity, each with its own remaining duration in real seconds (null if the active type has no registered IStatusEffectDisplay -- a future effect type with no display registered yet) and current stack count (0 likewise).</summary>
    internal static void BuildStatusEffectRows(
        List<StatusEffectRow> destination,
        List<StatusEffectType> activeTypesScratch,
        int entityId,
        StatusEffectDisplayRegistry statusEffectDisplays,
        long now,
        StatModifierPolarity polarity)
    {
        StatusEffectQueries.GetActiveEffectTypes(statusEffectDisplays, entityId, activeTypesScratch);

        destination.Clear();
        foreach (var effectType in activeTypesScratch)
        {
            if (StatusEffectTypeFacts.PolarityOf(effectType) != polarity)
            {
                continue;
            }

            destination.Add(StatusEffectRowOf(statusEffectDisplays.TryGet(effectType, out var display) ? display : null, effectType, entityId, now));
        }
    }

    /// <summary>One status effect as a row shows it: its remaining duration in real seconds and its stack count, null and 0 when it has no registered display.</summary>
    internal static StatusEffectRow StatusEffectRowOf(IStatusEffectDisplay? display, StatusEffectType effectType, int entityId, long now)
    {
        var remainingFrames = display?.GetRemainingDurationFrames(entityId, now);
        var remainingSeconds = remainingFrames is { } frames ? (int)System.Math.Ceiling(frames / (float)GameFrameRate.FramesPerSecond) : (int?)null;
        return new StatusEffectRow(effectType, remainingSeconds, display?.GetStackCount(entityId) ?? 0);
    }

    /// <summary>Pure data assembly, no rendering -- see BuildBodyPartRows' own doc comment for why. One row per active StatModifierComponent instance matching polarity (not grouped by Target the way Status Effects groups by type). Excludes any modifier targeting an ability score -- AbilityScoreMath.FromStatModifierTarget returning non-null is exactly AbilityScoreWindow's own test for "this is one of the 7 ability score targets" (see AbilityScoreModifierFormatter), which already shows these; duplicating them here would be redundant.</summary>
    internal static void BuildModifierRows(List<ModifierRow> destination, IReadOnlyList<StatModifierComponent> statModifiers, StatModifierPolarity polarity, long now)
    {
        destination.Clear();

        foreach (var modifier in statModifiers)
        {
            if (modifier.Polarity != polarity || AbilityScoreMath.FromStatModifierTarget(modifier.Target) is not null)
            {
                continue;
            }

            var remainingFrames = modifier.ExpiresAtFrame == FrameDeadline.Never ? (int?)null : FrameDeadline.Remaining(modifier.ExpiresAtFrame, now);
            var remainingSeconds = remainingFrames is { } frames ? (int)System.Math.Ceiling(frames / (float)GameFrameRate.FramesPerSecond) : (int?)null;
            destination.Add(new ModifierRow(modifier.Target, modifier.Operation, modifier.Polarity, modifier.Magnitude, modifier.ConditionTag, remainingSeconds, modifier.Source, remainingFrames));
        }
    }

    /// <summary>Signature-only counterpart to BuildModifierRows -- see BuildBurningPartIds' own doc comment for why a separate, RemainingSeconds-free pass is needed for Update's own frame-to-frame structural-change comparison. Covers both polarities at once (either one changing warrants the same full rebuild), same ability-score exclusion as BuildModifierRows.</summary>
    private static void BuildModifierSignature(List<ModifierSignature> destination, IReadOnlyList<StatModifierComponent> statModifiers)
    {
        destination.Clear();

        foreach (var modifier in statModifiers)
        {
            if (AbilityScoreMath.FromStatModifierTarget(modifier.Target) is not null)
            {
                continue;
            }

            destination.Add(new ModifierSignature(modifier.Target, modifier.Operation, modifier.Polarity, modifier.Magnitude, modifier.ConditionTag, modifier.Source));
        }
    }

    /// <summary>Pure data assembly, no rendering -- see BuildBodyPartRows' own doc comment for why. One row per immunity the entity holds (it is immune or it isn't -- nothing to filter or format beyond which immunity and how long).</summary>
    internal static void BuildImmunityRows(List<ImmunityRow> destination, IReadOnlyList<ActiveImmunity> immunities, long now)
    {
        destination.Clear();

        foreach (var immunity in immunities)
        {
            var remainingSeconds = immunity.ExpiresAtFrame == FrameDeadline.Never
                ? (int?)null
                : (int)System.Math.Ceiling(FrameDeadline.Remaining(immunity.ExpiresAtFrame, now) / (float)GameFrameRate.FramesPerSecond);
            destination.Add(new ImmunityRow(immunity.Immunity, remainingSeconds, immunity.Source));
        }
    }

    /// <summary>Signature-only counterpart to BuildImmunityRows -- see BuildBurningPartIds' own doc comment for why a separate, RemainingSeconds-free pass is needed for Update's own frame-to-frame structural-change comparison.</summary>
    private static void BuildActiveImmunityTypes(List<Guid> destination, IReadOnlyList<ActiveImmunity> immunities)
    {
        destination.Clear();

        foreach (var immunity in immunities)
        {
            destination.Add(immunity.Immunity.Id);
        }
    }
}
