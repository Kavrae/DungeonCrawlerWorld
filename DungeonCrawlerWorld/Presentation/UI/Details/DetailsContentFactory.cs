using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Views;
using Game.World;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.UI.Details;

/// <summary>Makes the content a side of the Comparison window shows: an item stack or an action, as the player would use it.</summary>
public sealed class DetailsContentFactory(
    ElementServices services,
    EffectTextNames names,
    ActionStateView actionStateView,
    ActivationPreviews activationPreviews,
    IPlayerQuery playerQuery)
{
    /// <summary>definition, held as stackInstanceId by entityId, priced by shopPricing while a shop is open.</summary>
    public ItemDetailsContent Item(int entityId, uint stackInstanceId, ItemDefinition definition, IItemShopPricingSource? shopPricing)
    {
        var content = new ItemDetailsContent(services, names, actionStateView, activationPreviews, playerQuery);
        content.Configure(entityId, stackInstanceId, definition, shopPricing);
        return content;
    }

    /// <summary>The player's action definition.</summary>
    public ActionDetailsContent Action(ActionDefinition definition)
    {
        var content = new ActionDetailsContent(services, names, activationPreviews, new ActionDetailsUser(actionStateView, playerQuery));
        content.Configure(definition);
        return content;
    }
}
