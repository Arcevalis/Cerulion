using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World.Entities;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Runtime.Map;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

/// <summary>
/// The snapshot a scripted thinker iterator walks, and the read-only Level
/// values scripts see.
/// </summary>
[Collection("GameActions")]
public class ThinkerSnapshot
{
    private const string Resource = "Resources/box.zip";
    private const string File = "box.WAD";

    private static SinglePlayerWorld LoadWorld() =>
        WorldAllocator.LoadMap(Resource, File, "MAP01", Guid.NewGuid().ToString(), _ => { }, IWadType.Doom2);

    [Fact(DisplayName = "An entity snapshot walks every live entity once")]
    public void SnapshotWalksEverything()
    {
        var world = LoadWorld();
        Entity imp = GameActions.CreateEntity(world, "DoomImp", new Vec3D(-256, -64, 0));
        Entity demon = GameActions.CreateEntity(world, "Demon", new Vec3D(-200, -64, 0));

        EntitySnapshot snapshot = world.EntityManager.CreateSnapshot();
        snapshot.Count.Should().BePositive();

        int seen = 0;
        bool sawImp = false;
        bool sawDemon = false;
        Entity? entity;
        while ((entity = snapshot.Next()) != null)
        {
            seen++;
            sawImp |= entity == imp;
            sawDemon |= entity == demon;
        }

        seen.Should().Be(snapshot.Count);
        sawImp.Should().BeTrue();
        sawDemon.Should().BeTrue();
    }

    [Fact(DisplayName = "An entity snapshot skips an entity destroyed before its turn")]
    public void SnapshotSkipsDestroyed()
    {
        var world = LoadWorld();
        Entity imp = GameActions.CreateEntity(world, "DoomImp", new Vec3D(-256, -64, 0));
        GameActions.CreateEntity(world, "Demon", new Vec3D(-200, -64, 0));

        EntitySnapshot snapshot = world.EntityManager.CreateSnapshot();
        int count = snapshot.Count;

        world.EntityManager.Destroy(imp);

        int seen = 0;
        Entity? entity;
        while ((entity = snapshot.Next()) != null)
        {
            entity.Should().NotBe(imp);
            seen++;
        }

        seen.Should().Be(count - 1);
    }

    [Fact(DisplayName = "Level values report the current world")]
    public void LevelValues()
    {
        var world = LoadWorld();
        GameActions.TickWorld(world, 35);

        // `Level` is the stateless LevelLocals view: its members always read the world
        // the script is running in, which is the one this test loaded.
        ZLevelLocals level = ZGlobals.Level;
        level.PixelStretch.Should().Be(1.2f);
        level.MapName.Should().Be("MAP01");
        level.TotalTime.Should().BeGreaterThan(0);
        level.Time.Should().BeGreaterThan(0);
        level.TotalTime.Should().Be(world.GlobalData.TotalTime);
        level.Time.Should().Be(world.LevelTime);
    }
}
