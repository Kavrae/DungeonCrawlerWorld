using Engine.Math;
using Engine.Text;
using Game.Admin;
using Game.Modules.Lootboxes;
using Game.Modules.Rarity;
using Game.World;
using UIEngine.UI;

namespace Presentation.UI;

/// <summary>The Admin Mode entries the map's right-click menu offers, built from the session's AdminTools.</summary>
/// <remarks>Adds its entries unconditionally; the caller decides whether Admin Mode is on. showRefusal puts a refused command's reason where the player sees it (the cursor).</remarks>
public sealed class AdminContextMenuOptions(AdminTools adminTools, Action<FormattedText> showRefusal)
{
    /// <summary>Appends the tile's admin entries: the neighborhood under it with "Regenerate", then a heading naming the tile with "Spawn here", "Build stone wall" or "Remove wall", and "Teleport here", then "Finish floor".</summary>
    public void AddTileOptions(List<DropdownOption> options, Vector3Int tilePosition)
    {
        AddNeighborhoodGroup(options, Neighborhoods.CellOf(tilePosition.X), Neighborhoods.CellOf(tilePosition.Y));

        options.Add(DropdownOption.Header($"Tile ({tilePosition.X}, {tilePosition.Y})"));
        options.Add(DropdownOption.Opening("Spawn here", SpawnChoices(tilePosition)));
        AddWallOption(options, tilePosition);

        var teleportAdminCommands = adminTools.TeleportAdminCommands;
        options.Add(new DropdownOption("Teleport here", null, teleportAdminCommands.CanTeleportPlayer(tilePosition), () => teleportAdminCommands.TryTeleportPlayer(tilePosition)));
        var floorAdminCommands = adminTools.FloorAdminCommands;
        options.Add(new DropdownOption($"Finish floor {floorAdminCommands.CurrentFloor}", null, true, floorAdminCommands.FinishFloor));
        AddRevertLastEditOption(options);
    }

    /// <summary>Appends one occupant's admin entries: "Apply", "Class offers" when it has any, "Remove class" when it has one it can lose, and "Grant loot box".</summary>
    public void AddEntityOptions(List<DropdownOption> options, int entityId)
    {
        options.Add(DropdownOption.Opening("Apply", ApplyChoices(entityId)));
        if (ClassOfferChoices(entityId) is { Count: > 0 } classOffers)
        {
            options.Add(DropdownOption.Opening("Class offers", classOffers));
        }

        if (RemoveClassChoices(entityId) is { Count: > 0 } removableClasses)
        {
            options.Add(DropdownOption.Opening("Remove class", removableClasses));
        }

        options.Add(DropdownOption.Opening("Grant loot box", LootboxTypeChoices(entityId)));
    }

    /// <summary>"Revert last edit", while an inspection edit of an entity that still exists is applied: the same revert as the edited row's button, reachable once the inspector has moved on -- disabled with the reason when its instance can't be found, and a refusal of the value itself shown at the cursor.</summary>
    private void AddRevertLastEditOption(List<DropdownOption> options)
    {
        var edits = adminTools.ComponentPropertyEdits;
        if (edits.Latest() is not { } last)
        {
            return;
        }

        var label = $"Revert last edit ({last.Target.ComponentType.Name}.{last.PropertyName})";
        var refusal = edits.RevertRefusal(last);
        options.Add(new DropdownOption(refusal is null ? label : $"{label} ({refusal})", null, refusal is null, () =>
        {
            if (edits.Revert(last).Refusal is { } writeRefusal)
            {
                showRefusal(writeRefusal);
            }
        }));
    }

    /// <summary>A header naming the neighborhood, then "Regenerate" -- disabled with the reason when the streamer refuses.</summary>
    private void AddNeighborhoodGroup(List<DropdownOption> options, int cellX, int cellY)
    {
        options.Add(DropdownOption.Header($"Neighborhood ({cellX}, {cellY}): x {Neighborhoods.OriginOf(cellX)}..{Neighborhoods.OriginOf(cellX + 1) - 1}, y {Neighborhoods.OriginOf(cellY)}..{Neighborhoods.OriginOf(cellY + 1) - 1}"));

        var neighborhoodAdminCommands = adminTools.NeighborhoodAdminCommands;
        var canRegenerate = neighborhoodAdminCommands.CanRegenerate(cellX, cellY, out var reason);
        options.Add(new DropdownOption(canRegenerate ? "Regenerate" : $"Regenerate ({reason})", null, canRegenerate, () => neighborhoodAdminCommands.TryRegenerate(cellX, cellY)));
    }

    /// <summary>"Remove wall" on a tile with a structure; otherwise "Build stone wall", disabled with the reason when it can't be built (an occupant standing there).</summary>
    private void AddWallOption(List<DropdownOption> options, Vector3Int tilePosition)
    {
        var structureAdminCommands = adminTools.StructureAdminCommands;
        if (structureAdminCommands.CanRemoveStructure(tilePosition))
        {
            options.Add(new DropdownOption("Remove wall", null, true, () => structureAdminCommands.TryRemoveStructure(tilePosition)));
            return;
        }

        var canBuild = structureAdminCommands.CanBuildStoneWall(tilePosition, out var reason);
        options.Add(new DropdownOption(canBuild ? "Build stone wall" : $"Build stone wall ({reason})", null, canBuild, () => structureAdminCommands.TryBuildStoneWall(tilePosition)));
    }

    /// <summary>Every spawnable blueprint, spawned on the tile and layer the menu was opened on.</summary>
    private List<DropdownOption> SpawnChoices(Vector3Int tilePosition)
    {
        var blueprintAdminCommands = adminTools.BlueprintAdminCommands;
        return [.. blueprintAdminCommands.Spawnable().Select(choice => new DropdownOption(choice.Name, null, true, () => blueprintAdminCommands.Spawn(choice.BlueprintId, tilePosition)))];
    }

    /// <summary>Every blueprint that can be built onto an existing entity, applied to entityId -- a class it can't gain disabled with the reason.</summary>
    private List<DropdownOption> ApplyChoices(int entityId)
    {
        var blueprintAdminCommands = adminTools.BlueprintAdminCommands;
        return [.. blueprintAdminCommands.Applicable().Select(choice =>
        {
            var canApply = blueprintAdminCommands.CanApply(entityId, choice.BlueprintId, out var reason);
            return new DropdownOption(canApply ? choice.Name : $"{choice.Name} ({reason})", null, canApply, () => blueprintAdminCommands.Apply(entityId, choice.BlueprintId));
        })];
    }

    /// <summary>Every class offer open to entityId by the floor that made it, each opening a submenu of the classes to choose one of.</summary>
    private List<DropdownOption> ClassOfferChoices(int entityId)
    {
        var classOfferAdminCommands = adminTools.ClassOfferAdminCommands;
        return [.. classOfferAdminCommands.OffersTo(entityId).Select(offer => DropdownOption.Opening(offer.IsForThisFloorOnly ? $"Floor {offer.Floor} only" : $"Floor {offer.Floor}",
            [.. offer.Classes.Select(choice => new DropdownOption(choice.Name, null, true, () => classOfferAdminCommands.Take(offer.Floor, choice.BlueprintId)))]))];
    }

    /// <summary>Every class entityId can lose, each taken back with everything it brought.</summary>
    private List<DropdownOption> RemoveClassChoices(int entityId)
    {
        var blueprintAdminCommands = adminTools.BlueprintAdminCommands;
        return [.. blueprintAdminCommands.RemovableClasses(entityId).Select(choice => new DropdownOption(choice.Name, null, true, () => blueprintAdminCommands.RemoveClass(entityId, choice.BlueprintId)))];
    }

    /// <summary>Every loot box type, each opening a submenu of rarities that grants one box of it to entityId.</summary>
    private List<DropdownOption> LootboxTypeChoices(int entityId)
    {
        var lootboxAdminCommands = adminTools.LootboxAdminCommands;
        return [.. lootboxAdminCommands.Types().Select(type => DropdownOption.Opening(type.Name,
            [.. Enum.GetValues<ItemRarity>().Select(rarity =>
                new DropdownOption(rarity.ToString(), null, true, () => lootboxAdminCommands.Grant(entityId, type.Id, rarity)))]))];
    }
}
