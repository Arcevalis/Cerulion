using System.Linq;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Lexer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Syntax that real mods use and that M1 must never turn into a broken class:
/// Windows line endings, several declarators per statement, C style
/// <c>(void)</c> parameter lists and semicolons in state blocks.
/// </summary>
public class ZSharpSyntaxRegressionTests
{
    [Fact(DisplayName = "ZScript lexes comments in a file with Windows line endings")]
    public void LexesWindowsLineEndings()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = ZSharpLexer.Tokenize("crlf.zs", "// one\r\n// two\r\nclass A { }\r\n", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        tokens.Should().Contain(x => x.Text == "class");
        tokens.Should().Contain(x => x.Text == "A");
    }

    [Fact(DisplayName = "ZScript parses a class written with Windows line endings")]
    public void ParsesWindowsLineEndings()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "// header\r\nclass ZsImp : DoomImp\r\n{\r\n    int counter;\r\n    override void Tick()\r\n    {\r\n        counter = 1;\r\n    }\r\n}\r\n",
            diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Name.Should().Be("ZsImp");
        declaration.Fields.Should().HaveCount(1);
        declaration.Methods.Should().HaveCount(1);
    }

    [Fact(DisplayName = "ZScript reads several fields declared on one line")]
    public void ReadsMultipleFields()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : Actor { int first, second = 2, third; }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Fields.Select(x => x.Name).Should().Equal("first", "second", "third");
        declaration.Fields[1].Initializer.Should().BeOfType<ZSharpLiteralExpression>();
        declaration.Fields[2].Initializer.Should().BeNull();
    }

    [Fact(DisplayName = "ZScript reads several locals declared on one line")]
    public void ReadsMultipleLocals()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : Actor { override void Tick() { int first = 1, second = 2; } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var block = declaration.Methods[0].Body!.Statements[0].Should().BeOfType<ZSharpBlockStatement>().Subject;
        block.Statements.Should().HaveCount(2);
        block.Statements.Select(x => x.Should().BeOfType<ZSharpLocalDeclarationStatement>().Subject.Name)
            .Should().Equal("first", "second");
    }

    [Fact(DisplayName = "ZScript accepts a C style void parameter list")]
    public void ReadsVoidParameterList()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : Actor { override void Tick(void) { } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.Methods[0].Parameters.Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript accepts semicolons after state branches")]
    public void ReadsStateSemicolons()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : Actor
            {
                states
                {
                Spawn:
                    TROO A 4 A_Look;
                    Stop;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.States!.Elements.OfType<ZSharpStateBranch>().Should().ContainSingle();
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.RecoveredMember);
    }

    [Fact(DisplayName = "ZScript parses an array local without breaking the body")]
    public void ParsesArrayLocal()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    string names[] = { "a", "b" };
                    Health = 1;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.HasErrors.Should().BeFalse();
        declaration.HasUncompilableMembers.Should().BeFalse();

        var local = declaration.Methods[0].Body!.Statements.OfType<ZSharpLocalDeclarationStatement>().First();
        local.IsArray.Should().BeTrue();
        local.Initializer.Should().BeOfType<ZSharpArrayInitializerExpression>().Which.Elements.Should().HaveCount(2);
    }

    [Fact(DisplayName = "ZScript parses the is operator and keeps the statement")]
    public void ParsesIsOperator()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    if (self is "Actor") { Health = 1; }
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        declaration.HasErrors.Should().BeFalse();
        declaration.HasUncompilableMembers.Should().BeFalse();
    }
}
