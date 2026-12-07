using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Players;

namespace Cerulion.World.Entities.Actions;

/// <summary>
/// Typed implementations of the action functions that both the DECORATE frame
/// dispatcher and the ZScript standard library call. Keeping one implementation
/// here is what stops the two entry points from drifting apart: the frame
/// dispatcher only reads its arguments and forwards them.
/// </summary>
public static class ActorActions
{
    /// <summary>
    /// Changes an actor's collision size. Unlinking uses the old size and the
    /// relink the new one, which is the order ZDoom uses. <paramref name="testPos"/>
    /// is <c>A_SetSize</c>'s third argument: when it is true the resize is undone
    /// if the actor no longer fits where it stands.
    /// </summary>
    /// <returns>False when <paramref name="testPos"/> rejected the resize.</returns>
    public static bool SetSize(Entity entity, double radius, double height, bool testPos = false)
    {
        if (entity.IsDisposed)
            return false;

        // A negative value means "keep the current one", which is how the action
        // lets a caller change one dimension only.
        if (radius < 0)
            radius = entity.Radius;

        if (height < 0)
            height = entity.Height;

        if (!testPos)
        {
            entity.SetSize(radius, height);
            return true;
        }

        double previousRadius = entity.Radius;
        double previousHeight = entity.Height;

        entity.SetSize(radius, height);
        if (entity.World.PhysicsManager.IsPositionValid(entity, entity.Position.X, entity.Position.Y))
            return true;

        entity.SetSize(previousRadius, previousHeight);
        return false;
    }

    /// <summary>
    /// Gives an inventory item to an actor. A player uses the inventory system;
    /// any other actor gets a scripted item effect instead, which is the only
    /// kind of inventory a non player can hold in this engine.
    /// </summary>
    public static bool GiveInventory(Entity recipient, string itemName, int amount = 1)
    {
        EntityDefinition? definition = recipient.World.EntityManager.DefinitionComposer.GetByName(itemName);
        return definition != null && GiveInventory(recipient, definition, amount);
    }

    /// <inheritdoc cref="GiveInventory(Entity, string, int)"/>
    public static bool GiveInventory(Entity recipient, EntityDefinition definition, int amount = 1)
    {
        if (amount <= 0 || recipient.IsDisposed)
            return false;

        if (recipient.PlayerObj is Player player)
        {
            // Each item is given once so Inventory.Amount applies per item, which
            // is what looping the DECORATE action does. A scripted definition gets
            // its hidden effect from Player.GiveItemBase, on every path that adds
            // the item, including a map pickup.
            bool given = false;
            for (int i = 0; i < amount; i++)
                given |= player.GiveItem(definition, null);

            return given;
        }

        return recipient.AddInventoryEffect(definition, amount);
    }

    /// <summary>
    /// Takes an inventory item from an actor. Removing the last effect destroys
    /// its entity, which runs the script's <c>OnDestroy</c> hook.
    /// </summary>
    public static bool TakeInventory(Entity recipient, string itemName, int amount)
    {
        if (amount <= 0 || recipient.IsDisposed)
            return false;

        if (recipient.PlayerObj is Player player)
        {
            EntityDefinition? definition =
                recipient.World.EntityManager.DefinitionComposer.GetByName(itemName);
            int before = definition != null ? player.Inventory.Amount(definition) : 0;

            player.Inventory.Remove(itemName, amount);

            int after = definition != null ? player.Inventory.Amount(definition) : 0;
            int removed = before - after;

            // Only what actually left the inventory stops the effect, so an over
            // large take does not destroy it early.
            if (removed > 0)
                recipient.RemoveInventoryEffect(itemName, removed);

            return removed > 0;
        }

        return recipient.RemoveInventoryEffect(itemName, amount);
    }
}
