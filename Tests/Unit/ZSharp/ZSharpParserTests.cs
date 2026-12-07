using System.Collections.Generic;
using System.Linq;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

public class ZSharpParserTests
{
    [Fact(DisplayName = "ZScript parser reads a class with default and states")]
    public void ParsesClassWithDefaultAndStates()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            version "4.12"

            class ZsImp : DoomImp
            {
                default
                {
                    Health 1000;
                    +SOLID
                    -FLOAT
                    RenderStyle Add;
                }

                states
                {
                Spawn:
                    POSS A 10 A_Look
                    Loop
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        script.Version.Should().Be("4.12");
        script.Classes.Should().HaveCount(1);

        var declaration = script.Classes[0];
        declaration.Name.Should().Be("ZsImp");
        declaration.ParentName.Should().Be("DoomImp");
        declaration.DefaultEntries.Should().HaveCount(4);

        declaration.DefaultEntries[0].Kind.Should().Be(ZSharpDefaultEntry.EntryKind.Property);
        declaration.DefaultEntries[0].Name.Should().Be("Health");
        declaration.DefaultEntries[0].Arguments[0].Integer.Should().Be(1000);

        declaration.DefaultEntries[1].Kind.Should().Be(ZSharpDefaultEntry.EntryKind.Flag);
        declaration.DefaultEntries[1].Name.Should().Be("SOLID");
        declaration.DefaultEntries[1].FlagValue.Should().BeTrue();

        declaration.DefaultEntries[2].FlagValue.Should().BeFalse();
        declaration.DefaultEntries[3].Arguments[0].Text.Should().Be("Add");

        declaration.States.Should().NotBeNull();
        declaration.States!.Elements.Should().HaveCount(3);
        declaration.States.Elements[0].Should().BeOfType<ZSharpStateLabel>();
        declaration.States.Elements[1].Should().BeOfType<ZSharpStateFrame>();
        declaration.States.Elements[2].Should().BeOfType<ZSharpStateBranch>();

        var frame = (ZSharpStateFrame)declaration.States.Elements[1];
        frame.Sprite.Should().Be("POSS");
        frame.Frames.Should().Be("A");
        frame.Tics.Should().Be("10");
        frame.Action.Should().NotBeNull();
        frame.Action!.Name.Should().Be("A_Look");
    }

    [Fact(DisplayName = "ZScript parser handles class modifiers and replaces")]
    public void ParsesClassModifiers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("class ZsBaron abstract : BaronOfHell replaces BaronOfHell { }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        script.Classes[0].IsAbstract.Should().BeTrue();
        script.Classes[0].ParentName.Should().Be("BaronOfHell");
        script.Classes[0].Replaces.Should().Be("BaronOfHell");
    }

    [Fact(DisplayName = "ZScript parser evaluates const and enum declarations")]
    public void ParsesConstantsAndEnums()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            const BASE_HEALTH = 60;
            const int BONUS = 10, EXTRA = 5;
            enum ImpState { Idle, Chase = 4, Pain }

            class ZsImp : DoomImp
            {
                default { Health BASE_HEALTH + BONUS + EXTRA; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        script.ConstantLookup["BASE_HEALTH"].Integer.Should().Be(60);
        script.ConstantLookup["BONUS"].Integer.Should().Be(10);
        script.ConstantLookup["EXTRA"].Integer.Should().Be(5);
        script.ConstantLookup["ImpState.Chase"].Integer.Should().Be(4);
        script.ConstantLookup["Pain"].Integer.Should().Be(5);

        var entry = script.Classes[0].DefaultEntries[0];
        entry.Arguments[0].Integer.Should().Be(75);
    }

    [Fact(DisplayName = "ZScript parser expands includes in place")]
    public void ExpandsIncludesInPlace()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Dictionary<string, string> includes = new()
        {
            ["shared.zs"] = "const SHARED = 7;\nclass ZsShared : DoomImp { }"
        };

        var script = ZSharpTestHelper.Parse("""
            const BEFORE = 1;
            #include "shared.zs"

            class ZsImp : DoomImp
            {
                default { Health BEFORE + SHARED; }
            }
            """, diagnostics, includes);

        diagnostics.ErrorCount.Should().Be(0);
        script.Classes.Should().HaveCount(2);
        script.Classes[0].Name.Should().Be("ZsShared");
        script.Classes[1].DefaultEntries[0].Arguments[0].Integer.Should().Be(8);
    }

    [Fact(DisplayName = "ZScript parser reports a missing include without failing")]
    public void ReportsMissingInclude()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("#include \"missing.zs\"\nclass ZsImp : DoomImp { }", diagnostics);

        diagnostics.WarningCount.Should().Be(1);
        diagnostics.Diagnostics[0].Code.Should().Be(ZSharpDiagnosticCode.IncludeNotFound);
        script.Classes.Should().HaveCount(1);
    }

    [Fact(DisplayName = "ZScript parser keeps fields and functions and reports native members")]
    public void SkipsUnsupportedMembers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsImp : DoomImp
            {
                var int m_rage;

                override void Tick()
                {
                    Super.Tick();
                }

                native void Attack();

                default { Health 60; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        script.Classes[0].DefaultEntries.Should().HaveCount(1);

        // The field and the function with a body are supported now; the native
        // function is read but cannot run, so the class keeps its definition and
        // loses only its script behavior.
        script.Classes[0].Fields.Should().HaveCount(1);
        script.Classes[0].Methods.Should().HaveCount(2);
        script.Classes[0].Unsupported.Should().HaveCount(1);
        script.Classes[0].HasUncompilableMembers.Should().BeTrue();
        script.Classes[0].HasErrors.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript parser reads an inline state code block")]
    public void ReadsInlineStateCode()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsImp : DoomImp
            {
                int counter;
                states
                {
                Spawn:
                    POSS A 10 { counter = 1; A_FaceTarget(); }
                    Loop
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        script.Classes[0].HasErrors.Should().BeFalse();
        script.Classes[0].StateCodeCount.Should().Be(1);

        var frame = script.Classes[0].States!.Elements.OfType<ZSharpStateFrame>().First();
        frame.Code.Should().NotBeNull();
        frame.Code!.Statements.Should().HaveCount(2);
        frame.CodeIndex.Should().Be(0);
        frame.Action.Should().BeNull();
    }

    [Fact(DisplayName = "ZScript parser rejects a state code block without a frame")]
    public void RejectsOrphanStateCode()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                {
                    Health = 1;
                }
                }
            }
            """, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.UnexpectedToken);
        script.Classes[0].HasErrors.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript parser reads state branches and parent gotos")]
    public void ParsesBranchesAndGoto()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A 4
                    Goto Super::See+2
                Death:
                    POSS B 5
                    Stop
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var elements = script.Classes[0].States!.Elements;
        elements.Should().HaveCount(6);

        var gotoElement = (ZSharpStateGoto)elements[2];
        gotoElement.ParentLabel.Should().Be("Super");
        gotoElement.Label.Should().Be("See");
        gotoElement.Offset.Should().Be(2);

        var stop = (ZSharpStateBranch)elements[5];
        stop.Type.Should().Be(ZSharpStateBranchType.Stop);
    }

    [Fact(DisplayName = "ZScript parser warns about duplicate class names and keeps the last one")]
    public void WarnsAboutDuplicateClasses()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsImp : DoomImp { default { Health 10; } }
            class ZsImp : DoomImp { default { Health 20; } }
            """, diagnostics);

        diagnostics.WarningCount.Should().Be(1);
        diagnostics.Diagnostics[0].Code.Should().Be(ZSharpDiagnosticCode.DuplicateClass);
        script.Classes.Should().HaveCount(2);
        script.ClassLookup["ZsImp"].DefaultEntries[0].Arguments[0].Integer.Should().Be(20);
    }

    [Fact(DisplayName = "ZScript parser recovers from malformed members")]
    public void RecoversFromMalformedMembers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("class ZsImp : DoomImp { default { + } states { Spawn: POSS A 4 Loop } }", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        script.Classes.Should().HaveCount(1);
        script.Classes[0].States.Should().NotBeNull();
    }

    [Fact(DisplayName = "ZScript parser rejects unsupported newer versions with a warning only")]
    public void WarnsAboutNewerVersion()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("version \"9.9\"\nclass ZsImp : DoomImp { }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        diagnostics.WarningCount.Should().Be(1);
        diagnostics.Diagnostics[0].Code.Should().Be(ZSharpDiagnosticCode.UnsupportedVersion);
        script.Classes.Should().HaveCount(1);
    }
}
