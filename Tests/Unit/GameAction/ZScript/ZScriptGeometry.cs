using System;
using System.Linq;
using System.Reflection;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Models;
using Cerulion.Resources;
using Cerulion.Resources.IWad;
using Cerulion.Util;
using Cerulion.World.Entities;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp.Runtime;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// The mutable half of the level and geometry surface, end to end. The fixture writes
/// sector 0, line 0 and side 0 on its first tick, so every assertion can compare the
/// script's own reading with the engine's state for the same object, and the save test
/// checks that the write is part of the saved map rather than a wrapper-local value.
/// </summary>
[Collection("GameActions")]
public class ZScriptGeometry
{
    private const string Resource = "Resources/zsgeom.zip";

    private const string Mod = "zsgeom.pk3";

    /// <summary>The fixture's field order, named so a fixture reorder fails here.</summary>
    private const int FieldLightBefore = 0;
    private const int FieldLightAfter = 1;
    private const int FieldFloorLight = 2;
    private const int FieldCeilingPlane = 3;
    private const int FieldFlatBefore = 4;
    private const int FieldFlatAfter = 5;
    private const int FieldOffsetX = 6;
    private const int FieldOffsetY = 7;
    private const int FieldScaleX = 8;
    private const int FieldFriction = 9;
    private const int FieldGravity = 10;
    private const int FieldLineSpecial = 11;
    private const int FieldLineArg = 12;
    private const int FieldLineHealth = 13;
    private const int FieldSideTex = 14;
    private const int FieldPrimed = 15;
    private const int FieldFlatRejected = 16;

    /// <summary>The values the fixture writes, so the test does not repeat magic numbers.</summary>
    private const int WrittenLight = 200;
    private const int WrittenCeilingLight = 64;
    private const string WrittenFlat = "SLIME01";

    /// <summary>A wall texture name the mapset has no flat for, so the flat write is refused.</summary>
    private const string RefusedFlatAsFlat = "BROWNGRN";
    private const string WrittenWallTexture = "SW1COMP";
    private const double WrittenOffsetX = 16.0;
    private const double WrittenOffsetY = 4.0;
    private const double WrittenScaleX = 2.0;

    /// <summary>
    /// The rotation the fixture writes, in degrees, as the reference's <c>SetAngle</c>
    /// takes it. The engine keeps radians, so that is what the assertions compare against.
    /// </summary>
    private const double WrittenAngleDegrees = 90.0;

    private static readonly double WrittenAngleRadians = WrittenAngleDegrees * Math.PI / 180.0;
    private const double WrittenFriction = 0.5;
    private const double WrittenGravity = 0.5;
    private const int WrittenSpecial = 112;
    private const int WrittenArg = 96;
    private const int WrittenHealth = 50;

    private static SinglePlayerWorld LoadWorld(string testKey, WorldModel? worldModel = null) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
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

    private static double DoubleField(ZBehavior behavior, int index) =>
        (double)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static string StringField(ZBehavior behavior, int index) =>
        (string)FieldInfoOf(behavior, index).GetValue(behavior)!;

    private static bool BoolField(ZBehavior behavior, int index) =>
        (bool)FieldInfoOf(behavior, index).GetValue(behavior)!;

    [Fact(DisplayName = "A script writes a sector's light, friction and gravity")]
    public void WritesSectorFields()
    {
        var world = LoadWorld(nameof(WritesSectorFields));
        GameActions.TickWorld(world, 2);

        Sector sector = world.Sectors[0];
        ZBehavior probe = Probe(world);

        Field(probe, FieldLightBefore).Should().Be(128, "the fixture map's only used sector is half lit");
        Field(probe, FieldLightAfter).Should().Be(WrittenLight);
        sector.LightLevel.Should().Be(WrittenLight, "the script's field write reaches the engine sector");
        sector.Floor.LightLevel.Should().Be(WrittenLight, "a sector light write reaches the floor plane");
        sector.Ceiling.LightLevel.Should().Be(WrittenCeilingLight, "the later plane write is the one that stays");

        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Light);

        DoubleField(probe, FieldFriction).Should().Be(WrittenFriction);
        sector.Friction.Should().Be(WrittenFriction);
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Friction);

        DoubleField(probe, FieldGravity).Should().Be(WrittenGravity);
        sector.Gravity.Should().Be(WrittenGravity);
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Gravity);
    }

    [Fact(DisplayName = "A plane's own light is written separately from the sector's")]
    public void WritesPlaneLight()
    {
        var world = LoadWorld(nameof(WritesPlaneLight));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        Sector sector = world.Sectors[0];

        Field(probe, FieldCeilingPlane).Should().Be(WrittenCeilingLight);
        Field(probe, FieldFloorLight).Should().Be(WrittenLight, "the floor kept the sector value");
        sector.Ceiling.LightLevel.Should().Be(WrittenCeilingLight);
        sector.Floor.LightLevel.Should().Be(WrittenLight);
    }

    [Fact(DisplayName = "A flat is written by name and read back through the same name")]
    public void WritesFloorFlat()
    {
        var world = LoadWorld(nameof(WritesFloorFlat));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        Sector sector = world.Sectors[0];

        StringField(probe, FieldFlatBefore).Should().Be("RROCK19", "the fixture map's first floor");
        StringField(probe, FieldFlatAfter).Should().Be(WrittenFlat);

        int expected = world.TextureManager.GetTexture(WrittenFlat, ResourceNamespace.Flats).Index;
        sector.Floor.TextureHandle.Should().Be(expected, "the name resolved to the flat the engine draws");
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.FloorTexture);

        // The fixture then writes a name that exists as a wall texture but not as a flat.
        // It has to be refused rather than clearing the floor, so the flat it already set
        // is still the one there.
        world.TextureManager.GetTexture(RefusedFlatAsFlat, ResourceNamespace.Flats).Index
            .Should().Be(Constants.NoTextureIndex, "the refused name has no flat, which is why the write is refused");
        StringField(probe, FieldFlatRejected).Should().Be(WrittenFlat);
        sector.Floor.TextureHandle.Should().Be(expected);
    }

    [Fact(DisplayName = "Plane offsets, scale and angle reach the renderer's transform")]
    public void WritesPlaneTransforms()
    {
        var world = LoadWorld(nameof(WritesPlaneTransforms));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        Sector sector = world.Sectors[0];

        DoubleField(probe, FieldOffsetX).Should().Be(WrittenOffsetX);
        DoubleField(probe, FieldOffsetY).Should().Be(WrittenOffsetY);
        sector.Floor.RenderOffsets.Offset.X.Should().Be(WrittenOffsetX);
        sector.Floor.RenderOffsets.Offset.Y.Should().Be(WrittenOffsetY);
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Offset);

        // A scale is stored per axis and zero means "unscaled", which is what the
        // renderer and the save both read.
        DoubleField(probe, FieldScaleX).Should().Be(WrittenScaleX);
        sector.Ceiling.RenderOffsets.Scale.X.Should().Be(WrittenScaleX);
        sector.Ceiling.RenderOffsets.Scale.Y.Should().Be(0.0, "the vertical scale was never set");
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Scale);

        // The script writes degrees; the engine stores the radian equivalent, which is
        // what the renderer rotates the flat texture coordinates by.
        sector.Ceiling.RenderOffsets.Rotate.Should().BeApproximately(WrittenAngleRadians, 1e-9);
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Rotate);
    }

    [Fact(DisplayName = "A sector's fog colour and density are written together")]
    public void WritesSectorFog()
    {
        var world = LoadWorld(nameof(WritesSectorFog));
        GameActions.TickWorld(world, 2);

        Sector sector = world.Sectors[0];

        sector.FogColor.R.Should().Be(255, "the fixture fades to red");
        sector.FogColor.G.Should().Be(0);
        sector.FogColor.B.Should().Be(0);
        sector.FogColor.A.Should().Be(0, "the engine stores a fog colour without alpha");
        sector.FogDensity.Should().Be(64);
        sector.DataChanges.Should().HaveFlag(SectorDataTypes.Fog);
    }

    [Fact(DisplayName = "A line's special, argument and health are written")]
    public void WritesLineState()
    {
        var world = LoadWorld(nameof(WritesLineState));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        Line line = world.Lines[0];

        Field(probe, FieldLineSpecial).Should().Be(WrittenSpecial);
        line.Special.LineSpecialType.Should().Be((ZDoomLineSpecialType)WrittenSpecial);
        line.DataChanges.Should().HaveFlag(LineDataTypes.Special);

        Field(probe, FieldLineArg).Should().Be(WrittenArg);
        line.Args.Arg1.Should().Be(WrittenArg);
        line.DataChanges.Should().HaveFlag(LineDataTypes.Args);

        Field(probe, FieldLineHealth).Should().Be(WrittenHealth);
        line.ObjectHealth.Health.Should().Be(WrittenHealth);
        line.DataChanges.Should().HaveFlag(LineDataTypes.Health);

        // ObjectHealth.Default is one instance shared by every line, so arming line 0
        // must not have changed the health of any other line.
        line.ObjectHealth.Should().NotBeSameAs(ObjectHealth.Default);
        world.Lines[1].ObjectHealth.Should().BeSameAs(ObjectHealth.Default);
    }

    [Fact(DisplayName = "A side's wall texture is written by tier")]
    public void WritesSideTexture()
    {
        var world = LoadWorld(nameof(WritesSideTexture));
        GameActions.TickWorld(world, 2);

        ZBehavior probe = Probe(world);
        var wall = world.Sides[0].Middle;

        StringField(probe, FieldSideTex).Should().Be(WrittenWallTexture);

        int expected = world.TextureManager.GetTexture(WrittenWallTexture, ResourceNamespace.Textures).Index;
        wall.TextureHandle.Should().Be(expected);
        world.Sides[0].DataChanges.Should().HaveFlag(SideDataTypes.MiddleTexture);
    }

    [Fact(DisplayName = "Every geometry write survives a save and load")]
    public void WritesSurviveSaveLoad()
    {
        var world = LoadWorld(nameof(WritesSurviveSaveLoad));
        GameActions.TickWorld(world, 2);

        world.Sectors[0].LightLevel.Should().Be(WrittenLight);
        world.Lines[0].ObjectHealth.Health.Should().Be(WrittenHealth);

        WorldModel model = world.ToWorldModel();
        var reloaded = LoadWorld(nameof(WritesSurviveSaveLoad) + "Reloaded", model);

        Sector sector = reloaded.Sectors[0];
        sector.LightLevel.Should().Be(WrittenLight);
        sector.Floor.LightLevel.Should().Be(WrittenLight);
        sector.Ceiling.LightLevel.Should().Be(WrittenCeilingLight, "the plane light is saved on its own");
        sector.Floor.TextureHandle.Should().Be(
            reloaded.TextureManager.GetTexture(WrittenFlat, ResourceNamespace.Flats).Index);
        sector.Floor.RenderOffsets.Offset.X.Should().Be(WrittenOffsetX);
        sector.Floor.RenderOffsets.Offset.Y.Should().Be(WrittenOffsetY);
        sector.Ceiling.RenderOffsets.Scale.X.Should().Be(WrittenScaleX);
        sector.Ceiling.RenderOffsets.Rotate.Should().BeApproximately(WrittenAngleRadians, 1e-9,
            "a ceiling rotation has to be saved as the ceiling's, not the floor's");
        sector.Friction.Should().Be(WrittenFriction);
        sector.Gravity.Should().Be(WrittenGravity);
        sector.FogColor.R.Should().Be(255);
        sector.FogDensity.Should().Be(64);

        Line line = reloaded.Lines[0];
        line.Special.LineSpecialType.Should().Be((ZDoomLineSpecialType)WrittenSpecial);
        line.Args.Arg1.Should().Be(WrittenArg);
        line.ObjectHealth.Health.Should().Be(WrittenHealth);

        reloaded.Sides[0].Middle.TextureHandle.Should().Be(
            reloaded.TextureManager.GetTexture(WrittenWallTexture, ResourceNamespace.Textures).Index);

        // The restored line owns its health rather than sharing the default instance,
        // which a later map reset would otherwise leave pointing at the wrong value.
        line.ObjectHealth.Should().NotBeSameAs(ObjectHealth.Default);

        // The fixture writes once and records it in its own field, and that field is part
        // of the saved script state, so the values above are the saved world's rather than
        // a second run of the fixture over a freshly loaded map.
        BoolField(Probe(reloaded), FieldPrimed).Should().BeTrue();
    }
}
