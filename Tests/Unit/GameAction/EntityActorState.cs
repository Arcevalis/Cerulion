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
/// The actor primitives the script standard library builds on: per entity
/// scale, resizing, and scripted teleports.
/// </summary>
[Collection("GameActions")]
public class EntityActorState
{
    private const string Resource = "Resources/box.zip";
    private const string File = "box.WAD";

    private static SinglePlayerWorld LoadWorld() =>
        WorldAllocator.LoadMap(Resource, File, "MAP01", Guid.NewGuid().ToString(), _ => { }, IWadType.Doom2);

    [Fact(DisplayName = "Actor scale defaults to one and copies through the save model")]
    public void ScaleDefaultsAndCopiesToTheModel()
    {
        var world = LoadWorld();
        Entity entity = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));

        entity.Scale.Should().Be(new Vec3D(1, 1, 1));

        entity.Scale = new Vec3D(2, 3, 0.5);
        EntityModel model = entity.ToEntityModel(new EntityModel());

        model.ScaleX.Should().Be(2);
        model.ScaleY.Should().Be(3);
        model.ScaleZ.Should().Be(0.5);

        // Restoring a model puts the scale back, and an older save that omits
        // the fields keeps the default of 1.
        entity.Set(entity.Index, model, entity.Definition, world);
        entity.Scale.Should().Be(new Vec3D(2, 3, 0.5));

        EntityModel legacy = new();
        legacy.ScaleX.Should().Be(1);
        legacy.ScaleY.Should().Be(1);
        legacy.ScaleZ.Should().Be(1);
    }

    [Fact(DisplayName = "Set size changes collision dimensions and relinks")]
    public void SetSizeRelinks()
    {
        var world = LoadWorld();
        Entity entity = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));

        entity.SetSize(64, 96);

        entity.Radius.Should().Be(64);
        entity.Height.Should().Be(96);
        entity.IntersectSectors.Length.Should().BePositive();

        // A size change with linkToWorld false leaves the caller to relink.
        entity.SetSize(16, 32, linkToWorld: false);
        entity.Radius.Should().Be(16);
        entity.Height.Should().Be(32);

        GameActions.TickWorld(world, 3);
        entity.IsDisposed.Should().BeFalse();
    }

    [Fact(DisplayName = "A_SetSize testpos accepts a resize that still fits")]
    public void SetSizeTestPosFits()
    {
        var world = LoadWorld();
        Entity entity = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));

        // A_SetSize's third argument is testpos, not an inverted relink flag. A
        // resize that fits is applied and relinked.
        ActorActions.SetSize(entity, 32, 48, testPos: true).Should().BeTrue();

        entity.Radius.Should().Be(32);
        entity.Height.Should().Be(48);
        entity.IntersectSectors.Length.Should().BePositive();
    }

    [Fact(DisplayName = "A_SetSize keeps a dimension that is passed as -1")]
    public void SetSizeKeepsNegativeDimension()
    {
        var world = LoadWorld();
        Entity entity = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));

        double radius = entity.Radius;
        double height = entity.Height;

        // -1 means "keep the current value", which lets the action change one
        // dimension only.
        ActorActions.SetSize(entity, -1, 128).Should().BeTrue();

        entity.Radius.Should().Be(radius);
        entity.Height.Should().Be(128);
    }

    [Fact(DisplayName = "Set origin moves, relinks, and snaps to the floor")]
    public void SetOriginMovesAndSnaps()
    {
        var world = LoadWorld();
        Entity entity = GameActions.CreateEntity(world, "ZombieMan", new Vec3D(-256, -64, 0));

        var destination = new Vec3D(0, 0, 0);
        entity.SetOrigin(destination, onGround: true);

        var sector = world.ToSubsector(destination.X, destination.Y).Sector;
        entity.Position.X.Should().Be(0);
        entity.Position.Y.Should().Be(0);
        entity.Position.Z.Should().Be(sector.Floor.Z);
        entity.PrevPosition.Should().Be(entity.Position);
        entity.Sector.Id.Should().Be(sector.Id);
        entity.SectorId.Should().Be(sector.Id);
        entity.IntersectSectors.Length.Should().BePositive();
        entity.FloorZ.Should().Be(entity.HighestFloorZ);
        entity.CeilingZ.Should().Be(entity.LowestCeilingZ);

        GameActions.TickWorld(world, 3);
        entity.IsDisposed.Should().BeFalse();
    }
}
