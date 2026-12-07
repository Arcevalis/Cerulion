using System.Linq;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Member level parsing: fields and functions. None of these tests execute
/// anything, they only prove the syntax is read and recorded.
/// </summary>
public class ZSharpMemberParserTests
{
    [Fact(DisplayName = "ZScript parser reads a field with an initializer")]
    public void ReadsFieldWithInitializer()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                int counter;
                int start = 42;
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Fields.Should().HaveCount(2);
        declaration.Fields[0].Name.Should().Be("counter");
        declaration.Fields[0].Type.Name.Should().Be("int");
        declaration.Fields[0].Initializer.Should().BeNull();
        declaration.Fields[1].Initializer.Should().BeOfType<ZSharpLiteralExpression>()
            .Which.Integer.Should().Be(42);
    }

    [Fact(DisplayName = "ZScript parser reads field modifiers and types")]
    public void ReadsFieldModifiers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                static int shared;
                readonly string label;
                protected bool hidden;
                private double ratio;
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Fields.Select(x => x.Name).Should().Equal("shared", "label", "hidden", "ratio");
        declaration.Fields[0].IsStatic.Should().BeTrue();
        (declaration.Fields[1].Modifiers & ZSharpMemberModifier.ReadOnly).Should().NotBe(ZSharpMemberModifier.None);
        (declaration.Fields[2].Modifiers & ZSharpMemberModifier.Protected).Should().NotBe(ZSharpMemberModifier.None);
        (declaration.Fields[3].Modifiers & ZSharpMemberModifier.Private).Should().NotBe(ZSharpMemberModifier.None);
    }

    [Fact(DisplayName = "ZScript parser reads a function signature and body")]
    public void ReadsFunction()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                override void Tick()
                {
                    counter = counter + 1;
                }

                bool IsAngry(int threshold, bool loud = false)
                {
                    return health < threshold;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Methods.Should().HaveCount(2);

        var tick = declaration.Methods[0];
        tick.Name.Should().Be("Tick");
        tick.ReturnType.Name.Should().Be("void");
        tick.IsOverride.Should().BeTrue();
        tick.Parameters.Should().BeEmpty();
        tick.Body.Should().NotBeNull();
        tick.Body!.Statements.Should().HaveCount(1);

        var isAngry = declaration.Methods[1];
        isAngry.ReturnType.Name.Should().Be("bool");
        isAngry.Parameters.Should().HaveCount(2);
        isAngry.Parameters[0].Name.Should().Be("threshold");
        isAngry.Parameters[1].DefaultValue.Should().NotBeNull();
    }

    [Fact(DisplayName = "ZScript parser reads virtual and static functions")]
    public void ReadsFunctionModifiers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                virtual void Speak() { }
                static int Helper() { return 1; }
                action void Attack() { }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Methods[0].IsVirtual.Should().BeTrue();
        declaration.Methods[1].IsStatic.Should().BeTrue();
        (declaration.Methods[2].Modifiers & ZSharpMemberModifier.Action)
            .Should().NotBe(ZSharpMemberModifier.None);
    }

    [Fact(DisplayName = "ZScript parser reads an empty function body")]
    public void ReadsEmptyBody()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : DoomImp { void Tick() { } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Methods[0].Body!.Statements.Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript parser rejects an array field but keeps the class loadable")]
    public void RejectsArrayField()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                int values[8];
                int counter;
            }
            """, diagnostics);

        declaration.Fields.Should().HaveCount(1);
        declaration.Fields[0].Name.Should().Be("counter");
        declaration.HasUncompilableMembers.Should().BeTrue();
        declaration.HasErrors.Should().BeFalse();
        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.UnsupportedConstruct);
    }

    [Fact(DisplayName = "ZScript parser reads a native function and marks the class unexecutable")]
    public void ReadsNativeFunction()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                native int GetPoints();
            }
            """, diagnostics);

        declaration.Methods.Should().HaveCount(1);
        declaration.Methods[0].IsNative.Should().BeTrue();
        declaration.Methods[0].Body.Should().BeNull();
        declaration.HasUncompilableMembers.Should().BeTrue();
        declaration.HasErrors.Should().BeFalse();
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "A broken function body keeps the definition and drops execution")]
    public void BrokenBodyKeepsDefinition()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                void Tick()
                {
                    if (
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        declaration.HasErrors.Should().BeFalse();
        declaration.HasUncompilableMembers.Should().BeTrue();
    }

    [Fact(DisplayName = "A broken member declaration marks the class as having errors")]
    public void BrokenDeclarationSetsErrors()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                int;
                int counter;
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        declaration.HasErrors.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript parser rejects an inferred var field")]
    public void RejectsInferredVar()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                var counter = 1;
                int other;
            }
            """, diagnostics);

        declaration.Fields.Should().HaveCount(1);
        declaration.Fields[0].Name.Should().Be("other");
        declaration.HasUncompilableMembers.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript parser still reads declarations next to functions")]
    public void DeclarationsNextToFunctions()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                int counter;
                void Tick() { counter = 1; }
                default { Health 60; }
                states { Spawn: TROO A 4 A_Look; Stop; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Fields.Should().HaveCount(1);
        declaration.Methods.Should().HaveCount(1);
        declaration.DefaultEntries.Should().HaveCount(1);
        declaration.States.Should().NotBeNull();
    }

    [Fact(DisplayName = "A class with inline state code parses and keeps the block")]
    public void InlineStateCodeParses()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                void Tick() { }
                states { Spawn: TROO A 4 { A_Look(); } Stop; }
            }
            """, diagnostics);

        declaration.HasErrors.Should().BeFalse();
        declaration.StateCodeCount.Should().Be(1);
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.InlineStateCode);
    }

    [Fact(DisplayName = "A field initializer may call a function")]
    public void FieldInitializerMayCall()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : DoomImp { int value = Pick(1, 2); }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Fields[0].Initializer.Should().BeOfType<ZSharpCallExpression>()
            .Which.Arguments.Should().HaveCount(2);
    }

    [Fact(DisplayName = "ZScript parser keeps reading members after an unsupported one")]
    public void RecoversAfterUnsupportedMember()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                mixin DoomMixin;
                int counter;
                void Tick() { counter = 2; }
            }
            """, diagnostics);

        declaration.Fields.Should().HaveCount(1);
        declaration.Methods.Should().HaveCount(1);
        declaration.HasErrors.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript parser reads a void function with no parameters")]
    public void ReadsParameterlessVoid()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : DoomImp { void PostBeginPlay() { } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Methods[0].ReturnType.Name.Should().Be("void");
        declaration.Methods[0].Parameters.Should().BeEmpty();
    }
}
