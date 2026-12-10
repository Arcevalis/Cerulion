using System;
using System.Reflection;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.IWad;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// The script's ray cast, end to end: <c>Actor.LineTrace</c> with an <c>out FLineTraceData</c>,
/// against the box map.
/// </summary>
/// <remarks>
/// The fixture casts the rays on its first tick and records what each one reported, and the
/// test compares those fields with the engine's own trace and with the map's geometry. The
/// box's ceiling flat is F_SKY1 and the fixture archive ships that flat, so the ceiling is a
/// real sky surface and the no-sky flag can be checked.
/// </remarks>
[Collection("GameActions")]
public class ZScriptTrace
{
    private const string Resource = "Resources/zstrace.zip";

    private const string Mod = "zstrace.pk3";

    private const string MapWad = "zstrace.WAD";

    /// <summary>The fixture's field order, named so a fixture reorder fails here.</summary>
    private const int FieldWallType = 0;
    private const int FieldWallLine = 1;
    private const int FieldWallSide = 2;
    private const int FieldWallPart = 3;
    private const int FieldWallTexture = 4;
    private const int FieldWallSector = 5;
    private const int FieldWallDistance = 6;
    private const int FieldWallX = 7;
    private const int FieldWallDirX = 8;
    private const int FieldFloorType = 9;
    private const int FieldFloorPlane = 10;
    private const int FieldFloorZ = 11;
    private const int FieldFloorDistance = 12;
    private const int FieldFloorTexture = 13;
    private const int FieldCeilingType = 14;
    private const int FieldCeilingPlane = 15;
    private const int FieldCeilingZ = 16;
    private const int FieldMissType = 17;
    private const int FieldMissDistance = 18;
    private const int FieldActorType = 19;
    private const int FieldActorIsTarget = 20;
    private const int FieldSweptType = 21;
    private const int FieldAbsoluteType = 22;
    private const int FieldAbsoluteDistance = 23;
    private const int FieldSkyType = 24;
    private const int FieldSkyTexture = 25;
    private const int FieldNoSkyType = 26;
    private const int FieldReusedType = 27;
    private const int FieldNullDataHit = 28;

    /// <summary>The reference's <c>ETraceResult</c>, which the fixture compares against.</summary>
    private const int HitNone = 0;
    private const int HitFloor = 1;
    private const int HitCeiling = 2;
    private const int HitWall = 3;
    private const int HitActor = 4;

    private const double StartOffsetZ = 32;
    private const double PlaneOffsetZ = 64;

    private static SinglePlayerWorld LoadWorld(string testKey) =>
        WorldAllocator.LoadMap(Resource, MapWad, "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod]);

    private static ZBehavior Probe(SinglePlayerWorld world)
    {
        FieldInfo? field = typeof(Entity).GetField("ScriptBehavior",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull("the entity keeps its script behavior in this field");
        ZBehavior? behavior = (ZBehavior?)field!.GetValue(world.Player);
        behavior.Should().NotBeNull("the player class is a script class");
        return behavior!;
    }

    private static FieldInfo FieldOf(ZBehavior behavior, int index)
    {
        string slot = behavior.GetType().Name.Replace("ZsClass", string.Empty, StringComparison.Ordinal);
        FieldInfo? field = behavior.GetType().GetField($"F{slot}_{index}",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull($"the fixture's field {index} should exist on the generated class");
        return field!;
    }

    private static int Int(ZBehavior behavior, int index) => (int)FieldOf(behavior, index).GetValue(behavior)!;

    private static double Double(ZBehavior behavior, int index) => (double)FieldOf(behavior, index).GetValue(behavior)!;

    private static string Text(ZBehavior behavior, int index) =>
        (string)FieldOf(behavior, index).GetValue(behavior)!;

    [Fact(DisplayName = "A script trace reports the wall, the floor and the ceiling it meets")]
    public void ReportsSurfaces()
    {
        SinglePlayerWorld world = LoadWorld(GetType().Name);
        GameActions.TickWorld(world, 1);
        ZBehavior probe = Probe(world);

        // The wall to the east, which the map puts at x = -640.
        Int(probe, FieldWallType).Should().Be(HitWall);
        Int(probe, FieldWallLine).Should().Be(0, "the box's west wall is line 0");
        Int(probe, FieldWallSide).Should().Be(0, "a one-sided line reports its front side");
        Int(probe, FieldWallPart).Should().Be(1, "a one-sided wall is met at its middle texture");
        Text(probe, FieldWallTexture).Should().Be("BROWNGRN");
        Int(probe, FieldWallSector).Should().Be(world.Player.Sector.Id);
        Double(probe, FieldWallDistance).Should().BeApproximately(128, 0.5);
        Double(probe, FieldWallX).Should().BeApproximately(-640, 0.01);
        Double(probe, FieldWallDirX).Should().BeApproximately(Math.Cos(world.Player.AngleRadians), 1e-9);

        // Straight down and straight up from the same start point.
        Int(probe, FieldFloorType).Should().Be(HitFloor);
        Int(probe, FieldFloorPlane).Should().Be(0);
        Double(probe, FieldFloorZ).Should().BeApproximately(world.Player.Sector.Floor.Z, 1e-6);
        Double(probe, FieldFloorDistance).Should().BeApproximately(PlaneOffsetZ, 1e-6);
        Text(probe, FieldFloorTexture).Should().Be("RROCK19");

        Int(probe, FieldCeilingType).Should().Be(HitCeiling);
        Int(probe, FieldCeilingPlane).Should().Be(1);
        Double(probe, FieldCeilingZ).Should().BeApproximately(world.Player.Sector.Ceiling.Z, 1e-6);

        // The script's answers have to agree with the engine's own trace of the same rays.
        var expected = new LineTraceData();
        world.TraceLine(world.Player, world.Player.AngleRadians, 1024, 0, LineTraceOptions.ThroughActors,
            StartOffsetZ, 0, 0, expected);
        expected.HitType.Should().Be(LineTraceHitType.Wall);
        expected.HitLine!.Id.Should().Be(Int(probe, FieldWallLine));
        expected.LineSide.Should().Be(Int(probe, FieldWallSide));
        expected.LinePart.Should().Be(Int(probe, FieldWallPart));
        expected.Distance.Should().BeApproximately(Double(probe, FieldWallDistance), 1e-6);
    }

    [Fact(DisplayName = "A script trace reports a miss, a sky surface and the no-sky flag")]
    public void ReportsMissAndSky()
    {
        SinglePlayerWorld world = LoadWorld(GetType().Name + "_sky");
        GameActions.TickWorld(world, 1);
        ZBehavior probe = Probe(world);

        Int(probe, FieldMissType).Should().Be(0, "four units reaches nothing");
        Double(probe, FieldMissDistance).Should().BeApproximately(4, 1e-6);

        // The ceiling is F_SKY1, and the fixture ships that flat, so it is a sky surface.
        Int(probe, FieldSkyType).Should().Be(1);
        Text(probe, FieldSkyTexture).Should().Be("F_SKY1");
        Int(probe, FieldNoSkyType).Should().Be(0, "TRF_NOSKY turns the sky into a miss");

        // One result reused for two traces reports the second one, not the first.
        Int(probe, FieldReusedType).Should().Be(HitFloor);

        // The result argument is optional.
        Int(probe, FieldNullDataHit).Should().Be(1);
    }

    [Fact(DisplayName = "A script trace reports an actor and passes it when asked to")]
    public void ReportsActor()
    {
        SinglePlayerWorld world = LoadWorld(GetType().Name + "_actor");
        Vec2D direction = Vec2D.UnitCircle(world.Player.AngleRadians);
        Entity target = GameActions.CreateEntity(world, "DoomImp",
            new Vec3D(world.Player.Position.X + (direction.X * 64), world.Player.Position.Y + (direction.Y * 64),
                world.Player.Position.Z));
        world.Player.SetTarget(target);

        GameActions.TickWorld(world, 1);
        ZBehavior probe = Probe(world);

        Int(probe, FieldActorType).Should().Be(HitActor);
        Int(probe, FieldActorIsTarget).Should().Be(1, "the script compares the hit with its own target");

        // The same ray with TRF_THRUACTORS reports the wall behind the actor.
        Int(probe, FieldSweptType).Should().Be(HitWall);
    }

    [Fact(DisplayName = "A script trace starts at an absolute position")]
    public void TracesFromAbsolutePosition()
    {
        SinglePlayerWorld world = LoadWorld(GetType().Name + "_absolute");
        GameActions.TickWorld(world, 1);
        ZBehavior probe = Probe(world);

        Int(probe, FieldAbsoluteType).Should().Be(HitWall);
        Double(probe, FieldAbsoluteDistance).Should().BeApproximately(320, 0.01,
            "the middle of the box is 320 units from its east wall");

        var expected = new LineTraceData();
        world.TraceLine(world.Player, 0, 1024, 0, LineTraceOptions.AbsolutePosition, StartOffsetZ, -320, -320,
            expected);
        expected.Distance.Should().BeApproximately(Double(probe, FieldAbsoluteDistance), 1e-6);
        expected.HitLine.Should().Be(GameActions.GetLine(world, 3));
    }
}
