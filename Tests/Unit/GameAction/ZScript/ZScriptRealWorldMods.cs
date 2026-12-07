using System;
using System.Linq;
using System.Reflection;
using Cerulion.Geometry.Vectors;
using Cerulion.Models;
using Cerulion.Resources.Definitions.ModelDef;
using Cerulion.Resources.IWad;
using Cerulion.Resources.Models;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Actions;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Players;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// A real mod (Nash Muhandes' RadiusDebug, BSD licensed, redistributed intact) as
/// the compatibility metric for M2. It has to load, run and render: an actor with
/// a tick override, a CustomInventory with inline state code and DoEffect, a
/// world EventHandler, a CVARINFO global, a local array, a model and cross object
/// script field writes.
/// </summary>
[Collection("GameActions")]
public class ZScriptRealWorldMods
{
    private const string Resource = "Resources/realworld.zip";

    private const string Mod = "radiusdebug.pk3";

    private const int RadiusDebugAll = 5;

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

    [Fact(DisplayName = "RadiusDebug loads as a ZScript mod without breaking the map")]
    public void LoadsRadiusDebug()
    {
        var world = LoadWorld(nameof(LoadsRadiusDebug));

        world.WorldState.Should().Be(WorldState.Normal);
        world.Player.Should().NotBeNull();

        var entries = world.ArchiveCollection.Definitions.ZScript;
        entries.Enabled.Should().BeTrue();

        // Two files: zscript.zc and the file it includes. The two actor classes
        // have definitions; the event handler does not, it is registered instead.
        entries.SourceCount.Should().Be(2);
        entries.ClassCount.Should().Be(2);
    }

    [Fact(DisplayName = "RadiusDebug's Actor derived class binds as a definition")]
    public void BindsActorDerivedClass()
    {
        var world = LoadWorld(nameof(BindsActorDerivedClass));

        EntityDefinition? definition = world.EntityManager.DefinitionComposer.GetByName("RadiusDebug");

        definition.Should().NotBeNull();
        definition!.Name.Should().Be("RadiusDebug");
        definition.Properties.Radius.Should().Be(1);
        definition.Properties.Height.Should().Be(1);

        // Its spawn state uses the numeric "0000" sprite name, which ZScript uses
        // for an invisible frame.
        definition.SpawnState.Should().NotBeNull();
    }

    [Fact(DisplayName = "RadiusDebug's script classes all compile and run")]
    public void RunsEveryClass()
    {
        var world = LoadWorld(nameof(RunsEveryClass));
        var runtime = world.ArchiveCollection.Definitions.ZScript.Runtime;

        runtime.HasExecution.Should().BeTrue();

        // The two actors get entity behaviors; the handler is a world level class
        // with one instance, not an entity, so it is registered separately.
        runtime.Behaviors.Keys.Should().BeEquivalentTo("RadiusDebug", "RadiusDebugMe");
        runtime.EventHandlers.Keys.Should().Contain("RadiusDebugHandler");
        world.ScriptEventHandlers.Should().HaveCount(1);
        world.ScriptEventHandlers[0].ScriptClassName.Should().Be("RadiusDebugHandler");

        world.EntityManager.DefinitionComposer.GetByName("RadiusDebugMe").Should().NotBeNull();
        world.EntityManager.DefinitionComposer.GetByName("RadiusDebugHandler").Should().BeNull();
    }

    [Fact(DisplayName = "RadiusDebug's handler reacts to its CVARINFO global by spawning debug models")]
    public void HandlerSpawnsDebugModels()
    {
        var world = LoadWorld(nameof(HandlerSpawnsDebugModels));

        // The handler reads the cvar every tic and rebuilds the debug set when it
        // changes, which is what the mod expects the player to do at the console.
        world.ArchiveCollection.CVars.Get("radiusdebugmode").Should().NotBeNull();
        world.ArchiveCollection.CVars.Get("radiusdebugmode")!.SetInt(RadiusDebugAll);

        GameActions.TickWorld(world, 4);

        Entity? cube = GameActions.FindEntity(world, "RadiusDebug");
        cube.Should().NotBeNull("the handler gives RadiusDebugMe to the actors and its DoEffect spawns a cube");

        // RadiusDebug.Tick scales the model from the attached actor's radius and
        // height, which only works if DoEffect attached it through the cross object
        // script field write. A script's Scale is two dimensional, so its X is the
        // horizontal stretch and its Y is the vertical one, which Entity keeps on Z.
        Entity player = world.Player;
        cube!.Scale.X.Should().BeApproximately(player.Radius * 2, 0.001);
        cube.Scale.Z.Should().BeApproximately(player.Height * 1.2, 0.001);

        // A_SetSize copied the attached actor's size and SetOrigin moved the cube
        // onto it.
        cube.Radius.Should().BeApproximately(player.Radius, 0.001);
        cube.Position.X.Should().BeApproximately(player.Position.X, 0.001);
        cube.Position.Y.Should().BeApproximately(player.Position.Y, 0.001);

        // The handed out item is backed by a hidden effect entity owned by the
        // player, because a player inventory has no actors to tick DoEffect.
        Entity? heldItem = player.FindInventoryEffect("RadiusDebugMe");
        heldItem.Should().NotBeNull();
        heldItem!.IsInventoryEffect.Should().BeTrue();
        heldItem.Owner().Should().Be(player);

        // The handler's WorldTick ran with the script timers, which is what the
        // in-client profiler shows next to the entity script cost.
        world.Profiler.World.TickScriptEvent.TotalMilliseconds.Should().BeGreaterThan(0);

        // The renderer path exists end to end: the definition has its MODELDEF
        // block, the spawn frame maps to it, and the MD3 asset is readable out of
        // the mod archive.
        cube.Definition.Model.Should().NotBeNull();
        cube.Definition.Model!.TryGetFrame("0000", 0, out ModelFrameMapping mapping).Should().BeTrue();
        mapping.ModelIndex.Should().Be(0);

        var entry = world.ArchiveCollection.FindEntryByPath("models/RadiusDebug/RadiusDebug.md3");
        entry.Should().NotBeNull();
        Md3Model? model = Md3Model.Load("models/RadiusDebug/RadiusDebug.md3", entry!.ReadData());
        model.Should().NotBeNull();
        model!.Surfaces.Should().NotBeEmpty();
    }

    [Fact(DisplayName = "RadiusDebug's handler state is saved and restored")]
    public void HandlerStateSurvivesSaveLoad()
    {
        var world = LoadWorld(nameof(HandlerStateSurvivesSaveLoad));
        world.ArchiveCollection.CVars.Get("radiusdebugmode")!.SetInt(RadiusDebugAll);
        GameActions.TickWorld(world, 2);

        WorldModel model = world.ToWorldModel();
        ScriptHandlerStateModel state = model.EventHandlerStates.Should().ContainSingle().Subject;
        state.ClassName.Should().Be("RadiusDebugHandler");
        state.State.Should().NotBeEmpty();

        // A handler is recreated from the mod, not from the save, and its fields
        // come from the state the save carried.
        var reloaded = LoadWorld(nameof(HandlerStateSurvivesSaveLoad) + "Reloaded", model);
        reloaded.ScriptEventHandlers.Should().HaveCount(1);
        reloaded.ScriptEventHandlers[0].ScriptClassName.Should().Be("RadiusDebugHandler");
        reloaded.ScriptEventHandlers[0].IsFaulted.Should().BeFalse();

        // The fields themselves travel, not just the class name: the handler had
        // just picked mode 5 up from the cvar, in all three of its fields. The
        // generated names carry the class slot, so they are found, not assumed.
        Type handlerType = reloaded.ScriptEventHandlers[0].GetType();
        var fields = handlerType.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(x => x.Name.Length > 0 && x.Name[0] == 'F')
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

        fields.Should().HaveCount(3);
        foreach (FieldInfo field in fields)
            field.GetValue(reloaded.ScriptEventHandlers[0]).Should().Be(RadiusDebugAll);
    }

    [Fact(DisplayName = "RadiusDebug's player item effect follows the real inventory")]
    public void PlayerItemEffectFollowsInventory()
    {
        var world = LoadWorld(nameof(PlayerItemEffectFollowsInventory));
        Player player = world.Player;
        player.Inventory.Clear();

        ActorActions.GiveInventory(player, "RadiusDebugMe", 1).Should().BeTrue();
        player.Inventory.Amount("RadiusDebugMe").Should().Be(1);

        Entity? effect = player.FindInventoryEffect("RadiusDebugMe");
        effect.Should().NotBeNull();
        effect!.Owner().Should().Be(player);

        // Inventory.MaxAmount is 1, so a second gift adds no item and no phantom
        // effect amount.
        ActorActions.GiveInventory(player, "RadiusDebugMe", 1).Should().BeFalse();
        player.Inventory.Amount("RadiusDebugMe").Should().Be(1);
        effect.InventoryEffectAmount.Should().Be(1);

        // Taking more than the player holds removes only what was there, and the
        // item effect goes away with the last unit.
        ActorActions.TakeInventory(player, "RadiusDebugMe", 5).Should().BeTrue();
        player.Inventory.Amount("RadiusDebugMe").Should().Be(0);
        effect.IsDisposed.Should().BeTrue();
        player.FindInventoryEffect("RadiusDebugMe").Should().BeNull();
    }

    [Fact(DisplayName = "RadiusDebug's actor destroys itself when nothing is attached")]
    public void UnattachedCubeDestroysItself()
    {
        var world = LoadWorld(nameof(UnattachedCubeDestroysItself));
        var entity = GameActions.CreateEntity(world, "RadiusDebug", new Vec3D(-256, -256, 0));

        // Tick() calls Destroy() when AttachTo is null, which is the script's own
        // behaviour and proof that the override executes.
        GameActions.TickWorld(world, 2);

        entity.IsDisposed.Should().BeTrue();
    }
}
