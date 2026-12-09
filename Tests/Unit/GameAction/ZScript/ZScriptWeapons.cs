using System;
using System.Linq;
using System.Reflection;
using Cerulion.Models;
using Cerulion.Resources.IWad;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition.Properties.Components;
using Cerulion.World.Entities.Inventories;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// Weapon behaviours, end to end. The fixture replaces the player class and gives it
/// a script weapon, so the engine's own weapon code drives a class that is not an
/// actor in the map: its fields, hooks and inline state code run on the hidden
/// entity the engine keeps for it.
/// </summary>
[Collection("GameActions")]
public class ZScriptWeapons
{
    private const string Resource = "Resources/zsweapon.zip";

    private const string Mod = "zsweapon.pk3";

    private const string ClassName = "ZsScriptGun";

    /// <summary>
    /// The fixture's weapon field order: shots, tics, effects, glowTics, ammoUse,
    /// ammoType. Named so a fixture reorder fails here instead of silently retargeting
    /// an assertion.
    /// </summary>
    private const int FieldAmmoUse = 4;
    private const int FieldAmmoType = 5;

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

    private static Weapon Gun(SinglePlayerWorld world) =>
        world.Player.Inventory.Weapons.GetWeapon(ClassName)!;

    /// <summary>
    /// Waits for the weapon to be ready, fires one shot and lets the fire chain run
    /// far enough for its second frame's block.
    /// </summary>
    private static void Fire(SinglePlayerWorld world)
    {
        Player player = world.Player;
        GameActions.TickWorld(world,
            () => player.PendingWeapon != null || player.Weapon == null || !player.Weapon.ReadyToFire,
            () => { });

        player.FireWeapon().Should().BeTrue();

        // The shot is requested on this tic and the weapon layer moves on the next
        // weapon tick, so give the chain time to reach its block.
        GameActions.TickWorld(world, 3);
    }

    /// <summary>
    /// One generated script field of the weapon class. The field name is the
    /// generated <c>F{slot}_{declarationIndex}</c>, and the declaration order is the
    /// one the fixture writes: shots, tics, effects, glowTics.
    /// </summary>
    private static int Field(Weapon weapon, int index) => Field(weapon.ScriptBehavior!, index);

    /// <summary>
    /// One generated script field of a behavior. A behavior whose holder is gone is
    /// inert but still readable, which is what a test after a removal needs.
    /// </summary>
    private static int Field(ZBehavior behavior, int index)
    {
        string slot = behavior.GetType().Name.Replace("ZsClass", string.Empty, StringComparison.Ordinal);
        FieldInfo? field = behavior.GetType().GetField($"F{slot}_{index}",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull($"the class declares field {index}");
        return (int)field!.GetValue(behavior)!;
    }

    /// <summary>A generated string field of a behavior, which a <c>name</c> lowers to.</summary>
    private static string StringField(ZBehavior behavior, int index)
    {
        string slot = behavior.GetType().Name.Replace("ZsClass", string.Empty, StringComparison.Ordinal);
        FieldInfo? field = behavior.GetType().GetField($"F{slot}_{index}",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull($"the class declares field {index}");
        return (string)field!.GetValue(behavior)!;
    }

    [Fact(DisplayName = "A weapon class's DECORATE properties are readable")]
    public void WeaponPropertiesRead()
    {
        var world = LoadWorld(nameof(WeaponPropertiesRead));

        Weapon weapon = Gun(world);
        ZBehavior behavior = weapon.ScriptBehavior!;
        WeaponProperty definition = weapon.Definition.Properties.Weapons;

        // The class inherits Pistol's ammo rules, which DECORATE writes in the generic
        // forms; the script reads them through the first attack's names, as the
        // reference's property aliases do. `self` reaches them because a class whose
        // parent is a DECORATE weapon resolves to the native Weapon class.
        definition.AmmoType.Should().Be("Clip", "Pistol declares Weapon.AmmoType \"Clip\"");
        definition.AmmoUse.Should().Be(1, "Pistol declares Weapon.AmmoUse 1");

        Field(behavior, FieldAmmoUse).Should().Be(1, "self.AmmoUse1 plus the default self.MinSelAmmo1");
        StringField(behavior, FieldAmmoType).Should().Be("Clip");
    }

    [Fact(DisplayName = "A script weapon class runs on a hidden entity")]
    public void WeaponClassRuns()
    {
        var world = LoadWorld(nameof(WeaponClassRuns));

        Weapon weapon = Gun(world);
        world.ArchiveCollection.Definitions.ZScript.Runtime.Behaviors.Should().ContainKey(ClassName);

        Entity? holderOrNull = weapon.ScriptEntity;
        holderOrNull.Should().NotBeNull();
        Entity holder = holderOrNull!;
        holder.IsInventoryEffect.Should().BeTrue("the holder is the same hidden entity a scripted item uses");
        holder.Owner().Should().BeSameAs(world.Player);
        weapon.ScriptBehavior.Should().NotBeNull();

        // PostBeginPlay ran when the weapon was given, before the class's first tick.
        Field(weapon, 0).Should().Be(1000);

        // The class's states are psprite states, so the holder is not animating the
        // weapon's pickup chain as if it were an actor.
        holder.FrameState.Frame.IsNullFrame.Should().BeTrue();
    }

    [Fact(DisplayName = "A script weapon ticks and runs DoEffect")]
    public void WeaponTicksAndRunsDoEffect()
    {
        var world = LoadWorld(nameof(WeaponTicksAndRunsDoEffect));

        Weapon weapon = Gun(world);
        Entity holder = weapon.ScriptEntity!;
        double angle = holder.AngleRadians;
        double height = holder.Height;

        GameActions.TickWorld(world, 5);

        Field(weapon, 1).Should().Be(5, "the class's Tick override runs once per tic");
        Field(weapon, 2).Should().Be(5, "an owned inventory item runs DoEffect once per tic");
        holder.AngleRadians.Should().BeGreaterThan(angle);
        holder.Height.Should().BeGreaterThan(height);
    }

    [Fact(DisplayName = "A weapon state block runs with the weapon as invoker")]
    public void FireBlockRuns()
    {
        var world = LoadWorld(nameof(FireBlockRuns));

        Player player = world.Player;
        Weapon weapon = Gun(world);
        int shots = Field(weapon, 0);

        Fire(world);

        // The block belongs to the weapon class, so the weapon's field moved and the
        // invoker it wrote through is the weapon's holder, not the player.
        Field(weapon, 0).Should().BeGreaterThan(shots);
        weapon.ScriptEntity!.Health.Should().Be(5252);
        player.Health.Should().Be(100, "self is the player pawn, but the block wrote invoker");
    }

    [Fact(DisplayName = "An overlay from a weapon state belongs to the weapon")]
    public void OverlayBelongsToWeapon()
    {
        var world = LoadWorld(nameof(OverlayBelongsToWeapon));

        Weapon weapon = Gun(world);
        Entity holder = weapon.ScriptEntity!;
        double radius = holder.Radius;

        // The overlay is created by the weapon's own Fire state.
        Fire(world);

        world.Player.Weapon.Should().BeSameAs(weapon);

        PSprite? glow = world.Player.FindPSprite(1001);
        glow.Should().NotBeNull();
        glow!.Definition!.Name.Should().Be(ClassName, "the call site is a weapon state, so the weapon's label wins");
        glow.Caller.Should().BeSameAs(weapon);

        Field(weapon, 3).Should().BeGreaterThan(0);
        holder.Radius.Should().BeGreaterThan(radius);

        // The player class declares the same label. If it had been picked, its block
        // would have added to the player's health.
        world.Player.Health.Should().Be(100);
    }

    [Fact(DisplayName = "A script weapon survives saving and loading")]
    public void WeaponSurvivesSaveLoad()
    {
        var world = LoadWorld(nameof(WeaponSurvivesSaveLoad));

        Fire(world);

        Weapon weapon = Gun(world);
        int shots = Field(weapon, 0);
        int tics = Field(weapon, 1);

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(WeaponSurvivesSaveLoad) + "Reloaded", model);

        Weapon restored = Gun(reloaded);
        restored.ScriptEntity.Should().NotBeNull();
        Field(restored, 0).Should().Be(shots);
        Field(restored, 1).Should().BeGreaterThanOrEqualTo(tics);

        // The restored holder is adopted, not duplicated, and the overlay keeps the
        // weapon as its caller so a state block's invoker still resolves.
        GameActions.GetEntities(reloaded, ClassName).Count(x => x.IsInventoryEffect).Should().Be(1);
        PSprite? glow = reloaded.Player.FindPSprite(1001);
        glow.Should().NotBeNull();
        glow!.Caller.Should().BeSameAs(restored);
    }

    [Fact(DisplayName = "Taking a script weapon destroys its holder")]
    public void TakingTheWeaponDestroysTheHolder()
    {
        var world = LoadWorld(nameof(TakingTheWeaponDestroysTheHolder));

        Weapon weapon = Gun(world);
        Entity holder = weapon.ScriptEntity!;

        world.Player.Inventory.Remove(ClassName, 1);

        weapon.ScriptEntity.Should().BeNull();
        holder.IsDisposed.Should().BeTrue();
        GameActions.GetEntities(world, ClassName).Should().BeEmpty();

        // The player keeps ticking the weapon while its lower plays, so the holder
        // must not come back: nothing owns it any more and nothing would destroy it.
        GameActions.TickWorld(world, 30);
        weapon.ScriptEntity.Should().BeNull("a weapon that left the inventory has no holder");
        GameActions.GetEntities(world, ClassName).Should().BeEmpty("no orphaned holder may tick for the rest of the map");
    }

    [Fact(DisplayName = "Clearing the inventory destroys every weapon holder")]
    public void ClearingTheInventoryDestroysHolders()
    {
        var world = LoadWorld(nameof(ClearingTheInventoryDestroysHolders));

        Weapon weapon = Gun(world);
        Entity holder = weapon.ScriptEntity!;

        // Let the weapon finish raising. Clearing the inventory then has to lower it
        // over several tics with the animation weapon still pointing at it, which is
        // the window a holder must not be recreated in.
        GameActions.TickWorld(world, 10);
        world.Player.AnimationWeapon.Should().BeSameAs(weapon);

        world.ClearInventory(world.Player);

        holder.IsDisposed.Should().BeTrue();
        GameActions.TickWorld(world, 30);
        GameActions.GetEntities(world, ClassName).Should().BeEmpty("a cleared inventory leaves no holder behind");
        weapon.ScriptEntity.Should().BeNull();
    }

    [Fact(DisplayName = "An overlay from a player state runs the weapon block it resolved to")]
    public void PlayerOverlayRunsWeaponBlock()
    {
        var world = LoadWorld(nameof(PlayerOverlayRunsWeaponBlock));

        Weapon weapon = Gun(world);
        Entity holder = weapon.ScriptEntity!;
        double playerRadius = world.Player.Radius;
        double holderRadius = holder.Radius;

        // The player class's own Spawn state creates layer 1002 with a label only the
        // weapon defines, so the frame belongs to the weapon class even though the
        // call is the player's. The block runs on the weapon's holder, but the
        // layer's caller is the player pawn: that is the reference's
        // CallAction(self, stateowner) split, where a player state passes itself.
        GameActions.TickWorld(world, 5);

        PSprite? layer = world.Player.FindPSprite(1002);
        layer.Should().NotBeNull();
        layer!.Definition!.Name.Should().Be(ClassName, "the label only exists in the weapon class");
        layer.Caller.Should().BeNull("the player's own state pointed the layer, so the pawn is the caller");

        Field(weapon, 3).Should().BeGreaterThan(0, "the frame belongs to the weapon class, so its block runs");
        world.Player.Radius.Should().BeGreaterThan(playerRadius, "invoker is the player pawn, so it grew");
        holder.Radius.Should().Be(holderRadius, "the holder is the block's behavior, not its invoker");
        world.Player.Health.Should().Be(100, "the player's own Glow label was never the one picked");
    }

    [Fact(DisplayName = "An overlay from a weapon state keeps the weapon as invoker")]
    public void OverlayInvokerIsTheReadyWeapon()
    {
        var world = LoadWorld(nameof(OverlayInvokerIsTheReadyWeapon));

        Player player = world.Player;
        Weapon weapon = Gun(world);
        Entity holder = weapon.ScriptEntity!;
        double playerRadius = player.Radius;
        double radius = holder.Radius;

        // The weapon's Fire block creates layer 1003 with a label only the player
        // class defines. The frame therefore belongs to the player, whose block runs,
        // but the layer was pointed by a weapon state, so invoker is the weapon.
        Fire(world);

        PSprite? layer = player.FindPSprite(1003);
        layer.Should().NotBeNull();
        layer!.Definition!.Name.Should().Be("ZsGunPlayer", "only the player class defines that label");
        layer.Caller.Should().BeSameAs(weapon, "the weapon state pointed the layer");

        player.Radius.Should().BeGreaterThan(playerRadius, "self is the pawn, so the block wrote its radius");
        holder.Radius.Should().BeGreaterThan(radius, "invoker is the weapon, so its holder grew");
        player.Health.Should().Be(100, "the player's Glow block, which would have healed, was never picked");
    }

    [Fact(DisplayName = "Removing a weapon clears the caller of its overlays")]
    public void RemovedWeaponClearsTheCaller()
    {
        var world = LoadWorld(nameof(RemovedWeaponClearsTheCaller));

        Player player = world.Player;
        Weapon weapon = Gun(world);

        Fire(world);

        PSprite? glow = player.FindPSprite(1001);
        glow.Should().NotBeNull();
        glow!.Caller.Should().BeSameAs(weapon);

        player.Inventory.Remove(ClassName, 1);

        // The reference's Caller is a pointer to the weapon actor, so it clears when
        // the weapon is destroyed; the layer itself keeps animating. Its block stops
        // because the holder that runs it is gone, not because the caller cleared, and
        // it would resume if the class were given back.
        glow.Caller.Should().BeNull("the weapon that pointed the layer is gone");
        GameActions.TickWorld(world, 5);

        glow.IsEmpty.Should().BeFalse("an orphaned overlay still animates");
    }

    [Fact(DisplayName = "A weapon without a script class creates no holder")]
    public void UnscriptedWeaponHasNoHolder()
    {
        var world = LoadWorld(nameof(UnscriptedWeaponHasNoHolder));

        Weapon? pistol = world.Player.Inventory.Weapons.GetWeapon("Pistol");
        pistol.Should().NotBeNull();
        pistol!.ScriptBehavior.Should().BeNull();
        pistol.ScriptEntity.Should().BeNull();
        world.Player.FindInventoryEffect("Pistol").Should().BeNull();
    }
}
