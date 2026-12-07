using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

public class ZSharpEmitterTests
{
    [Fact(DisplayName = "ZScript emitter lowers a class to DECORATE text")]
    public void LowersFullClass()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                default
                {
                    Health 100;
                    +SOLID
                }

                states
                {
                Spawn:
                    POSS A 10 A_Look
                    Loop
                }
            }
            """, diagnostics);

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);

        text.Should().Be(
            "// ZScript class ZsImp from zscript.zs:1\n" +
            "actor ZsImp : DoomImp\n" +
            "{\n" +
            "    Health 100\n" +
            "    +SOLID\n" +
            "    States\n" +
            "    {\n" +
            "        Spawn:\n" +
            "            POSS A 10 A_Look\n" +
            "        Loop\n" +
            "    }\n" +
            "}\n");
        diagnostics.Count.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript emitter writes replaces and multi argument properties")]
    public void LowersReplacesAndArguments()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsBaron : BaronOfHell replaces BaronOfHell
            {
                default
                {
                    Damage (10, 20);
                    Scale 1.5;
                }
            }
            """, diagnostics);

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);
        text.Should().Contain("actor ZsBaron : BaronOfHell replaces BaronOfHell");
        text.Should().Contain("    Damage (10, 20)");
        text.Should().Contain("    Scale 1.5");
    }

    [Fact(DisplayName = "ZScript emitter quotes sprite names that are not bare tokens")]
    public void QuotesSpecialSpriteNames()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    "####" "#" 5
                    Stop
                }
            }
            """, diagnostics);

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);
        text.Should().Contain("\"####\" \"#\" 5");
    }

    [Fact(DisplayName = "ZScript emitter turns Super gotos into the parent class name")]
    public void LowersSuperGoto()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A 4
                    Goto Super::See+2
                }
            }
            """, diagnostics);

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);
        text.Should().Contain("Goto DoomImp::See+2");
    }

    [Fact(DisplayName = "ZScript emitter emits frame keywords and random durations")]
    public void LowersFrameKeywords()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A random(2, 8) Bright Offset (-3, 2) A_Chase
                    Stop
                }
            }
            """, diagnostics);

        string text = ZSharpTestHelper.EmitText(declaration, diagnostics);
        text.Should().Contain("POSS A random(2, 8) Bright Offset (-3, 2) A_Chase");
    }

    [Fact(DisplayName = "Inline state code ids are unique across the compilation unit")]
    public void StateCodeIdsAreUnitWide()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsOne : DoomImp
            {
                states { Spawn: TROO A 4 { A_Look(); } Stop; }
            }

            class ZsTwo : DoomImp
            {
                states { Spawn: TROO A 4 { A_Look(); } Stop; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);

        string first = ZSharpTestHelper.EmitText(script.Classes[0], diagnostics);
        string second = ZSharpTestHelper.EmitText(script.Classes[1], diagnostics);

        // A per class ordinal would give both blocks id 0, and a frame owned by one
        // class could then run the other class's block.
        first.Should().Contain("A_ZSharpStateCode(0)");
        second.Should().Contain("A_ZSharpStateCode(1)");
        script.Classes[0].StateCodeCount.Should().Be(1);
        script.Classes[1].StateCodeCount.Should().Be(1);
    }
}
