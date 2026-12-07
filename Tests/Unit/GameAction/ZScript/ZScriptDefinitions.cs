using System.Collections.Generic;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// End to end coverage for the ZScript definition support: a mod archive with
/// ZSCRIPT and ZMAPINFO lumps is loaded by the real engine and its classes are
/// spawned like any DECORATE actor.
/// </summary>
[Collection("GameActions")]
public class ZScriptDefinitions
{
    private const string Resource = "Resources/zscript.zip";

    private const string Mod = "zscript.pk3";

    private static SinglePlayerWorld LoadWorld(string testKey) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod]);

    [Fact(DisplayName = "ZScript class spawns with properties, flags and inherited states")]
    public void SpawnsScriptedClass()
    {
        var world = LoadWorld(nameof(SpawnsScriptedClass));

        var definition = world.EntityManager.DefinitionComposer.GetByName("ZsImp");
        definition.Should().NotBeNull();
        definition!.IsType("DoomImp").Should().BeTrue();
        definition.Properties.Health.Should().Be(999);
        definition.Properties.Radius.Should().Be(22);
        definition.Properties.MonsterMovementSpeed.Should().Be(9);
        definition.Properties.SeeSound.Should().Be("imp/sight");
        definition.Flags.Solid().Should().BeTrue();
        definition.Flags.Float().Should().BeFalse();

        // The script only overrides Spawn, so See has to come from DoomImp.
        definition.States.Labels.Should().ContainKey("Spawn");
        definition.States.Labels.Should().ContainKey("See");

        Entity entity = GameActions.CreateEntity(world, "ZsImp", new Vec3D(-256, -256, 0));
        entity.Health.Should().Be(999);
        entity.Definition.Name.Should().Be("ZsImp");
    }

    [Fact(DisplayName = "ZScript spawn state overrides the parent state")]
    public void OverridesSpawnState()
    {
        var world = LoadWorld(nameof(OverridesSpawnState));
        var definition = world.EntityManager.DefinitionComposer.GetByName("ZsImp")!;

        definition.SpawnState.Should().NotBeNull();
        var frame = WorldStatic.Frames[definition.SpawnState!.Value];
        frame.Sprite.Should().Be("TROO");
        frame.Ticks.Should().Be(10);
        frame.ActionFunction.Should().NotBeNull();
        frame.ActionFunction!.Method.Name.Should().Be("A_Look");
    }

    [Fact(DisplayName = "ZMAPINFO DoomEdNums assigns editor numbers to ZScript classes")]
    public void AppliesDoomEdNums()
    {
        var world = LoadWorld(nameof(AppliesDoomEdNums));

        var definition = world.EntityManager.DefinitionComposer.GetByName("ZsImp");
        definition.Should().NotBeNull();
        definition!.EditorId.Should().Be(30001);

        var byId = world.EntityManager.DefinitionComposer.GetByID(30001);
        byId.Should().NotBeNull();
        byId!.Name.Should().Be("ZsImp");
    }

    [Fact(DisplayName = "A class using inline state code loads and runs its block")]
    public void LoadsInlineStateCodeClass()
    {
        var world = LoadWorld(nameof(LoadsInlineStateCodeClass));

        var definition = world.EntityManager.DefinitionComposer.GetByName("ZsBroken");
        definition.Should().NotBeNull();

        Entity entity = GameActions.CreateEntity(world, "ZsBroken", new Vec3D(-256, -256, 0));

        // The first frame has no action, so the code block runs when the second
        // frame is entered.
        GameActions.TickWorld(world, 2);
        entity.Health.Should().Be(777);

        world.EntityManager.DefinitionComposer.GetByName("ZsImp").Should().NotBeNull();
        world.Player.Should().NotBeNull();
    }

    [Fact(DisplayName = "Disabling ZScript loading ignores the mod script")]
    public void DisabledByConfig()
    {
        var config = WorldAllocator.CreateConfig();
        config.Compatibility.EnableZScript.Set(false);

        var world = WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", nameof(DisabledByConfig), _ => { },
            IWadType.Doom2, cacheWorld: false, extraFiles: [Mod], config: config);

        world.EntityManager.DefinitionComposer.GetByName("ZsImp").Should().BeNull();
        world.EntityManager.DefinitionComposer.GetByName("DoomImp").Should().NotBeNull();
    }

    [Fact(DisplayName = "ZScript classes and vanilla actors keep separate definitions")]
    public void CoexistsWithVanillaActors()
    {
        var world = LoadWorld(nameof(CoexistsWithVanillaActors));

        var vanilla = world.EntityManager.DefinitionComposer.GetByName("DoomImp");
        vanilla.Should().NotBeNull();
        vanilla!.Properties.Health.Should().Be(60);

        var scripted = world.EntityManager.DefinitionComposer.GetByName("ZsImp");
        scripted.Should().NotBeNull();
        scripted!.Properties.Health.Should().Be(999);

        scripted.Should().NotBeSameAs(vanilla);

        Entity vanillaEntity = GameActions.CreateEntity(world, "DoomImp", new Vec3D(-128, -128, 0));
        Entity scriptedEntity = GameActions.CreateEntity(world, "ZsImp", new Vec3D(-128, 64, 0));

        vanillaEntity.Health.Should().Be(60);
        scriptedEntity.Health.Should().Be(999);
    }
}
