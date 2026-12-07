using System.Linq;
using Cerulion.Geometry.Vectors;
using Cerulion.Models;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// End to end script execution: a compiled ZScript class spawned in a real world
/// runs its Tick override, and failure modes stay contained.
/// </summary>
[Collection("GameActions")]
public class ZScriptBehaviors
{
    private const string Resource = "Resources/zscript.zip";

    private const string Mod = "zscript.pk3";

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

    [Fact(DisplayName = "ZScript Tick runs every world tic and writes through self")]
    public void TickRunsEveryTic()
    {
        var world = LoadWorld(nameof(TickRunsEveryTic));

        Entity entity = GameActions.CreateEntity(world, "ZsTicker", new Vec3D(-256, -256, 0));

        // PostBeginPlay sets counter to 10, then each tic increments it and writes
        // Health = 500 + counter.
        entity.Health.Should().Be(60);

        GameActions.TickWorld(world, 3);

        entity.Health.Should().Be(513);
    }

    [Fact(DisplayName = "ZScript PostBeginPlay runs once at spawn")]
    public void PostBeginPlayRunsOnce()
    {
        var world = LoadWorld(nameof(PostBeginPlayRunsOnce));
        Entity entity = GameActions.CreateEntity(world, "ZsTicker", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 1);
        entity.Health.Should().Be(511);

        GameActions.TickWorld(world, 1);
        entity.Health.Should().Be(512);
    }

    [Fact(DisplayName = "ZScript override in a subclass calls Super and adds to it")]
    public void SubclassOverrideCallsSuper()
    {
        var world = LoadWorld(nameof(SubclassOverrideCallsSuper));
        Entity entity = GameActions.CreateEntity(world, "ZsChild", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        // The parent sets Health = 500 + 13, then the child adds one.
        entity.Health.Should().Be(514);
    }

    [Fact(DisplayName = "A class without script code keeps running as a normal actor")]
    public void ClassWithoutCodeIsUnaffected()
    {
        var world = LoadWorld(nameof(ClassWithoutCodeIsUnaffected));
        Entity entity = GameActions.CreateEntity(world, "ZsImp", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        entity.Health.Should().Be(999);
    }

    [Fact(DisplayName = "A script exception faults its behavior but not the world")]
    public void ScriptExceptionIsContained()
    {
        var world = LoadWorld(nameof(ScriptExceptionIsContained));

        Entity faulty = GameActions.CreateEntity(world, "ZsFaulty", new Vec3D(-256, -256, 0));
        Entity ticker = GameActions.CreateEntity(world, "ZsTicker", new Vec3D(-128, -128, 0));

        GameActions.TickWorld(world, 3);

        // The faulty behavior wrote nothing before it threw.
        faulty.Health.Should().Be(60);

        // Its neighbour keeps ticking.
        ticker.Health.Should().Be(513);

        world.WorldState.Should().Be(WorldState.Normal);
    }

    [Fact(DisplayName = "A runaway script is stopped by the execution budget")]
    public void RunawayScriptIsStopped()
    {
        var world = LoadWorld(nameof(RunawayScriptIsStopped));
        Entity entity = GameActions.CreateEntity(world, "ZsRunaway", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 2);

        entity.Health.Should().Be(60);
        world.WorldState.Should().Be(WorldState.Normal);
    }

    [Fact(DisplayName = "A class with a script error keeps its definition but gets no behavior")]
    public void ScriptErrorKeepsDefinition()
    {
        var world = LoadWorld(nameof(ScriptErrorKeepsDefinition));

        var definition = world.EntityManager.DefinitionComposer.GetByName("ZsSemanticError");
        definition.Should().NotBeNull();

        Entity entity = GameActions.CreateEntity(world, "ZsSemanticError", new Vec3D(-256, -256, 0));
        GameActions.TickWorld(world, 3);

        entity.Health.Should().Be(60);
    }

    [Fact(DisplayName = "Only classes with executable code are compiled")]
    public void OnlyExecutableClassesAreCompiled()
    {
        var world = LoadWorld(nameof(OnlyExecutableClassesAreCompiled));
        var runtime = world.ArchiveCollection.Definitions.ZScript.Runtime;

        runtime.HasExecution.Should().BeTrue();
        runtime.Behaviors.Keys.Should().BeEquivalentTo("ZsTicker", "ZsChild", "ZsFaulty", "ZsRunaway", "ZsBroken",
            "ZsCaster", "ZsInvoker");
        world.ArchiveCollection.Definitions.ZScript.ExecutableClassCount.Should().Be(7);
    }

    [Fact(DisplayName = "ZScript includes are part of the compiled unit")]
    public void IncludesArePartOfTheUnit()
    {
        var world = LoadWorld(nameof(IncludesArePartOfTheUnit));
        var entries = world.ArchiveCollection.Definitions.ZScript;

        // zscript.zs plus the included zscript/extra.zs. The cache is keyed by the
        // same list, so editing only the include recompiles.
        entries.SourceCount.Should().Be(2);

        // The included constant reaches a definition, which proves the include was
        // expanded rather than skipped.
        world.EntityManager.DefinitionComposer.GetByName("ZsImp")!.Properties.Health.Should().Be(999);
    }

    [Fact(DisplayName = "ZScript tick time is counted by the world profiler")]
    public void ScriptTickIsProfiled()
    {
        var world = LoadWorld(nameof(ScriptTickIsProfiled));
        GameActions.CreateEntity(world, "ZsTicker", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        // The timer is nested inside TickEntity, so the overlay can show how much
        // of the entity tick the script owns.
        world.Profiler.World.TickScript.TotalMilliseconds.Should().BeGreaterThan(0);
        world.Profiler.World.TickEntity.TotalMilliseconds.Should()
            .BeGreaterThanOrEqualTo(world.Profiler.World.TickScript.TotalMilliseconds);
    }

    [Fact(DisplayName = "ZScript OnDestroy runs while self still resolves")]
    public void OnDestroyRunsWithLiveSelf()
    {
        var world = LoadWorld(nameof(OnDestroyRunsWithLiveSelf));
        Entity entity = GameActions.CreateEntity(world, "ZsTicker", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 1);
        entity.Health.Should().Be(511);

        world.EntityManager.Destroy(entity);

        entity.IsDisposed.Should().BeTrue();

        // The fixture writes 777 only inside `if (self)`, so a dead handle during
        // the hook would leave the tick value in place.
        entity.Health.Should().Be(777);
    }

    [Fact(DisplayName = "ZScript behaviors and their fields survive saving and loading")]
    public void BehaviorsSurviveSaveLoad()
    {
        var world = LoadWorld(nameof(BehaviorsSurviveSaveLoad));
        Entity entity = GameActions.CreateEntity(world, "ZsTicker", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);
        entity.Health.Should().Be(513);

        // Captured before the reload, because loading disposes the world and with it
        // the entity this id came from.
        int id = entity.Id;

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(BehaviorsSurviveSaveLoad) + "Reloaded", model);

        Entity? restored = reloaded.EntityManager.FindById(id);
        restored.Should().NotBeNull();
        restored!.Health.Should().Be(513);

        // The save carries the script field, so the counter resumes at 13 and the
        // next tic writes 514. PostBeginPlay is not replayed, as before.
        GameActions.TickWorld(reloaded, 1);
        restored.Health.Should().Be(514);
    }

    [Fact(DisplayName = "A cast to a class the object is not yields null instead of faulting")]
    public void WrongClassCastYieldsNull()
    {
        var world = LoadWorld(nameof(WrongClassCastYieldsNull));
        Entity entity = GameActions.CreateEntity(world, "ZsCaster", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        // ZsCaster is not a ZsTicker, so the cast is null and the else branch runs:
        // 200 + 3 tics. Keeping the handle would have reached `other.counter`, faulted
        // the behavior and left health at the imp's own 60 for the rest of the map.
        entity.Health.Should().Be(203);
    }

    [Fact(DisplayName = "A state code block reads invoker as the actor that owns the state")]
    public void StateCodeSeesInvoker()
    {
        var world = LoadWorld(nameof(StateCodeSeesInvoker));
        Entity entity = GameActions.CreateEntity(world, "ZsInvoker", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        // The fixture writes 314 through `invoker` from a Spawn state block. For an
        // actor state the invoker is the actor itself, so the write lands here.
        entity.Health.Should().Be(314);
    }
}
