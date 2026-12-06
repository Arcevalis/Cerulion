using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// A real mod (Nash Muhandes' RadiusDebug, BSD licensed, redistributed intact) as
/// a compatibility metric. Its script is written for a full ZScript runtime, so
/// M1 cannot execute it, but loading it must never break the engine and every class
/// it can express has to keep working.
/// </summary>
[Collection("GameActions")]
public class ZScriptRealWorldMods
{
    private const string Resource = "Resources/realworld.zip";

    private const string Mod = "radiusdebug.pk3";

    private static SinglePlayerWorld LoadWorld(string testKey) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod]);

    [Fact(DisplayName = "RadiusDebug loads as a ZScript mod without breaking the map")]
    public void LoadsRadiusDebug()
    {
        var world = LoadWorld(nameof(LoadsRadiusDebug));

        world.WorldState.Should().Be(WorldState.Normal);
        world.Player.Should().NotBeNull();

        // The mod's scripts are found, parsed and lowered. This is the real world
        // check that a script written for a full runtime does not take the engine
        // down.
        var entries = world.ArchiveCollection.Definitions.ZScript;
        entries.Enabled.Should().BeTrue();

        // Two files: zscript.zc and the file it includes. Parsing and lowering ran,
        // so this is not a check that passes when nothing happened at all.
        entries.SourceCount.Should().Be(2);
        entries.ClassCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "RadiusDebug's Actor derived class binds as a definition")]
    public void BindsActorDerivedClass()
    {
        var world = LoadWorld(nameof(BindsActorDerivedClass));

        // "class RadiusDebug : Actor" is the most common ZScript shape: the parent
        // is the native root and has no definition of its own.
        EntityDefinition? definition = world.EntityManager.DefinitionComposer.GetByName("RadiusDebug");

        definition.Should().NotBeNull();
        definition!.Name.Should().Be("RadiusDebug");
        definition.Properties.Radius.Should().Be(1);
        definition.Properties.Height.Should().Be(1);

        // Its spawn state uses the numeric "0000" sprite name, which ZScript uses
        // for an invisible frame.
        definition.SpawnState.Should().NotBeNull();
    }

    [Fact(DisplayName = "RadiusDebug's classes that need a full runtime are skipped, not half loaded")]
    public void SkipsUnsupportedClasses()
    {
        var world = LoadWorld(nameof(SkipsUnsupportedClasses));

        // Inline state code requires execution support, so the whole class is
        // skipped rather than loaded without its Use and Pickup behaviour.
        world.EntityManager.DefinitionComposer.GetByName("RadiusDebugMe").Should().BeNull();

        // EventHandler is an engine class with no actor definition, so this class
        // cannot be built. It is reported as ZS0008 and skipped.
        world.EntityManager.DefinitionComposer.GetByName("RadiusDebugHandler").Should().BeNull();
    }

    [Fact(DisplayName = "RadiusDebug's script code does not run without the M2 standard library")]
    public void DoesNotRunUnsupportedCode()
    {
        var world = LoadWorld(nameof(DoesNotRunUnsupportedCode));
        var runtime = world.ArchiveCollection.Definitions.ZScript.Runtime;

        // The class reads members such as Scale, Level and A_SetSize, which M1 does
        // not provide, so it is reported and gets no behavior. No class in this mod
        // is expressible in M1, so no assembly is built at all. The positive path,
        // where a supported class does compile and run, is covered by
        // ZScriptBehaviors.
        runtime.HasExecution.Should().BeFalse();
        runtime.Behaviors.Should().BeEmpty();

        world.WorldState.Should().Be(WorldState.Normal);
    }

    [Fact(DisplayName = "RadiusDebug's actor can still be spawned and ticked")]
    public void SpawnsAndTicks()
    {
        var world = LoadWorld(nameof(SpawnsAndTicks));
        var entity = GameActions.CreateEntity(world, "RadiusDebug", new Vec3D(-256, -256, 0));

        GameActions.TickWorld(world, 3);

        entity.IsDisposed.Should().BeFalse();
        entity.Definition.Name.Should().Be("RadiusDebug");
        entity.Health.Should().BeGreaterThan(0);
    }
}
