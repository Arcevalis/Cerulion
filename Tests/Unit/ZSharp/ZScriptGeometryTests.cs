using System;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The writable half of the level and geometry surface: the members the reference
/// declares as plain fields are properties of the wrapper here, and each one emits an
/// ordinary write the wrapper turns into an engine setter.
/// </summary>
public class ZScriptGeometryTests
{
    private static string Generated(string zscript)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics) + "\nthe test script must type check before it is compiled");

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    private static void ShouldReject(string zscript, string message)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemantics(zscript, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x =>
                x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains(message),
            $"'{message}' should be reported, got: {string.Join("\n", diagnostics.Diagnostics)}");
    }

    [Fact(DisplayName = "A sector's light and gravity are writable properties")]
    public void WritesSectorFields()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sec = Level.Sectors[0];
                    sec.lightlevel = 200;
                    sec.gravity = 0.5;
                    sec.friction = 0.25;
                }
            }
            """);

        source.Should().Contain("L0.LightLevel = 200");
        source.Should().Contain("L0.Gravity = 0.5");
        source.Should().Contain("L0.Friction = 0.25");
    }

    [Fact(DisplayName = "The sector light functions map to their engine spellings")]
    public void WritesSectorLightMethods()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sec = Level.Sectors[0];
                    sec.SetLightLevel(128);
                    sec.ChangeLightLevel(-16);
                    sec.SetPlaneLight(Sector.ceiling, 96);
                    int plane = sec.GetPlaneLight(Sector.floor);
                }
            }
            """);

        source.Should().Contain("L0.SetLightLevel(128)");
        source.Should().Contain("L0.ChangeLightLevel((-16))");
        source.Should().Contain("L0.SetPlaneLight(1, 96)");
        source.Should().Contain("L0.GetPlaneLight(0)");
    }

    [Fact(DisplayName = "A plane's offset, scale and angle are written through the sector")]
    public void WritesPlaneTransforms()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sec = Level.Sectors[0];
                    sec.SetXOffset(Sector.floor, 16.0);
                    sec.AddYOffset(Sector.floor, 2.0);
                    sec.SetXScale(Sector.ceiling, 2.0);
                    sec.SetYScale(Sector.ceiling, 0.5);
                    sec.SetAngle(Sector.ceiling, 90.0);
                    double offset = sec.GetXOffset(Sector.floor);
                }
            }
            """);

        source.Should().Contain("L0.SetXOffset(0, 16.0d)");
        source.Should().Contain("L0.AddYOffset(0, 2.0d)");
        source.Should().Contain("L0.SetXScale(1, 2.0d)");
        source.Should().Contain("L0.SetYScale(1, 0.5d)");
        source.Should().Contain("L0.SetAngle(1, 90.0d)");
        source.Should().Contain("L0.GetXOffset(0)");
    }

    [Fact(DisplayName = "A flat is set by its name and the fade by a colour")]
    public void WritesSectorSurface()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Sector sec = Level.Sectors[0];
                    sec.SetTexture(Sector.floor, "SLIME01");
                    sec.SetFade(Color(255, 0, 0));
                    sec.SetFogDensity(64);
                    string flat = sec.GetTexture(Sector.floor);
                }
            }
            """);

        source.Should().Contain("L0.SetTexture(0, \"SLIME01\")");
        source.Should().Contain("L0.SetFade(ZColors.Pack(255, 0, 0))");
        source.Should().Contain("L0.SetFogDensity(64)");
        source.Should().Contain("L0.GetTexture(0)");
    }

    [Fact(DisplayName = "A line's special and one argument are writable")]
    public void WritesLineState()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Line ln = Level.Lines[0];
                    ln.special = 112;
                    ln.args[1] = 96;
                    ln.SetHealth(50);
                    int health = ln.GetHealth();
                }
            }
            """);

        // A special is a property write, an argument is an element of the live view, and
        // health is a function so the engine owns the shared default instance.
        source.Should().Contain("L0.Special = 112");
        source.Should().Contain("L0.Args[1] = 96");
        source.Should().Contain("L0.SetHealth(50)");
        source.Should().Contain("L0.GetHealth()");
    }

    [Fact(DisplayName = "A side's wall texture is writable by tier")]
    public void WritesSideTexture()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Side sd = Level.Sides[0];
                    sd.SetTexture(Side.mid, "STARTAN3");
                    sd.SetTexture(Side.top, "STARTAN3");
                    string wall = sd.GetTexture(Side.mid);
                }
            }
            """);

        source.Should().Contain("L0.SetTexture(1, \"STARTAN3\")");
        source.Should().Contain("L0.SetTexture(0, \"STARTAN3\")");
        source.Should().Contain("L0.GetTexture(1)");
    }

    [Fact(DisplayName = "A member with no engine path is still read only")]
    public void RejectsMembersWithoutAnEnginePath()
    {
        // The special is a translated enumerated type here, so writing the number would
        // not apply the effect; the wall light is baked into the static geometry with no
        // invalidation event, so writing it would not be drawn.
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Level.Sectors[0].special = 1;
                }
            }
            """, "is read only");

        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Level.Sides[0].Light = 128;
                }
            }
            """, "is read only");
    }

    [Fact(DisplayName = "An engine owned array of objects stays read only")]
    public void RejectsObjectArrayElementWrite()
    {
        // Only a value view such as Line.args has a writable element; replacing a sector
        // in the world's own list is not a script operation.
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Level.Sectors[0] = Level.Sectors[1];
                }
            }
            """, "Only a variable, a field or an array element can be assigned to");
    }

    [Fact(DisplayName = "A line's argument array cannot be replaced, only its elements")]
    public void RejectsReplacingArgsArray()
    {
        ShouldReject("""
            class ZsProbe : Actor
            {
                override void Tick()
                {
                    Line first = Level.Lines[0];
                    Line second = Level.Lines[1];
                    first.args = second.args;
                }
            }
            """, "is read only");
    }

    [Fact(DisplayName = "A plane move is one call with the reference's signature")]
    public void WritesPlaneMoves()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int floorResult;
                int ceilResult;

                override void Tick()
                {
                    Sector sec = Level.Sectors[0];
                    double floorD = sec.floorplane.D;
                    floorResult = sec.MoveFloor(8.0, floorD + 8.0, -1, -1, false);
                    ceilResult = sec.MoveCeiling(4.0, sec.ceilingplane.D + 4.0, -1, 1, false);
                }
            }
            """);

        source.Should().Contain("L0.MoveFloor(8.0d, ");
        // The reference's optional instant argument is filled in when it is left out.
        source.Should().Contain("(-1), (-1), false, false)");
        source.Should().Contain("L0.MoveCeiling(4.0d, ");
        source.Should().Contain("(-1), 1, false)");
    }

    [Fact(DisplayName = "A plane move reports the reference's EMoveResult")]
    public void FoldMoveResults()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int result;

                override void Tick()
                {
                    Sector sec = Level.Sectors[0];
                    result = sec.MoveFloor(1.0, sec.floorplane.D, -1, -1, false, true);
                    if (result == Sector.MOVE_PASTDEST)
                        result = Sector.MOVE_CRUSHED;
                    if (result == Sector.MOVE_OK)
                        result = Sector.MOVE_PASTDEST;
                }
            }
            """);

        source.Should().Contain("== 2");
        source.Should().Contain("= 1");
        source.Should().Contain("== 0");
    }

    [Fact(DisplayName = "The move results and activation masks are the reference's numbers")]
    public void FoldEngineConstants()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                int ok;
                int crushed;
                int past;
                int use;
                int player;

                override void Tick()
                {
                    ok = Sector.MOVE_OK;
                    crushed = Sector.MOVE_CRUSHED;
                    past = Sector.MOVE_PASTDEST;
                    use = SPAC_Use;
                    player = SPAC_PlayerActivate;
                }
            }
            """);

        source.Should().Contain("F0_0 = 0;");
        source.Should().Contain("F0_1 = 1;");
        source.Should().Contain("F0_2 = 2;");
        source.Should().Contain("F0_3 = 2;");
        source.Should().Contain("F0_4 = 1243;");
    }

    [Fact(DisplayName = "A line is activated with an actor, a side and a SPAC mask")]
    public void ActivatesLine()
    {
        string source = Generated("""
            class ZsProbe : Actor
            {
                bool used;

                override void Tick()
                {
                    Line ln = Level.Lines[0];
                    used = ln.Activate(self, 0, SPAC_Use);
                }
            }
            """);

        source.Should().Contain("L0.Activate(Self, 0, 2)");
    }
}
