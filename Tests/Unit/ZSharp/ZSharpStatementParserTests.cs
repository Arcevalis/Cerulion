using System.Collections.Generic;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Statement parsing inside function bodies.
/// </summary>
public class ZSharpStatementParserTests
{
    private static List<ZSharpStatement> Body(string body, ZSharpDiagnosticBag diagnostics)
    {
        string source = "class ZsImp : DoomImp { void Tick() { " + body + " } }";
        var declaration = ZSharpTestHelper.ParseSingleClass(source, diagnostics);
        return declaration.Methods[0].Body!.Statements;
    }

    [Fact(DisplayName = "ZScript if statements read both branches")]
    public void ReadsIfElse()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("if (health < 10) { health = 10; } else { health = 20; }", diagnostics)[0]
            .Should().BeOfType<ZSharpIfStatement>().Subject;

        statement.Then.Should().BeOfType<ZSharpBlockStatement>();
        statement.Else.Should().BeOfType<ZSharpBlockStatement>();
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript if statements accept a single statement branch")]
    public void ReadsSingleStatementBranch()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("if (health < 10) health = 10;", diagnostics)[0]
            .Should().BeOfType<ZSharpIfStatement>().Subject;

        statement.Then.Should().BeOfType<ZSharpExpressionStatement>();
        statement.Else.Should().BeNull();
    }

    [Fact(DisplayName = "ZScript while loops are read")]
    public void ReadsWhile()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("while (counter < 10) { counter = counter + 1; }", diagnostics)[0]
            .Should().BeOfType<ZSharpWhileStatement>().Subject;

        statement.Body.Should().BeOfType<ZSharpBlockStatement>();
    }

    [Fact(DisplayName = "ZScript do while loops are read")]
    public void ReadsDoWhile()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("do { counter = counter + 1; } while (counter < 10);", diagnostics)[0]
            .Should().BeOfType<ZSharpDoWhileStatement>().Subject;

        statement.Condition.Should().BeOfType<ZSharpBinaryExpression>();
    }

    [Fact(DisplayName = "ZScript for loops read all three clauses")]
    public void ReadsFor()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("for (int i = 0; i < 3; i++) { counter = i; }", diagnostics)[0]
            .Should().BeOfType<ZSharpForStatement>().Subject;

        statement.Initializer.Should().BeOfType<ZSharpLocalDeclarationStatement>();
        statement.Condition.Should().BeOfType<ZSharpBinaryExpression>();
        statement.Iterator.Should().BeOfType<ZSharpUnaryExpression>();
        statement.Body.Should().BeOfType<ZSharpBlockStatement>();
    }

    [Fact(DisplayName = "ZScript for loops allow empty clauses")]
    public void ReadsEmptyFor()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("for (;;) { break; }", diagnostics)[0].Should().BeOfType<ZSharpForStatement>().Subject;

        statement.Initializer.Should().BeNull();
        statement.Condition.Should().BeNull();
        statement.Iterator.Should().BeNull();
    }

    [Fact(DisplayName = "ZScript switch statements read cases and default")]
    public void ReadsSwitch()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("switch (counter) { case 1: break; case 2: counter = 5; break; default: continue; }",
            diagnostics)[0].Should().BeOfType<ZSharpSwitchStatement>().Subject;

        statement.Cases.Should().HaveCount(3);
        statement.Cases[0].Value.Should().BeOfType<ZSharpLiteralExpression>();
        statement.Cases[0].Statements[0].Should().BeOfType<ZSharpBreakStatement>();
        statement.Cases[2].Value.Should().BeNull();
        statement.Cases[2].Statements[0].Should().BeOfType<ZSharpContinueStatement>();
    }

    [Fact(DisplayName = "ZScript return statements read their value")]
    public void ReadsReturn()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statements = Body("return; return 1;", diagnostics);

        statements[0].Should().BeOfType<ZSharpReturnStatement>().Which.Value.Should().BeNull();
        statements[1].Should().BeOfType<ZSharpReturnStatement>().Which.Value.Should()
            .BeOfType<ZSharpLiteralExpression>();
    }

    [Fact(DisplayName = "ZScript local declarations read their type")]
    public void ReadsLocalDeclaration()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("int counter = 5;", diagnostics)[0]
            .Should().BeOfType<ZSharpLocalDeclarationStatement>().Subject;

        statement.Name.Should().Be("counter");
        statement.DeclaredType!.Name.Should().Be("int");
        statement.Initializer.Should().BeOfType<ZSharpLiteralExpression>();
    }

    [Fact(DisplayName = "ZScript let declarations infer their type")]
    public void ReadsLetDeclaration()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("let counter = 5;", diagnostics)[0]
            .Should().BeOfType<ZSharpLocalDeclarationStatement>().Subject;

        statement.DeclaredType.Should().BeNull();
        statement.Name.Should().Be("counter");
        statement.Initializer.Should().NotBeNull();
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript class typed locals are recognised")]
    public void ReadsClassTypedLocal()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("Actor other = self;", diagnostics)[0]
            .Should().BeOfType<ZSharpLocalDeclarationStatement>().Subject;

        statement.DeclaredType!.Name.Should().Be("Actor");
    }

    [Fact(DisplayName = "ZScript empty statements are read")]
    public void ReadsEmptyStatement()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Body(";", diagnostics)[0].Should().BeOfType<ZSharpEmptyStatement>();
    }

    [Fact(DisplayName = "ZScript nested blocks are read as blocks")]
    public void ReadsNestedBlock()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statement = Body("{ int counter = 1; }", diagnostics)[0].Should().BeOfType<ZSharpBlockStatement>().Subject;

        statement.Statements.Should().HaveCount(1);
    }

    [Fact(DisplayName = "A missing semicolon is reported but parsing continues")]
    public void RecoversFromMissingSemicolon()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statements = Body("int first = 1 int second = 2;", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        statements.Should().HaveCount(1);
    }

    [Fact(DisplayName = "A broken statement does not stop the following one")]
    public void RecoversAfterBrokenStatement()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var statements = Body("counter = ; counter = 2;", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        statements.Should().HaveCount(1);
        statements[0].Should().BeOfType<ZSharpExpressionStatement>().Which.Expression
            .Should().BeOfType<ZSharpAssignmentExpression>();
    }

    [Fact(DisplayName = "A case outside a switch is reported")]
    public void RejectsStrayCase()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Body("case 1: break;", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "A let without an initializer is reported")]
    public void RejectsLetWithoutInitializer()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Body("let counter;", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }
}
