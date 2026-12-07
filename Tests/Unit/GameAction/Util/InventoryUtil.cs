using Cerulion.World.Entities.Players;
using Cerulion.World;
using Cerulion.World.Entities.Definition.States;
using System;
using Cerulion.Util.Extensions;
using Cerulion.Util;
using FluentAssertions;
using Cerulion.World.Entities.Inventories;

namespace Cerulion.Tests.Unit.GameAction.Util;

public static class InventoryUtil
{
    // A_Raise will have been called once so it will be off by WeaponRaiseSpeed
    public const double WeaponBottomRaise = Constants.WeaponBottom - Constants.WeaponRaiseSpeed;

    public static void RunWeaponSwitch(WorldBase world, Player player, string switchToName)
    {
        GameActions.TickWorld(world, () =>
        {
            return player.Weapon == null || !player.Weapon.ReadyState;
        },
        () => { });
    }

    public static void RunWeaponFire(WorldBase world, Player player) =>
        RunWeaponFire(world, player, () => { });

    public static void RunWeaponFire(WorldBase world, Player player, Action onTick)
    {
        player.Weapon.Should().NotBeNull();
        world.Tick();
        GameActions.TickWorld(world, () => { return !player.Weapon!.ReadyToFire; }, onTick);
    }

    public static Weapon GetWeapon(Player player, string name)
    {
        var weapon = player.Inventory.Weapons.GetWeapon(name);
        weapon.Should().NotBeNull();
        return weapon!;
    }

    public static void AssertWeapon(Weapon? weapon, string name)
    {
        weapon.Should().NotBeNull();
        weapon!.Definition.Name.EqualsIgnoreCase(name).Should().BeTrue();
    }

    public static void AssertHasWeapon(Player player, string name) =>
        player.Inventory.Weapons.OwnsWeapon(name).Should().BeTrue();

    public static void AssertDoesNotHaveWeapon(Player player, string name) =>
        player.Inventory.Weapons.OwnsWeapon(name).Should().BeFalse();

    public static void AssertInventoryContains(Player player, string name)
    {
        var def = WorldStatic.World.EntityManager.DefinitionComposer.GetByName(name)!;
        def.Should().NotBeNull();
        player.Inventory.HasItem(name).Should().BeTrue();
        player.Inventory.HasItem(def).Should().BeTrue();
    }

    public static void AssertInventoryDoesNotContain(Player player, string name)
    {
        var def = WorldStatic.World.EntityManager.DefinitionComposer.GetByName(name)!;
        def.Should().NotBeNull();
        player.Inventory.HasItem(name).Should().BeFalse();
        player.Inventory.HasItem(def).Should().BeFalse();
        player.HasItemOrWeapon(def).Should().BeFalse();
    }

    public static void AssertAmount(Player player, string name, int amount)
    {
        var def = WorldStatic.World.EntityManager.DefinitionComposer.GetByName(name)!;
        def.Should().NotBeNull();
        player.Inventory.Amount(name).Should().Be(amount);
        player.Inventory.Amount(def).Should().Be(amount);
    }

    public static void Reset(WorldBase world, Player player)
    {
        player.Inventory.Clear();
        player.SetDefaultInventory();
        player.Inventory.ClearPowerups();
        player.Health = 100;
        player.Armor = 0;
        player.ArmorDefinition = null;
        GameActions.TickWorld(world, 70);
        player.WeaponOffset.Y = Constants.WeaponTop;
    }

    /// <summary>
    /// The frame the weapon layer is on. The weapon no longer holds a frame state of
    /// its own: the player's sprite table owns every layer, so a test asks it.
    /// </summary>
    public static EntityFrame? WeaponFrame(Player player) =>
        player.PSprites.Find(PSpriteLayers.Weapon)?.State.Frame;

    /// <summary>The frame the flash layer is on, or null when there is no flash.</summary>
    public static EntityFrame? FlashFrame(Player player) =>
        player.PSprites.Find(PSpriteLayers.Flash)?.State.Frame;

    /// <summary>True while the flash layer has no frame, which is the idle flash state.</summary>
    public static bool FlashIsIdle(Player player) => FlashFrame(player)?.IsNullFrame ?? true;

    /// <summary>The tics left on the weapon layer's current frame.</summary>
    public static int WeaponTics(Player player) =>
        player.PSprites.Find(PSpriteLayers.Weapon)?.State.CurrentTick ?? 0;
}
