using System.Linq;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// "class X : Actor" and numeric sprite names are the two shapes almost every real
/// ZScript mod uses, so they get their own coverage.
/// </summary>
public class ZSharpActorBaseTests
{
    [Fact(DisplayName = "ZScript lowers a class that extends Actor without a parent")]
    public void LowersActorParent()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class RadiusDebug : Actor
            {
                default { Radius 1; Height 1; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);
        text.Should().StartWith("// ZScript class RadiusDebug");
        text.Should().Contain("actor RadiusDebug\n");
        text.Should().NotContain(": Actor");

        var definitions = ZSharpTestHelper.Bind(declaration, diagnostics);
        definitions.Should().HaveCount(1);
        definitions[0].Name.Should().Be("RadiusDebug");
        definitions[0].Parent.Should().BeNull();
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript reads and lowers numeric sprite names")]
    public void LowersNumericSprite()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class RadiusDebug : Actor
            {
                states
                {
                Spawn:
                    0000 A -1 BRIGHT;
                    Stop;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.States.Should().NotBeNull();

        var frame = declaration.States!.Elements.OfType<ZSharpStateFrame>().Single();
        frame.Sprite.Should().Be("0000");
        frame.Frames.Should().Be("A");
        frame.Tics.Should().Be("-1");
        frame.FrameProperties.Should().Contain("Bright");

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);
        text.Should().Contain("Spawn:");

        var definitions = ZSharpTestHelper.Bind(declaration, diagnostics);
        definitions.Should().HaveCount(1);
        diagnostics.ErrorCount.Should().Be(0);
    }
}
