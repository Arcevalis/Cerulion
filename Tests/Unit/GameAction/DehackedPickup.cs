using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.Tests.Unit.GameAction.Util;
using Cerulion.Util;
using Cerulion.World.Entities.Definition.Composer;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using System;
using System.Linq;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

[Collection("GameActions")]
public class DehackedPickup : IDisposable
{
    const string Chaingun = "Chaingun";

    private readonly SinglePlayerWorld World;
    private Player Player => World.Player;

    public DehackedPickup()
    {
        World = WorldAllocator.LoadMap("Resources/box.zip", "box.WAD", "MAP01", GetType().Name, WorldInit, IWadType.Doom2, dehackedPatch: "");
    }

    private void WorldInit(SinglePlayerWorld world)
    {
        // Modify shotgun sprite to blue key.
        // This should cause the player to pickup a blue key instead of the shotgun
        var def = GameActions.GetEntityDefinition(world, Chaingun);
        var frameIndex = DefinitionStateApplier.GetEntityFrame(world.ArchiveCollection.EntityFrameTable, def, Constants.FrameStates.Spawn)!.Value;
        var frame = world.ArchiveCollection.EntityFrameTable.Frames[frameIndex];
        frame.Sprite = "BKEY";
    }

    [Fact(DisplayName = "Item modified with blue key frame pickups up blue key instead")]
    public void PickupItemWithModifiedSprite()
    {
        InventoryUtil.AssertInventoryDoesNotContain(Player, "BlueCard");
        var shotgun = GameActions.CreateEntity(World, Chaingun, Vec3D.Zero);
        World.PerformItemPickup(Player, shotgun);
        InventoryUtil.AssertInventoryContains(Player, "BlueCard");
    }

    [Fact(DisplayName = "Modified dehacked pickup carries over dropped")]
    public void ModifiedDehackedPickupCarriesOverDropped()
    {
        Player.Inventory.Clear();
        InventoryUtil.AssertAmount(Player, "Shell", 0);
        var shotgun = GameActions.CreateEntity(World, "Shotgun", Vec3D.Zero);
        World.PerformItemPickup(Player, shotgun);
        InventoryUtil.AssertAmount(Player, "Shell", 8);

        shotgun = GameActions.CreateEntity(World, "Shotgun", Vec3D.Zero);
        // Dropped shotguns add 4 instead of 8
        shotgun.Flags.SetDropped();
        World.PerformItemPickup(Player, shotgun);
        InventoryUtil.AssertAmount(Player, "Shell", 12);
    }

    [Fact(DisplayName = "Dropped ammo is not modified by skill multiplier")]
    public void DroppedAmmo()
    {
        var ammoNames = World.ArchiveCollection.Dehacked!.AmmoNames.Union(World.ArchiveCollection.Dehacked.AmmoDoubleNames);
        foreach (var ammo in ammoNames)
        {
            Player.Inventory.Clear();
            var droppedAmmo = GameActions.CreateEntity(World, ammo, Vec3D.Zero);
            var droppedAmmoDef = droppedAmmo.Definition;
            droppedAmmo.Flags.SetDropped();
            World.PerformItemPickup(Player, droppedAmmo);
            var baseDef = Cerulion.World.Entities.Inventories.Inventory.GetBaseAmmoDef(droppedAmmoDef);
            InventoryUtil.AssertAmount(Player, baseDef.Name, droppedAmmoDef.Properties.Inventory.Amount);
        }
    }

    public void Dispose()
    {
        GameActions.DestroyCreatedEntities(World);
        GC.SuppressFinalize(this);
    }
}