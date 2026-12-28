using Presentation.Rendering;
using Engine.Utilities;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>Item Details' sections for one item stack (or a definition with no stack): the sections it shares with Action Details, then its contents, gold, shop pricing and restrictions.</summary>
/// <remarks>
/// Values are as the player would use the item (ActivationPreviews); the blocker and cooldown are read only for the
/// player's own stack, and the Shop section only while ShopPricing prices it.
/// </remarks>
public sealed class ItemDetailsContent(
    ElementServices services,
    EffectTextNames names,
    ActionStateView actionStateView,
    ActivationPreviews activationPreviews,
    IPlayerQuery playerQuery) : IDetailsContent
{
    private static readonly Color BodyTextColor = ActivatableDetailsSections.BodyTextColor;

    private readonly ActivatableDetailsSections _sections = new(services.ElementPoolService, services.FontService, names);

    private ItemDefinition? _definition;
    private ActivatablePreview? _preview;
    private ActivationBlocker _displayedBlocker;
    private int _displayedCooldownSeconds;
    private int? _displayedPreviewStamp;
    private IReadOnlyList<TooltipRow>? _displayedShopPricingRows;

    /// <summary>The item shown.</summary>
    public ItemDefinition ItemDefinition => _definition!;

    public IReadOnlyList<ItemComparisonStat> ComparisonStats(DetailsMode mode) => ItemComparisonStatExtraction.Extract(_definition!, names, _preview, mode);

    /// <summary>The entity holding the stack shown.</summary>
    public int EntityId { get; private set; }

    /// <summary>The stack shown, or ItemDetailsWindow.NoStackInstanceId for a definition alone.</summary>
    public uint StackInstanceId { get; private set; }

    /// <summary>Where the item's shop pricing comes from -- the grid it was hovered in -- or null.</summary>
    public IItemShopPricingSource? ShopPricing { get; private set; }

    /// <summary>Shows definition, held as stackInstanceId by entityId, priced by shopPricing while a shop is open.</summary>
    public void Configure(int entityId, uint stackInstanceId, ItemDefinition definition, IItemShopPricingSource? shopPricing)
    {
        EntityId = entityId;
        StackInstanceId = stackInstanceId;
        _definition = definition;
        ShopPricing = shopPricing;
    }

    /// <summary>The player whose values are shown, or null when there is none (the Workshop's details), which shows the item's own values.</summary>
    private int? PreviewEntityId => playerQuery.PlayerEntityId >= 0 ? playerQuery.PlayerEntityId : null;

    /// <summary>definition as the player would use it now, or null with no player.</summary>
    private ActivatablePreview? PreviewOf(ActivatableDefinition definition) =>
        PreviewEntityId is { } entityId ? activationPreviews.Preview(entityId, definition) : null;

    public void Refresh()
    {
        _displayedPreviewStamp = ComputePreviewStamp();
        _preview = PreviewOf(_definition!);
        _displayedBlocker = ComputeBlocker();
        _displayedCooldownSeconds = ComputeCooldownSeconds();
        _displayedShopPricingRows = ComputeShopPricingRows();
    }

    /// <summary>The reason the player can't use the item appeared, changed or cleared, its cooldown ticked, its shop pricing changed, or the player's modifiers or ability scores changed its values.</summary>
    public bool HasChanged() =>
        ComputeBlocker() != _displayedBlocker ||
        ComputeCooldownSeconds() != _displayedCooldownSeconds ||
        !ReferenceEquals(ComputeShopPricingRows(), _displayedShopPricingRows) ||
        ComputePreviewStamp() != _displayedPreviewStamp;

    public void Build(DetailsSection section, Window host, float width, in DetailsColumn column)
    {
        var definition = _definition!;
        switch (section)
        {
            case DetailsSection.Header:
                _sections.BuildNameRowWithButtons(host, definition.SpriteId, definition.Glyph, definition.GlyphColor, definition.Name, width, column.HeaderButtons, definition.Rarity);
                break;
            case DetailsSection.Status:
                _sections.BuildStatusSection(host, width, ToggleText.IsLit(definition), _displayedBlocker, _displayedCooldownSeconds);
                break;
            case DetailsSection.Effects:
                _sections.BuildEffectsSection(host, definition, column.Mode, width, column.LineStyle, _preview, activationPreviews.PreviewAura);
                break;
            case DetailsSection.Cost:
                _sections.BuildCostSection(host, definition, width, column.LineStyle, _preview);
                break;
            case DetailsSection.Activation when definition.Activator is { } activator:
                _sections.BuildActivationSection(host, definition, activator, column.Mode, width, column.LineStyle, _preview, isToggle: definition.Toggle is not null, auras: ActivatableDetailsSections.AurasPlacedBy(definition, _preview));
                break;
            case DetailsSection.Resources when definition.Activator is { } activator:
                _sections.BuildResourcesSection(host, activator, width, column.LineStyle);
                break;
            case DetailsSection.OpensInto when definition.Contents is { } contents:
                _sections.BuildDivider(host, width, "Opens into", 0.125f);
                foreach (var line in ItemFactsText.Contents(contents, names))
                {
                    _sections.BuildFixedTextLine(host, width, line, BodyTextColor);
                }

                break;
            case DetailsSection.Description:
                _sections.BuildDescriptionSection(host, definition, width);
                break;
            case DetailsSection.Gold:
                _sections.BuildDivider(host, width);
                _sections.BuildIconTextRow(host, CurrencyLook.Gold.SpriteId, CurrencyLook.Gold.Glyph, CurrencyLook.Gold.GlyphColor, CurrencyLines(column.Mode), width);
                break;
            case DetailsSection.Shop when _displayedShopPricingRows is { Count: > 0 } shopPricingRows:
                BuildShopPricingSection(host, shopPricingRows, width);
                break;
            case DetailsSection.Tags:
                _sections.BuildDivider(host, width);
                foreach (var restriction in ItemRestrictions.Of(definition))
                {
                    var restrictionLine = _sections.BuildFixedTextLine(host, width, ItemFactsText.NameOf(restriction), BodyTextColor);
                    restrictionLine.TooltipText = ItemFactsText.DescriptionOf(restriction);
                    restrictionLine.ShowsTooltipIndicator = true;
                }

                _sections.BuildTagsSection(host, definition.Tags, width, withDivider: false);
                break;
        }
    }

    private int? ComputePreviewStamp() => PreviewEntityId is { } entityId ? activationPreviews.ChangeStampOf(entityId) : null;

    private uint? HeldStackInstanceId => StackInstanceId == ItemDetailsWindow.NoStackInstanceId ? null : StackInstanceId;

    private IReadOnlyList<TooltipRow>? ComputeShopPricingRows() =>
        ShopPricing?.ShopPricingRowsFor(new ItemHoverTarget(EntityId, HeldStackInstanceId, _definition!));

    /// <summary>Why the player can't use the shown stack right now -- only for the player's own activatable stack; a shop's or a corpse's item isn't the player's to use yet.</summary>
    private ActivationBlocker ComputeBlocker() =>
        _definition!.Activator is not null && HeldStackInstanceId is { } stackInstanceId && EntityId == playerQuery.PlayerEntityId
            ? actionStateView.GetItemBlocker(EntityId, stackInstanceId)
            : ActivationBlocker.None;

    /// <summary>Whole seconds, rounded up, until the shown unit's own cooldown ends; 0 when it isn't cooling down or the stack isn't one held.</summary>
    private int ComputeCooldownSeconds() =>
        HeldStackInstanceId is { } stackInstanceId
            ? ModifierDisplayFormatting.SecondsShown(actionStateView.ItemCooldownFramesRemaining(EntityId, stackInstanceId))
            : 0;

    /// <summary>
    /// The lines beside the gold icon, each a label and its price: "Sell: 6g" in simple mode, "Buy: 6g" then "Sell: 6g" in advanced. With a shop
    /// open they are its flat prices for this item (IItemShopPricingSource.ReferencePricesFor), otherwise the item's
    /// GoldValue both ways.
    /// </summary>
    private (string Label, string Value)[] CurrencyLines(DetailsMode mode)
    {
        var (buy, sell) = ShopPricing?.ReferencePricesFor(new ItemHoverTarget(EntityId, HeldStackInstanceId, _definition!)) ?? (_definition!.GoldValue, _definition.GoldValue);
        return mode == DetailsMode.Simple ? [SellLine(sell)] : [BuyLine(buy), SellLine(sell)];
    }

    private static (string Label, string Value) BuyLine(int price) => ("Buy:", $"{price}g");

    private static (string Label, string Value) SellLine(int price) => ("Sell:", $"{price}g");

    /// <summary>"Shop", then the open shop's stock-band table and the receipt for this stack (see InventoryGridContent.ComputeShopRows).</summary>
    private void BuildShopPricingSection(Window host, IReadOnlyList<TooltipRow> rows, float width)
    {
        _sections.BuildDivider(host, width, "Shop", 0.125f);

        var table = services.ElementPoolService.CreateElement<TooltipRowsElement>(host, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { Size = new Vector2(width, TooltipRowsElement.HeightFor(services.FontService, rows)), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        table.Configure(rows);
        host.AddChild(table);
    }
}
