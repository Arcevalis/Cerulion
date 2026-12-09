using System;
using System.Reflection;
using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Models;
using Cerulion.Resources.IWad;
using Cerulion.World.Entities;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Runtime.Map;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// One-step plane movers and line activation, end to end. The fixture moves sector 0's floor
/// and ceiling and uses the fixture map's switch line on its first tick, and records what each
/// call returned and what the plane read afterwards, so the test can compare the script's
/// answers with the engine's own state.
/// </summary>
[Collection("GameActions")]
public class ZScriptMove
{
    private const string Resource = "Resources/zsmove.zip";

    private const string Mod = "zsmove.pk3";

    private const string MapWad = "zsmove.WAD";

    /// <summary>The fixture's field order, named so a fixture reorder fails here.</summary>
    private const int FieldLightBefore = 0;
    private const int FieldFloorResult = 1;
    private const int FieldFloorAfter = 2;
    private const int FieldFloorPartial = 3;
    private const int FieldFloorPartialZ = 4;
    private const int FieldCeilResult = 5;
    private const int FieldCeilAfter = 6;
    private const int FieldCeilPartial = 7;
    private const int FieldCeilPartialZ = 8;
    private const int FieldInstantResult = 9;
    private const int FieldInstantZ = 10;
    private const int FieldUsed = 11;
    private const int FieldUsedAgain = 12;
    private const int FieldUsedUse = 13;
    private const int FieldUsedNone = 14;
    private const int FieldLightAfter = 15;
    private const int FieldPrimed = 16;
    private const int FieldMe = 17;

    /// <summary>The reference's <c>EMoveResult</c>, which the fixture compares against.</summary>
    private const int MoveOk = 0;
    private const int MoveCrushed = 1;
    private const int MovePastDest = 2;

    /// <summary>The reference's <c>SPAC_Cross</c>, which is the activation this map's line declares.</summary>
    private const int SpacCross = 1;

    private const int StartLight = 128;
    private const int SwitchedLight = 255;

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, MapWad, "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod], worldModel: worldModel);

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

    private static bool BoolField(ZBehavior behavior, int index) =>
        (bool)FieldInfoOf(behavior, index).GetValue(behavior)!;

    [Fact(DisplayName = "A floor step lands on the destination or takes one step toward it")]
    public void MovesFloor()
    {
        var world = LoadWorld(nameof(MovesFloor));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);

        Field(probe, FieldFloorResult).Should().Be(MovePastDest,
            "a step that reaches the destination reports pastdest, as the reference does");
        Field(probe, FieldFloorAfter).Should().Be(-8, "eight units down from the map's floor");

        Field(probe, FieldFloorPartial).Should().Be(MoveOk, "a destination far below is still travelling");
        Field(probe, FieldFloorPartialZ).Should().Be(-12, "four more units down");

        // The last step in the fixture is the instant one, which moves a single unit.
        world.Sectors[0].Floor.Z.Should().Be(-13);
        world.Sectors[0].DataChanges.Should().HaveFlag(SectorDataTypes.FloorZ,
            "the moved height is part of the save");
    }

    [Fact(DisplayName = "A ceiling step lands on the destination or takes one step toward it")]
    public void MovesCeiling()
    {
        var world = LoadWorld(nameof(MovesCeiling));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);

        Field(probe, FieldCeilResult).Should().Be(MovePastDest);
        Field(probe, FieldCeilAfter).Should().Be(136, "eight units up from the map's ceiling");

        Field(probe, FieldCeilPartial).Should().Be(MoveOk);
        Field(probe, FieldCeilPartialZ).Should().Be(140);

        world.Sectors[0].Ceiling.Z.Should().Be(140);
        world.Sectors[0].DataChanges.Should().HaveFlag(SectorDataTypes.CeilingZ);
    }

    [Fact(DisplayName = "The reference's instant flag does not turn a step into a jump")]
    public void InstantIsOneStep()
    {
        var world = LoadWorld(nameof(InstantIsOneStep));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);

        // The fixture asks for a destination 100 units away with instant set: the reference's
        // flag only decides how the entities the plane carries are interpolated, so the step is
        // the one unit it asked for and the move is not finished.
        Field(probe, FieldInstantResult).Should().Be(MoveOk);
        Field(probe, FieldInstantZ).Should().Be(-13);
    }

    [Fact(DisplayName = "A step an entity blocks before the destination reports crushed")]
    public void BlockedStepIsCrushed()
    {
        // No tick: this drives the plane itself, before the fixture runs.
        var world = LoadWorld(nameof(BlockedStepIsCrushed));
        var sector = new ZSector(0);

        // The ceiling is told to drop 100 units to a destination below the player, who stands on
        // the floor and is 56 units tall. The step cannot arrive and nothing is set to crush.
        int result = sector.MoveCeiling(100.0, sector.CeilingPlane.D - 100.0, -1, -1, false);

        result.Should().Be(MoveCrushed, "the reference reports a step that was stopped before the destination");
        sector.CenterCeiling().Should().BeGreaterThan(8.0, "the blocked plane did not reach the destination");
        world.Player.Health.Should().Be(100, "nothing was configured to crush");
    }

    [Fact(DisplayName = "A step that arrives while crushing reports pastdest")]
    public void CrushingArrivalIsPastDest()
    {
        var world = LoadWorld(nameof(CrushingArrivalIsPastDest));
        var sector = new ZSector(0);

        // The ceiling lands on the player and reaches its destination in one step, crushing it on
        // the way: the reference calls that the final step, not a crush.
        int result = sector.MoveCeiling(80.0, sector.CeilingPlane.D - 80.0, 10, -1, false);

        result.Should().Be(MovePastDest);
        sector.CenterCeiling().Should().Be(48.0);
        world.Player.Health.Should().BeLessThan(100, "a crushing arrival still damages what it crushed");
    }

    [Fact(DisplayName = "Activating a line fires its special and lights the sector")]
    public void ActivatesLine()
    {
        var world = LoadWorld(nameof(ActivatesLine));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        var line = world.Lines[0];

        // The fixture map's line 0 is Doom 13, a walk-over line that lights the sector to
        // maximum, so its activation lets a player cross it and it translates to
        // LightChangeToValue with a full brightness.
        line.Special.LineSpecialType.Should().Be(ZDoomLineSpecialType.LightChangeToValue);
        line.Flags.Activations.Should().HaveFlag(LineActivations.CrossLine);
        line.Flags.Activations.Should().NotHaveFlag(LineActivations.UseLine);
        line.Args.Arg1.Should().Be(SwitchedLight);

        Field(probe, FieldLightBefore).Should().Be(StartLight);
        Field(probe, FieldUsed).Should().Be(1, "the activation type matches the line's activation bits");
        Field(probe, FieldLightAfter).Should().Be(SwitchedLight);
        world.Sectors[0].LightLevel.Should().Be(SwitchedLight);
        line.Activated.Should().BeTrue("a fired line remembers it was activated");
    }

    [Fact(DisplayName = "A second activation, a type the line lacks and no type are refused")]
    public void RefusesActivation()
    {
        var world = LoadWorld(nameof(RefusesActivation));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);

        Field(probe, FieldUsedUse).Should().Be(0, "the line's activation does not include use");
        Field(probe, FieldUsedNone).Should().Be(0, "a mask with no activation family fires nothing");
        Field(probe, FieldUsed).Should().Be(1);
        Field(probe, FieldUsedAgain).Should().Be(0, "the line is not repeatable");
    }

    [Fact(DisplayName = "The side argument decides which side of the line the caller is on")]
    public void SideDecidesFrontAndBack()
    {
        // No tick: the test drives the line itself, so the fixture has not fired it yet.
        var world = LoadWorld(nameof(SideDecidesFrontAndBack));
        ZBehavior probe = Probe(world);

        ZEntityRef me = (ZEntityRef)FieldInfoOf(probe, FieldMe).GetValue(probe)!;
        var line = world.Lines[0];

        // A map can declare that a line is only usable from its front side, which is the case
        // the side argument decides.
        line.Flags.Activations |= LineActivations.FrontSideOnly;

        new ZLine(0).Activate(me, 1, SpacCross).Should().BeFalse("the caller is on the back side");
        world.Sectors[0].LightLevel.Should().Be(StartLight, "a refused activation changes nothing");

        new ZLine(0).Activate(me, 0, SpacCross).Should().BeTrue("the caller is on the front side");
        world.Sectors[0].LightLevel.Should().Be(SwitchedLight);
    }

    [Fact(DisplayName = "The moved planes and the used line survive a save and load")]
    public void MovesSurviveSaveLoad()
    {
        var world = LoadWorld(nameof(MovesSurviveSaveLoad));
        GameActions.TickWorld(world, 2);

        world.Sectors[0].Floor.Z.Should().Be(-13);
        world.Sectors[0].Ceiling.Z.Should().Be(140);
        world.Lines[0].Activated.Should().BeTrue();

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(MovesSurviveSaveLoad) + "Reloaded", model);

        reloaded.Sectors[0].Floor.Z.Should().Be(-13, "the moved floor is part of the save");
        reloaded.Sectors[0].Ceiling.Z.Should().Be(140);
        reloaded.Sectors[0].LightLevel.Should().Be(SwitchedLight);
        reloaded.Lines[0].Activated.Should().BeTrue("a used line stays used");

        // The fixture moves once and records it, and that field is part of the saved script
        // state, so these are the saved world's values rather than a second run of the fixture.
        BoolField(Probe(reloaded), FieldPrimed).Should().BeTrue();
    }
}
