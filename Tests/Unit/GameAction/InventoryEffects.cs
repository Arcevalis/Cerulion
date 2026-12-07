using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Models;
using Cerulion.Resources.IWad;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Actions;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

/// <summary>
/// Scripted inventory effects: an item given to a non player actor becomes a
/// hidden entity that ticks and follows its owner.
/// </summary>
[Collection("GameActions")]
public class InventoryEffects
{
    private const string Resource = "Resources/box.zip";
    private const string File = "box.WAD";

    private static SinglePlayerWorld LoadWorld() =>
        WorldAllocator.LoadMap(Resource, File, "MAP01", Guid.NewGuid().ToString(), _ => { }, IWadType.Doom2);

    [Fact(DisplayName = "Giving an inventory effect to a monster creates a hidden entity")]
    public void GiftCreatesHiddenEffect()
    {
        var world = LoadWorld();
        Entity monster = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));

        ActorActions.GiveInventory(monster, "CustomInventory", 1).Should().BeTrue();

        Entity? effect = monster.FindInventoryEffect("CustomInventory");
        effect.Should().NotBeNull();
        effect!.IsInventoryEffect.Should().BeTrue();
        effect.InventoryEffectAmount.Should().Be(1);
        effect.Owner().Should().Be(monster);
        effect.IsDisposed.Should().BeFalse();
        effect.Flags.NoBlockmap().Should().BeTrue();
        effect.Flags.NoGravity().Should().BeTrue();
        effect.Flags.Solid().Should().BeFalse();
        effect.Flags.Shootable().Should().BeFalse();

        // It is still a thinker, so it links to sectors and ticks.
        effect.IntersectSectors.Length.Should().BePositive();
        GameActions.TickWorld(world, 3);
        effect.IsDisposed.Should().BeFalse();

        // Giving more stacks on the same entity.
        ActorActions.GiveInventory(monster, "CustomInventory", 2).Should().BeTrue();
        monster.FindInventoryEffect("CustomInventory").Should().Be(effect);
        effect.InventoryEffectAmount.Should().Be(3);
    }

    [Fact(DisplayName = "Taking an inventory effect destroys it when the last unit goes")]
    public void TakeDestroysOnLastUnit()
    {
        var world = LoadWorld();
        Entity monster = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));
        ActorActions.GiveInventory(monster, "CustomInventory", 3);

        Entity effect = monster.FindInventoryEffect("CustomInventory")!;

        ActorActions.TakeInventory(monster, "CustomInventory", 1).Should().BeTrue();
        effect.InventoryEffectAmount.Should().Be(2);
        effect.IsDisposed.Should().BeFalse();

        ActorActions.TakeInventory(monster, "CustomInventory", 2).Should().BeTrue();
        effect.IsDisposed.Should().BeTrue();
        monster.FindInventoryEffect("CustomInventory").Should().BeNull();

        // Taking something the actor does not hold is a no-op, not a crash.
        ActorActions.TakeInventory(monster, "CustomInventory", 1).Should().BeFalse();
    }

    [Fact(DisplayName = "Destroying the owner destroys its inventory effects")]
    public void OwnerDeathDestroysEffects()
    {
        var world = LoadWorld();
        Entity monster = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));
        ActorActions.GiveInventory(monster, "CustomInventory", 1);
        Entity effect = monster.FindInventoryEffect("CustomInventory")!;

        world.EntityManager.Destroy(monster);

        monster.IsDisposed.Should().BeTrue();
        effect.IsDisposed.Should().BeTrue();
    }

    [Fact(DisplayName = "Inventory effects are not rendered as actors")]
    public void EffectModelRoundTrips()
    {
        var world = LoadWorld();
        Entity monster = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));
        ActorActions.GiveInventory(monster, "CustomInventory", 2);
        Entity effect = monster.FindInventoryEffect("CustomInventory")!;

        EntityModel model = effect.ToEntityModel(new EntityModel());
        model.IsInventoryEffect.Should().BeTrue();
        model.InventoryEffectAmount.Should().Be(2);
    }

    [Fact(DisplayName = "Players still use the real inventory")]
    public void PlayerGiftUsesInventory()
    {
        var world = LoadWorld();
        world.Player.Inventory.Clear();

        // A Clip is ten rounds, so two of them are twenty and one taken is ten.
        ActorActions.GiveInventory(world.Player, "Clip", 2).Should().BeTrue();
        world.Player.Inventory.Amount("Clip").Should().Be(20);
        world.Player.FindInventoryEffect("Clip").Should().BeNull();

        // Removing ammo takes rounds, which is what ZDoom's TakeInventory does.
        ActorActions.TakeInventory(world.Player, "Clip", 20).Should().BeTrue();
        world.Player.Inventory.Amount("Clip").Should().Be(0);
    }
}
