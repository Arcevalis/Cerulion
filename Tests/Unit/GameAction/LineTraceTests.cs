using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Players;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Impl.SinglePlayer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction;

/// <summary>
/// The engine's ray cast, which the script's <c>Actor.LineTrace</c> is the wrapper of.
/// </summary>
/// <remarks>
/// The fixture is the box map with its ceiling flat set to F_SKY1 and that flat shipped by
/// the fixture archive, so the ceiling is a real sky surface here and the no-sky rule can be
/// exercised. The box spans x and y from -640 to 0 and is 128 high, and the player starts
/// outside it at (-768, -384) facing almost due east, so a forward trace reaches the west
/// wall at x = -640 after about 128 units.
/// </remarks>
[Collection("GameActions")]
public class LineTraceTests : IDisposable
{
    private const string Resource = "Resources/zstrace.zip";

    private const string MapWad = "zstrace.WAD";

    private const string Mod = "zstrace.pk3";

    /// <summary>The height a trace starts at, above the player's feet.</summary>
    private const double StartOffsetZ = 32;

    /// <summary>The box's floor is 0 and its ceiling 128, so the start is 64 from each.</summary>
    private const double PlaneOffsetZ = 64;

    private readonly SinglePlayerWorld World;

    private Player Player => World.Player;

    public LineTraceTests()
    {
        World = WorldAllocator.LoadMap(Resource, MapWad, "MAP01", GetType().Name, _ => { }, IWadType.Doom2,
            cacheWorld: false, extraFiles: [Mod]);
    }

    public void Dispose() => GameActions.DestroyCreatedEntities(World);

    private Vec3D Start(double offsetZ) => new(Player.Position.X, Player.Position.Y, Player.Position.Z + offsetZ);

    private string TextureName(int handle) =>
        handle <= 0 ? string.Empty : World.ArchiveCollection.TextureManager.GetTexture(handle).Name;

    [Fact(DisplayName = "A forward trace reports the wall, its side, its texture and the distance")]
    public void ReportsWall()
    {
        Vec3D start = Start(StartOffsetZ);
        var data = new LineTraceData();

        bool hit = World.TraceLine(Player, Player.AngleRadians, 1024, 0, LineTraceOptions.None, StartOffsetZ, 0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Wall);
        data.HitLine.Should().NotBeNull("a wall hit names the line it hit");
        Player.Sector.Lines.Should().Contain(data.HitLine, "the box is one sector, so its walls are its own lines");
        data.HitSector.Should().Be(Player.Sector);
        data.HitActor.Should().BeNull();

        // A one-sided wall has no upper or lower tier, so the middle texture is what the ray
        // meets, and the side it reports is the one that faces the ray.
        data.LinePart.Should().Be(1);
        data.LineSide.Should().Be(0);
        Side facing = data.LineSide == 0 ? data.HitLine!.Front : data.HitLine!.Back!;
        facing.Sector.Should().Be(Player.Sector);
        TextureName(data.TextureHandle).Should().Be(TextureName(facing.Middle.TextureHandle));
        TextureName(data.TextureHandle).Should().NotBeEmpty();

        // The west wall is at x = -640 and the player is at x = -768.
        data.HitLocation.X.Should().BeApproximately(-640, 0.01);
        data.Distance.Should().BeApproximately(data.HitLocation.Distance(start), 1e-6);
        data.Distance.Should().BeApproximately(128, 0.5);
        data.HitDir.X.Should().BeApproximately(Math.Cos(Player.AngleRadians), 1e-9);
        data.HitDir.Z.Should().Be(0);
        data.SectorPlane.Should().Be(0);
        data.NumPortals.Should().Be(0);
    }

    [Fact(DisplayName = "A straight down trace reports the floor it meets")]
    public void ReportsFloor()
    {
        Vec3D start = Start(PlaneOffsetZ);
        var data = new LineTraceData();

        bool hit = World.TraceLine(Player, Player.AngleRadians, 512, -Math.PI / 2, LineTraceOptions.None, PlaneOffsetZ,
            0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Floor);
        data.SectorPlane.Should().Be(0);
        data.HitSector.Should().Be(Player.Sector);
        data.HitLocation.Z.Should().BeApproximately(Player.Sector.Floor.Z, 1e-6);
        data.Distance.Should().BeApproximately(start.Z - Player.Sector.Floor.Z, 1e-6);
        TextureName(data.TextureHandle).Should().Be(TextureName(Player.Sector.Floor.TextureHandle));
    }

    [Fact(DisplayName = "A straight up trace reports the ceiling, and the no-sky flag turns a sky into a miss")]
    public void ReportsCeilingAndSky()
    {
        Vec3D start = Start(PlaneOffsetZ);
        var data = new LineTraceData();

        bool hit = World.TraceLine(Player, Player.AngleRadians, 512, Math.PI / 2, LineTraceOptions.None, PlaneOffsetZ,
            0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Ceiling);
        data.SectorPlane.Should().Be(1);
        data.HitLocation.Z.Should().BeApproximately(Player.Sector.Ceiling.Z, 1e-6);
        data.Distance.Should().BeApproximately(Player.Sector.Ceiling.Z - start.Z, 1e-6);

        // The fixture ships the F_SKY1 flat, so this ceiling really is a sky surface.
        World.ArchiveCollection.TextureManager.IsSkyTexture(data.TextureHandle).Should().BeTrue(
            "the fixture archive must define F_SKY1 for the no-sky rule to be meaningful");

        bool noSkyHit = World.TraceLine(Player, Player.AngleRadians, 512, Math.PI / 2, LineTraceOptions.NoSky,
            PlaneOffsetZ, 0, 0, data);

        noSkyHit.Should().BeFalse("the reference's TRF_NOSKY turns a sky surface into a miss");
        data.HitType.Should().Be(LineTraceHitType.None);
    }

    [Fact(DisplayName = "A trace too short to reach anything is a miss")]
    public void ReportsMiss()
    {
        Vec3D start = Start(StartOffsetZ);
        var data = new LineTraceData();

        bool hit = World.TraceLine(Player, Player.AngleRadians, 4, 0, LineTraceOptions.None, StartOffsetZ, 0, 0, data);

        hit.Should().BeFalse();
        data.HitType.Should().Be(LineTraceHitType.None);
        data.Distance.Should().BeApproximately(4, 1e-6);
        data.HitLocation.Should().Be(start + (new Vec3D(Math.Cos(Player.AngleRadians), Math.Sin(Player.AngleRadians), 0) * 4));
    }

    [Fact(DisplayName = "A trace reports the actor in its path, and passes it when asked to")]
    public void ReportsActor()
    {
        Vec2D direction = Vec2D.UnitCircle(Player.AngleRadians);
        Entity target = GameActions.CreateEntity(World, "DoomImp",
            new Vec3D(Player.Position.X + (direction.X * 64), Player.Position.Y + (direction.Y * 64), Player.Position.Z));

        var data = new LineTraceData();
        bool hit = World.TraceLine(Player, Player.AngleRadians, 96, 0, LineTraceOptions.None, StartOffsetZ, 0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Actor);
        data.HitActor.Should().Be(target);
        data.HitSector.Should().Be(Player.Sector);
        data.HitLine.Should().BeNull("only a wall hit names a line");
        data.Distance.Should().BeInRange(40, 48, "an imp is 20 units across, so its near face is about 44 away");

        // The same ray, skipping actors, reaches the wall behind it.
        bool swept = World.TraceLine(Player, Player.AngleRadians, 1024, 0, LineTraceOptions.ThroughActors,
            StartOffsetZ, 0, 0, data);

        swept.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Wall, "a passed actor is not a hit");
        data.HitActor.Should().BeNull();
        data.Distance.Should().BeApproximately(128, 0.5);
    }

    [Fact(DisplayName = "A pitched trace that passes over the wall reports the plane it met")]
    public void ReportsPlaneAtWall()
    {
        Vec3D start = Start(StartOffsetZ);

        // 45 degrees up from z = 32: the ray is above the 128 high ceiling by the time it
        // reaches the wall 128 units away, so the ceiling is what it meets, at the height the
        // plane really is rather than the engine's puff offset below it.
        var data = new LineTraceData();
        bool hit = World.TraceLine(Player, Player.AngleRadians, 300, Math.PI / 4, LineTraceOptions.None,
            StartOffsetZ, 0, 0, data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Ceiling);
        data.HitSector.Should().Be(Player.Sector);
        data.HitLocation.Z.Should().BeApproximately(Player.Sector.Ceiling.Z, 1e-6);
        data.Distance.Should().BeApproximately(data.HitLocation.Distance(start), 1e-6);

        // The plane is 96 units above the start, so a 45 degree ray reaches it 96 units out.
        data.HitLocation.X.Should().BeApproximately(start.X + 96, 0.5);
    }

    [Fact(DisplayName = "ThroughSpecies passes actors of the shooter's own class")]
    public void PassesThroughSpecies()
    {
        Entity shooter = GameActions.CreateEntity(World, "DoomImp", new Vec3D(-320, -320, 0));
        Entity other = GameActions.CreateEntity(World, "DoomImp", new Vec3D(-280, -320, 0));

        var data = new LineTraceData();
        World.TraceLine(shooter, 0, 1024, 0, LineTraceOptions.None, StartOffsetZ, 0, 0, data).Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Actor);
        data.HitActor.Should().Be(other);

        // The same ray, passing actors of the shooter's own definition: the wall behind wins.
        World.TraceLine(shooter, 0, 1024, 0, LineTraceOptions.ThroughSpecies, StartOffsetZ, 0, 0, data)
            .Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Wall);
        data.HitActor.Should().BeNull();
    }

    [Fact(DisplayName = "AllActors makes the trace see an actor a bullet would ignore")]
    public void TracesAgainstAllActors()
    {
        Entity target = GameActions.CreateEntity(World, "DoomImp", new Vec3D(-280, -320, 0));
        target.Flags.SetShootable(false);

        Vec3D start = new(-320, -320, StartOffsetZ);
        var data = new LineTraceData();

        // A hit scan only collects shootable actors, so this one is not there at all.
        World.TraceLine(target, 0, 40, 0, LineTraceOptions.None, StartOffsetZ, 0, 0, data).Should().BeFalse();
        data.HitType.Should().Be(LineTraceHitType.None);

        // Asking for every actor finds it.
        Entity shooter = GameActions.CreateEntity(World, "DoomImp", new Vec3D(-320, -320, 0));
        World.TraceLine(shooter, 0, 40, 0, LineTraceOptions.AllActors, StartOffsetZ, 0, 0, data).Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Actor);
        data.HitActor.Should().Be(target);
        data.HitLocation.Distance(start).Should().BeApproximately(data.Distance, 1e-6);
    }

    [Fact(DisplayName = "An absolute start position traces from where it says")]
    public void TracesFromAbsolutePosition()
    {
        var data = new LineTraceData();

        bool hit = World.TraceLine(Player, 0, 1024, 0, LineTraceOptions.AbsolutePosition, StartOffsetZ, -320, -320,
            data);

        hit.Should().BeTrue();
        data.HitType.Should().Be(LineTraceHitType.Wall);
        data.HitLocation.X.Should().BeApproximately(0, 0.01, "the box's east wall is at x = 0");
        data.Distance.Should().BeApproximately(320, 0.01);
        data.HitLine.Should().Be(GameActions.GetLine(World, 3));
    }
}
