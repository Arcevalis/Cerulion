using System.Collections.Generic;
using Cerulion.Resources.Definitions.ModelDef;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Model;

/// <summary>
/// The MODELDEF subset the model renderer understands.
/// </summary>
public class ModelDefTests
{
    private const string RadiusDebugDef = """
        Model RadiusDebug
        {
            Path "models/RadiusDebug"
            Model 0 "RadiusDebug.md3"
            Scale 0.01 0.01 0.01
            ZOffset 0.01
            AngleOffset 90
            FrameIndex 0000 A 0 0
        }
        """;

    [Fact(DisplayName = "MODELDEF parses the RadiusDebug block")]
    public void ParsesRadiusDebug()
    {
        ModelDefinitionCollection definitions = new();
        definitions.Parse(RadiusDebugDef, "modeldef.lmp");

        definitions.Count.Should().Be(1);
        definitions.TryGet("RadiusDebug", out ModelDefinition definition).Should().BeTrue();

        definition.Path.Should().Be("models/RadiusDebug");
        definition.Models.Should().HaveCount(1);
        definition.GetModelPath(definition.Models[0]).Should().Be("models/RadiusDebug/RadiusDebug.md3");
        definition.Scale.X.Should().BeApproximately(0.01, 0.000001);
        definition.ZOffset.Should().BeApproximately(0.01, 0.000001);
        definition.AngleOffset.Should().BeApproximately(90, 0.000001);

        definition.TryGetFrame("0000", 0, out ModelFrameMapping mapping).Should().BeTrue();
        mapping.ModelIndex.Should().Be(0);
        mapping.ModelFrame.Should().Be(0);
        mapping.ModelFrame2.Should().Be(-1);

        definition.TryGetFrame("0000", 1, out _).Should().BeFalse();
        definition.TryGetFrame("POSS", 0, out _).Should().BeFalse();
    }

    [Fact(DisplayName = "MODELDEF parses an interpolated frame and a skin")]
    public void ParsesInterpolatedFrame()
    {
        ModelDefinitionCollection definitions = new();
        definitions.Parse("""
            Model ZsTest
            {
                Path "models/zs"
                Model 0 "zs.md3"
                Skin 0 "zs.png"
                FrameIndex ZSAA A 0 2 5
            }
            """, "modeldef.lmp");

        definitions.TryGet("ZsTest", out ModelDefinition definition).Should().BeTrue();
        definition.TryGetFrame("ZSAA", 0, out ModelFrameMapping mapping).Should().BeTrue();
        mapping.ModelFrame.Should().Be(2);
        mapping.ModelFrame2.Should().Be(5);
    }

    [Fact(DisplayName = "MODELDEF falls back to a parent class model")]
    public void FindsParentModel()
    {
        ModelDefinitionCollection definitions = new();
        definitions.Parse("""
            Model ZsBase
            {
                Path "models/base"
                Model 0 "base.md3"
                FrameIndex ZSBB A 0 0
            }
            """, "modeldef.lmp");

        List<string> parents = ["ZsChild", "ZsBase", "Actor"];
        definitions.Find("ZsChild", parents).Should().NotBeNull();
        definitions.Find("ZsChild", parents)!.ClassName.Should().Be("ZsBase");
        definitions.Find("ZsMissing", ["ZsMissing", "Actor"]).Should().BeNull();
    }

    [Fact(DisplayName = "MODELDEF skips an unsupported key and keeps parsing")]
    public void SkipsUnsupportedKey()
    {
        ModelDefinitionCollection definitions = new();
        definitions.Parse("""
            Model ZsTest
            {
                Path "models/zs"
                SomethingNew 1 2 3
                Model 0 "zs.md3"
                FrameIndex ZSCC A 0 0
            }
            """, "modeldef.lmp");

        definitions.TryGet("ZsTest", out ModelDefinition definition).Should().BeTrue();
        definition.Models.Should().HaveCount(1);
        definition.TryGetFrame("ZSCC", 0, out _).Should().BeTrue();
    }
}
