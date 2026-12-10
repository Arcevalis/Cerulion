using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Players;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.Util;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

/// <summary>
/// The script ray cast on a map with 3D sectors, where the traversal defers a hit to a plane
/// comparison after the loop and the engine lowers a ceiling hit by a puff offset.
/// </summary>
[Collection("GameActions")]
public class LineTrace3DTests : IDisposable
{
    private const string Resource = "Resources/sector3d-physics.zip";

    private const string MapWad = "sector3d-physics.wad";

    private const double OffsetZ = 32;

    private readonly SinglePlayerWorld World;

    /// <summary>Three dimensional sectors only exist when the world says so.</summary>
    private static bool Sector3D => WorldStatic.Sector3D;

    public LineTrace3DTests()
    {
        World = WorldAllocator.LoadMap(Resource, MapWad, "MAP01", GetType().Name, _ => { }, IWadType.Doom2,
            cacheWorld: false);
    }

    public void Dispose() => GameActions.DestroyCreatedEntities(World);

    private Player Player => World.Player;

    [Fact(DisplayName = "A trace on a 3D sector map reports the actor it meets")]
    public void ReportsActorWithSector3D()
    {
        Sector3D.Should().BeTrue("this fixture has 3D sectors");
        GameActions.SetEntityPosition(World, Player, (736, -128, 0));
        Player.AngleRadians = GameActions.GetAngle(Bearing.East);
        Player.PitchRadians = 0;

        Entity target = GameActions.CreateEntity(World, "DoomImp", new Vec3D(800, -128, 0));

        var data = new LineTraceData();
        bool hit = World.TraceLine(Player, Player.AngleRadians, 256, 0, LineTraceOptions.None, OffsetZ, 0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Actor);
        data.HitActor.Should().Be(target);

        // The same ray, passing actors, reaches the wall behind it.
        bool swept = World.TraceLine(Player, Player.AngleRadians, 256, 0, LineTraceOptions.ThroughActors, OffsetZ,
            0, 0, data);

        swept.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Wall);
        data.HitActor.Should().BeNull();
    }

    [Fact(DisplayName = "A trace on a 3D sector map reports the 3D plane itself, not the puff offset")]
    public void ReportsSector3DPlane()
    {
        Sector planeSector = GameActions.GetSector(World, 92);
        GameActions.SetEntityPosition(World, Player, (224, 544, 144));
        Player.AngleRadians = GameActions.GetAngle(Bearing.East);
        Player.PitchRadians = MathHelper.ToRadians(-68);

        // A single plane hit below the start, so the trace reports where the plane is.
        var data = new LineTraceData();
        bool hit = World.TraceLine(Player, Player.AngleRadians, 512, Player.PitchRadians, LineTraceOptions.None,
            OffsetZ, 0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Ceiling);
        data.SectorPlane.Should().Be(1);
        data.HitSector.Should().Be(planeSector);
        data.HitLocation.Z.Should().BeApproximately(planeSector.Ceiling.Z, 1e-6);
    }
}
