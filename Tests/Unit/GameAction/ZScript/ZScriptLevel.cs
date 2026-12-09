using System;
using System.Linq;
using System.Reflection;
using Cerulion.Models;
using Cerulion.Resources.IWad;
using Cerulion.World.Entities;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Runtime.Map;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// The level and geometry reads, end to end. The fixture replaces the player class, so
/// it runs on the map's own player entity, and it records every value into a script field
/// the test compares against the engine's state.
/// </summary>
[Collection("GameActions")]
public class ZScriptLevel
{
    private const string Resource = "Resources/zslevel.zip";

    private const string Mod = "zslevel.pk3";

    private const string ProbeTitle = "Level Probe";

    /// <summary>
    /// The fixture's field order, named so a fixture reorder fails here instead of
    /// silently retargeting an assertion.
    /// </summary>
    private const int FieldSectorCount = 0;
    private const int FieldLineCount = 1;
    private const int FieldSideCount = 2;
    private const int FieldProbeSector = 3;
    private const int FieldProbeLight = 4;
    private const int FieldLitSectors = 5;
    private const int FieldPixelStretch = 6;
    private const int FieldLevelNum = 7;
    private const int FieldTagCount = 8;
    private const int FieldProbeLines = 9;
    private const int FieldCenterFloor = 10;
    private const int FieldSideLight = 11;
    private const int FieldFirstLineDeltaX = 12;
    private const int FieldTimeAtThree = 13;
    private const int FieldTitle = 14;
    private const int FieldLineAlpha = 15;
    private const int FieldMark = 17;
    private const int FieldInLevel = 18;
    private const int FieldAboveCeiling = 19;
    private const int FieldFarOutside = 20;
    private const int FieldOnEdge = 21;
    private const int FieldUnset = 22;
    private const int FieldMarkLine = 23;
    private const int FieldMarkSide = 24;

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

    /// <summary>
    /// The player class's behavior. The engine keeps the field internal to <see cref="Entity"/>,
    /// so the test reaches it the way the engine does rather than widening the engine's
    /// public surface for a test.
    /// </summary>
    private static ZBehavior Probe(SinglePlayerWorld world)
    {
        FieldInfo? field = typeof(Entity).GetField("ScriptBehavior",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull("the entity keeps its script behavior in this field");
        ZBehavior? behavior = (ZBehavior?)field!.GetValue(world.Player);
        behavior.Should().NotBeNull("the player class is a script class");
        return behavior!;
    }

    private static FieldInfo FieldInfoOf(ZBehavior behavior, int index)
    {
        string slot = behavior.GetType().Name.Replace("ZsClass", string.Empty, StringComparison.Ordinal);
        FieldInfo? field = behavior.GetType().GetField($"F{slot}_{index}",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        field.Should().NotBeNull($"the fixture declares field {index}");
        return field!;
    }

    private static int Field(ZBehavior behavior, int index) => (int)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static double DoubleField(ZBehavior behavior, int index) =>
        (double)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static string StringField(ZBehavior behavior, int index) =>
        (string)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static ZSector HandleField(ZBehavior behavior, int index) =>
        (ZSector)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static ZLine LineField(ZBehavior behavior, int index) =>
        (ZLine)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static ZSide SideField(ZBehavior behavior, int index) =>
        (ZSide)FieldInfoOf(behavior, index).GetValue(behavior)!;

    [Fact(DisplayName = "A script reads the level's scalars and its three geometry arrays")]
    public void ReadsLevelAndArrays()
    {
        var world = LoadWorld(nameof(ReadsLevelAndArrays));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);

        Field(probe, FieldSectorCount).Should().Be(world.Sectors.Count, "Level.Sectors is the world's sector list");
        Field(probe, FieldLineCount).Should().Be(world.Lines.Count);
        Field(probe, FieldSideCount).Should().Be(world.Sides.Count);
        Field(probe, FieldPixelStretch).Should().Be(12, "Level.pixelstretch is the reference's 1.2 float");
        Field(probe, FieldLevelNum).Should().Be(world.MapInfo.LevelNumber);
        Field(probe, FieldLitSectors).Should().Be(world.Sectors.Count(sector => sector.LightLevel > 0));
    }

    [Fact(DisplayName = "A sector handle finds the player's sector and reads its members")]
    public void ReadsSectorHandle()
    {
        var world = LoadWorld(nameof(ReadsSectorHandle));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        int sectorId = world.Player.Sector.Id;
        var sector = world.Sectors[sectorId];

        Field(probe, FieldProbeSector).Should().Be(sectorId, "PointInSector finds the sector the body stands in");
        Field(probe, FieldProbeLight).Should().Be(sector.LightLevel);
        Field(probe, FieldProbeLines).Should().Be(sector.Lines.Length);
        Field(probe, FieldCenterFloor).Should().Be((int)sector.Floor.Z);

        int tags = (sector.Tag != 0 ? 1 : 0) + sector.MoreTags.Length;
        Field(probe, FieldTagCount).Should().Be(tags);

        // The first side of the map, read through Level.Sides and the line's front sector.
        Field(probe, FieldSideLight).Should().Be(world.Sides[0].LightLevel);
        Field(probe, FieldFirstLineDeltaX).Should().Be((int)world.Lines[0].Segment.Delta.X);
        DoubleField(probe, FieldLineAlpha).Should().BeApproximately(world.Lines[0].Alpha, 1e-6);
    }

    [Fact(DisplayName = "Level.LevelName is the MAPINFO title, not the lump name")]
    public void ReadsLevelName()
    {
        var world = LoadWorld(nameof(ReadsLevelName));
        GameActions.TickWorld(world, 1);

        world.MapInfo.NiceName.Should().Be(ProbeTitle);
        StringField(Probe(world), FieldTitle).Should().Be(ProbeTitle);
        world.MapName.Should().Be("MAP01", "the lump name stays available as Level.mapname");
    }

    [Fact(DisplayName = "Level.time reports the level clock")]
    public void ReadsLevelTime()
    {
        var world = LoadWorld(nameof(ReadsLevelTime));

        // The fixture records Level.time on the tic it reads 3. The player ticks before
        // the world increments its clock, so four tics reach that reading.
        GameActions.TickWorld(world, 4);

        Field(Probe(world), FieldTimeAtThree).Should().Be(3);
    }

    [Fact(DisplayName = "IsPointInLevel tells the inside of the map from the void")]
    public void ReadsPointInLevel()
    {
        var world = LoadWorld(nameof(ReadsPointInLevel));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);

        // The fixture probes four points: the sector's centre, the same centre above the
        // ceiling, a point far past the box's one sided lines, and a point exactly on one
        // of those lines.
        Field(probe, FieldInLevel).Should().Be(1, "the sector's centre is inside");
        Field(probe, FieldAboveCeiling).Should().Be(1, "the ceiling rejects a point above it");
        Field(probe, FieldFarOutside).Should().Be(1, "a point behind a one sided line is in the void");
        Field(probe, FieldOnEdge).Should().Be(1, "a point exactly on a one sided line is the front side");
    }

    [Fact(DisplayName = "A sector, line and side handle all survive a save and load")]
    public void HandleSurvivesSaveLoad()
    {
        var world = LoadWorld(nameof(HandleSurvivesSaveLoad));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        ZSector before = HandleField(probe, FieldMark);
        before.IsValid.Should().BeTrue("the fixture stored the sector it stands in");
        int index = before.Index();
        int light = before.LightLevel;

        ZLine line = LineField(probe, FieldMarkLine);
        line.IsValid.Should().BeTrue("the fixture stored a line of that sector");
        int lineIndex = line.Index();

        ZSide side = SideField(probe, FieldMarkSide);
        side.IsValid.Should().BeTrue("the fixture stored the map's first side");
        int sideIndex = side.Index();

        // The fixture also declares a handle it never assigns, so this save exercises the
        // null field path: a null handle has to travel as the invalid handle.
        HandleField(probe, FieldUnset).Should().BeNull();

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(HandleSurvivesSaveLoad) + "Reloaded", model);

        ZBehavior after = Probe(reloaded);
        ZSector restored = HandleField(after, FieldMark);
        restored.IsValid.Should().BeTrue("the index is restored with the map");
        restored.Index().Should().Be(index);
        restored.LightLevel.Should().Be(reloaded.Sectors[index].LightLevel);
        restored.LightLevel.Should().Be(light);

        ZLine restoredLine = LineField(after, FieldMarkLine);
        restoredLine.IsValid.Should().BeTrue();
        restoredLine.Index().Should().Be(lineIndex);

        ZSide restoredSide = SideField(after, FieldMarkSide);
        restoredSide.IsValid.Should().BeTrue();
        restoredSide.Index().Should().Be(sideIndex);

        // A null handle reads back as an invalid one, not as sector 0.
        ZSector unset = HandleField(after, FieldUnset);
        unset.IsValid.Should().BeFalse("a null handle was saved as the invalid index");
        unset.Index().Should().Be(-1);
    }

    [Fact(DisplayName = "A handle from another world is inert instead of dangling")]
    public void StaleHandleIsInert()
    {
        var world = LoadWorld(nameof(StaleHandleIsInert));
        GameActions.TickWorld(world, 2);

        ZSector stale = HandleField(Probe(world), FieldMark);
        stale.IsValid.Should().BeTrue();

        // A second world has its own id, so the handle keeps its index but points at
        // nothing. It must report that rather than read a sector of the new map.
        var other = LoadWorld(nameof(StaleHandleIsInert) + "Other");
        GameActions.TickWorld(other, 1);

        stale.IsValid.Should().BeFalse();
        stale.Index().Should().Be(-1);
        stale.LightLevel.Should().Be(0, "an invalid handle reads defaults rather than throwing");
        stale.CenterFloor().Should().Be(0.0);
        stale.Lines.Size().Should().Be(0);

        // A write is inert too, and an element write into a geometry view is inert rather
        // than a fault, so a script that forgets to check the handle does not go inert.
        ZLine staleLine = LineField(Probe(world), FieldMarkLine);
        staleLine.IsValid.Should().BeFalse();
        stale.LightLevel = 64;
        staleLine.Special = 1;
        staleLine.SetHealth(50);
        staleLine.Args[0] = 5;
        staleLine.Args.Size().Should().Be(5, "a stale argument view keeps its length");
        staleLine.Args[0].Should().Be(0);
    }
}
