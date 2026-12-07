using System;
using System.Collections.Generic;
using System.Linq;
using Cerulion.Geometry.Vectors;
using Cerulion.Models;
using Cerulion.Resources.Definitions.Decorate.States;
using Cerulion.Resources.IWad;
using Cerulion.Util;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// Player sprite layers and script randomness, end to end. The fixture replaces the
/// player class with a script class, adds an overlay to it and draws from a named
/// random stream, so both features run through the real world and the real save model.
/// </summary>
[Collection("GameActions")]
public class ZScriptPSprites
{
    private const string Resource = "Resources/psprites.zip";

    private const string Mod = "psprites.pk3";

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

    [Fact(DisplayName = "A script overlay becomes a layer with the values it set")]
    public void OverlayIsCreated()
    {
        var world = LoadWorld(nameof(OverlayIsCreated));

        GameActions.TickWorld(world, 1);

        PSprite? overlay = world.Player.FindPSprite(1001);
        overlay.Should().NotBeNull();

        // The label came from the player class's own states: a layer other than the
        // weapon is asked of the player class first, and the pistol has no See.
        overlay!.Definition!.Name.Should().Be("ZsOverlayPlayer");
        overlay.X.Should().Be(10);
        overlay.Y.Should().Be(20);
        overlay.Alpha.Should().Be(0.5);
        overlay.Scale.X.Should().Be(2);
        overlay.Scale.Y.Should().Be(2);

        // The label resolved to a real frame: a null frame would still report "not
        // stopped", so the sprite is what proves the lookup worked.
        overlay.IsEmpty.Should().BeFalse();
        overlay.State.Frame.Sprite.Should().Be("PLAY");
    }

    [Fact(DisplayName = "An overlay layer advances through its state chain")]
    public void OverlayTicks()
    {
        var world = LoadWorld(nameof(OverlayTicks));

        GameActions.TickWorld(world, 1);
        int first = world.Player.FindPSprite(1001)!.State.FrameIndex;

        // See is four frames of four tics, so five tics reach the second frame.
        GameActions.TickWorld(world, 5);
        world.Player.FindPSprite(1001)!.State.FrameIndex.Should().NotBe(first);
    }

    [Fact(DisplayName = "A_Overlay can point the weapon layer at a weapon state")]
    public void WeaponLayerIsScriptReachable()
    {
        var world = LoadWorld(nameof(WeaponLayerIsScriptReachable));

        GameActions.TickWorld(world, 1);

        PSprite? weapon = world.Player.FindPSprite(PSpriteLayers.Weapon);
        weapon.Should().NotBeNull();
        weapon!.Definition!.Name.Should().Be("Pistol");
        world.Player.IsWeaponState(Constants.FrameStates.Ready).Should().BeTrue();

        // The engine's own raise reaches Ready too, so the proof that the call landed
        // is the flag, which only a script sets on that layer.
        (weapon.Flags & PSpriteFlags.Alpha).Should().NotBe(0);
    }

    [Fact(DisplayName = "A_ClearOverlays removes the script layers and keeps the weapon")]
    public void ClearOverlaysRemovesLayers()
    {
        var world = LoadWorld(nameof(ClearOverlaysRemovesLayers));

        GameActions.TickWorld(world, 5);
        world.Player.FindPSprite(1001).Should().NotBeNull();

        // The fixture clears the overlays on its twentieth tic.
        GameActions.TickWorld(world, 16);
        world.Player.FindPSprite(1001).Should().BeNull();
        world.Player.FindPSprite(PSpriteLayers.Weapon).Should().NotBeNull();
    }

    [Fact(DisplayName = "The sprite layers survive saving and loading")]
    public void LayersSurviveSaveLoad()
    {
        var world = LoadWorld(nameof(LayersSurviveSaveLoad));

        GameActions.TickWorld(world, 3);

        PSprite overlay = world.Player.FindPSprite(1001)!;
        int frameIndex = overlay.State.FrameIndex;
        int tics = overlay.State.CurrentTick;
        PSprite weaponBefore = world.Player.FindPSprite(PSpriteLayers.Weapon)!;
        double weaponX = weaponBefore.X;
        double weaponY = weaponBefore.Y;

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(LayersSurviveSaveLoad) + "Reloaded", model);

        PSprite? restored = reloaded.Player.FindPSprite(1001);
        restored.Should().NotBeNull();
        restored!.State.FrameIndex.Should().Be(frameIndex);
        restored.State.CurrentTick.Should().Be(tics);
        restored.Alpha.Should().Be(0.5);
        restored.X.Should().Be(10);
        restored.Y.Should().Be(20);
        restored.Scale.X.Should().Be(2);
        restored.Definition!.Name.Should().Be("ZsOverlayPlayer");

        // The weapon layer is saved in the same list. Its offset is the player's
        // weapon offset, so compare it with the value recorded before saving: X is
        // the same property on both sides and cannot prove the offset was carried.
        PSprite weapon = reloaded.Player.FindPSprite(PSpriteLayers.Weapon)!;
        weapon.X.Should().Be(weaponX);
        weapon.Y.Should().Be(weaponY);
        reloaded.Player.WeaponOffset.X.Should().Be(weaponX);
        reloaded.Player.WeaponOffset.Y.Should().Be(weaponY);
    }

    [Fact(DisplayName = "A label that does not exist does not leave an empty layer")]
    public void FailedOverlayDoesNotCreateLayer()
    {
        var world = LoadWorld(nameof(FailedOverlayDoesNotCreateLayer));
        GameActions.TickWorld(world, 1);

        world.Player.PSprites.Overlay(1002, "NoSuchState", noOverride: false).Should().BeFalse();
        world.Player.FindPSprite(1002).Should().BeNull();

        // The failed call must not make the layer exist, or a later nooverride call
        // would be refused by the layer it created and never be able to set a state.
        world.Player.PSprites.Overlay(1002, "See", noOverride: true).Should().BeTrue();
        world.Player.FindPSprite(1002).Should().NotBeNull();
    }

    [Fact(DisplayName = "An overlay without a state allocates the layer")]
    public void EmptyOverlayAllocatesLayer()
    {
        var world = LoadWorld(nameof(EmptyOverlayAllocatesLayer));
        GameActions.TickWorld(world, 1);

        world.Player.PSprites.Overlay(1002, string.Empty, noOverride: false).Should().BeTrue();

        PSprite? layer = world.Player.FindPSprite(1002);
        layer.Should().NotBeNull();
        layer!.IsEmpty.Should().BeTrue();
    }

    [Fact(DisplayName = "A -1 tic frame is held instead of advancing")]
    public void MinusOneFrameIsHeld()
    {
        var world = LoadWorld(nameof(MinusOneFrameIsHeld));
        GameActions.TickWorld(world, 1);

        EntityFrameTable table = world.ArchiveCollection.Definitions.EntityFrameTable;
        EntityFrame? held = table.Frames.FirstOrDefault(frame => frame.Ticks == -1);
        held.Should().NotBeNull();

        // A frame that points at a different frame: without the -1 guard the layer
        // advances on the next tic and the index changes.
        int next = held!.MasterFrameIndex + 1 < table.Frames.Count
            ? held.MasterFrameIndex + 1
            : Math.Max(held.MasterFrameIndex - 1, 0);
        EntityFrame heldFrame = new(table, held.Sprite, held.Frame, -1, held.Properties, null, next, "HeldTest");
        table.AddFrame(heldFrame, mapVanillaFrame: false);

        world.Player.PSprites.SetFrame(1001, heldFrame);
        int index = world.Player.FindPSprite(1001)!.State.FrameIndex;

        GameActions.TickWorld(world, 5);

        PSprite? layer = world.Player.FindPSprite(1001);
        layer.Should().NotBeNull();
        layer!.State.FrameIndex.Should().Be(index);
        layer.State.CurrentTick.Should().Be(-1);
    }

    [Fact(DisplayName = "A save without a weapon layer brings the weapon back")]
    public void SaveWithoutWeaponLayerRestoresWeapon()
    {
        var world = LoadWorld(nameof(SaveWithoutWeaponLayerRestoresWeapon));
        GameActions.TickWorld(world, 1);

        WorldModel model = world.ToWorldModel();
        PlayerModel playerModel = model.Players.Single();
        playerModel.PSprites.RemoveAll(layer => layer.Id is PSpriteLayers.Weapon or PSpriteLayers.Flash);

        var reloaded = LoadWorld(nameof(SaveWithoutWeaponLayerRestoresWeapon) + "Reloaded", model);

        // A save from before the layer table has no layer 1. Without the fallback the
        // player would never raise, fire or draw a weapon again.
        PSprite? weapon = reloaded.Player.FindPSprite(PSpriteLayers.Weapon);
        weapon.Should().NotBeNull();
        weapon!.Definition!.Name.Should().Be("Pistol");
        weapon.IsEmpty.Should().BeFalse();
        reloaded.Player.WeaponOffset.Y.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "A chain that ends on Stop clears the layer")]
    public void StopFrameClearsLayer()
    {
        var world = LoadWorld(nameof(StopFrameClearsLayer));
        GameActions.TickWorld(world, 1);

        EntityFrameTable table = world.ArchiveCollection.Definitions.EntityFrameTable;
        EntityFrame stop = new(table, "PLAY", 0, 2, EntityFrameProperties.Default, null, table.Frames.Count,
            "ZsStop");
        stop.BranchType = ActorStateBranch.Stop;
        table.AddFrame(stop, mapVanillaFrame: false);

        world.Player.PSprites.SetFrame(1001, stop);
        GameActions.TickWorld(world, 3);

        // The reference clears a finished psprite instead of leaving it on the Stop
        // frame, where its action would run again every Tics tics.
        PSprite? layer = world.Player.FindPSprite(1001);
        layer.Should().NotBeNull();
        layer!.State.FrameIndex.Should().Be(Constants.NullFrameIndex);
        layer.IsEmpty.Should().BeTrue();
        layer.State.CurrentTick.Should().Be(0);
    }

    [Fact(DisplayName = "An overlay label resolves against the player class first")]
    public void OverlayLabelPrefersPlayerClass()
    {
        var world = LoadWorld(nameof(OverlayLabelPrefersPlayerClass));
        GameActions.TickWorld(world, 1);

        // Both the player class and the pistol define Spawn, and the player's is the
        // one a call written in a player class means.
        world.Player.PSprites.SetState(1001, "Spawn").Should().BeTrue();

        PSprite layer = world.Player.FindPSprite(1001)!;
        layer.Definition!.Name.Should().Be("ZsOverlayPlayer");
    }

    [Fact(DisplayName = "A state that re-points its own layer does not overflow the stack")]
    public void SelfReferentialOverlayIsCapped()
    {
        var world = LoadWorld(nameof(SelfReferentialOverlayIsCapped));
        GameActions.TickWorld(world, 1);

        // A frame whose action points its own layer back at the label it was entered
        // through: setting a frame runs its action, so without a nesting cap this
        // recurses until the process dies.
        EntityFrameTable table = world.ArchiveCollection.Definitions.EntityFrameTable;
        EntityFrame cycle = new(table, "PLAY", 0, 4, EntityFrameProperties.Default, null, table.Frames.Count,
            "ZsCycle", frameArgs: [1001, "ZsCycle", 0], actionName: "A_Overlay");
        table.AddFrame(cycle, mapVanillaFrame: false);
        world.Player.Definition.States.Labels["ZsCycle"] = cycle.MasterFrameIndex;

        world.Player.PSprites.SetState(1001, "ZsCycle").Should().BeTrue();

        world.Player.FindPSprite(1001)!.State.FrameIndex.Should().Be(cycle.MasterFrameIndex);
    }

    [Fact(DisplayName = "A seeded script stream repeats its sequence")]
    public void RandomStreamRepeats()
    {
        var world = LoadWorld(nameof(RandomStreamRepeats));

        List<int> first = DrawValues(world, "ZsRandomImp");

        // A second instance seeds the same stream on its own first tic, so it draws the
        // same numbers rather than continuing the first instance's sequence.
        List<int> second = DrawValues(world, "ZsRandomImp");

        first.Should().OnlyContain(value => value >= 100 && value <= 200);
        first.Distinct().Count().Should().BeGreaterThan(1);
        second.Should().Equal(first);
    }

    [Fact(DisplayName = "Script random streams survive saving and loading")]
    public void RandomStreamSurvivesSaveLoad()
    {
        var world = LoadWorld(nameof(RandomStreamSurvivesSaveLoad));
        Entity entity = GameActions.CreateEntity(world, "ZsRandomImp", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        // The model records the stream state at this tic; the next draw on the live
        // world is what a load has to reproduce.
        WorldModel model = world.ToWorldModel();
        int id = entity.Id;

        GameActions.TickWorld(world, 1);
        int expected = entity.Health;

        var reloaded = LoadWorld(nameof(RandomStreamSurvivesSaveLoad) + "Reloaded", model);
        Entity? restored = reloaded.EntityManager.FindById(id);
        restored.Should().NotBeNull();

        GameActions.TickWorld(reloaded, 1);
        restored!.Health.Should().Be(expected);
    }

    /// <summary>
    /// Spawns one <paramref name="name"/> and collects its health for five tics. The
    /// class seeds its stream on its first tick and writes a random value every tick
    /// after that.
    /// </summary>
    private static List<int> DrawValues(SinglePlayerWorld world, string name)
    {
        Entity entity = GameActions.CreateEntity(world, name, new Vec3D(-256, -256, 0));

        // The first tick seeds the stream; the draws start on the next one.
        GameActions.TickWorld(world, 1);

        List<int> values = new(5);
        for (int i = 0; i < 5; i++)
        {
            GameActions.TickWorld(world, 1);
            values.Add(entity.Health);
        }

        world.EntityManager.Destroy(entity);
        return values;
    }
}
