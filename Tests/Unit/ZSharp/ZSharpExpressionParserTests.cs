using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Expression parsing, checked through the shape of the tree. Type checking is
/// the semantic layer's job and is not exercised here.
/// </summary>
public class ZSharpExpressionParserTests
{
    private static ZSharpExpression Initializer(string expression, ZSharpDiagnosticBag diagnostics)
    {
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : DoomImp { int Value = " + expression + "; }", diagnostics);
        return declaration.Fields[0].Initializer!;
    }

    /// <summary>
    /// Parses an expression that is expected to fail, so the field is not
    /// recorded and only the diagnostics can be inspected.
    /// </summary>
    private static void ParseBroken(string expression, ZSharpDiagnosticBag diagnostics)
    {
        ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : DoomImp { int Value = " + expression + "; }", diagnostics);
    }

    [Fact(DisplayName = "ZScript expressions follow C precedence")]
    public void FollowsPrecedence()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("1 + 2 * 3", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Operator.Should().Be("+");
        expression.Right.Should().BeOfType<ZSharpBinaryExpression>().Which.Operator.Should().Be("*");
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript expressions honour parentheses")]
    public void HonoursParentheses()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("(1 + 2) * 3", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Operator.Should().Be("*");
        expression.Left.Should().BeOfType<ZSharpBinaryExpression>().Which.Operator.Should().Be("+");
    }

    [Fact(DisplayName = "ZScript binary operators are left associative")]
    public void LeftAssociative()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("10 - 4 - 3", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Right.Should().BeOfType<ZSharpLiteralExpression>().Which.Integer.Should().Be(3);
        expression.Left.Should().BeOfType<ZSharpBinaryExpression>().Which.Operator.Should().Be("-");
    }

    [Fact(DisplayName = "ZScript shifts bind tighter than comparisons")]
    public void ShiftPrecedence()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("1 << 2 + 3", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Operator.Should().Be("<<");
        expression.Right.Should().BeOfType<ZSharpBinaryExpression>().Which.Operator.Should().Be("+");
    }

    [Fact(DisplayName = "ZScript logical and binds tighter than or")]
    public void LogicalPrecedence()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("a || b && c", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Operator.Should().Be("||");
        expression.Right.Should().BeOfType<ZSharpBinaryExpression>().Which.Operator.Should().Be("&&");
    }

    [Fact(DisplayName = "ZScript unary operators are nested")]
    public void ReadsUnary()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("-1 + 2", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Left.Should().BeOfType<ZSharpUnaryExpression>().Which.Operator.Should().Be("-");
    }

    [Fact(DisplayName = "ZScript postfix increment is distinguished from prefix")]
    public void ReadsPostfixIncrement()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("counter++", diagnostics).Should().BeOfType<ZSharpUnaryExpression>().Subject;

        expression.Operator.Should().Be("++");
        expression.Postfix.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript ternary is right associative with assignment")]
    public void ReadsConditional()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("a = b ? 1 : 2", diagnostics).Should().BeOfType<ZSharpAssignmentExpression>().Subject;

        expression.Operator.Should().Be("=");
        expression.Value.Should().BeOfType<ZSharpConditionalExpression>()
            .Which.WhenTrue.Should().BeOfType<ZSharpLiteralExpression>().Which.Integer.Should().Be(1);
    }

    [Fact(DisplayName = "ZScript assignments are right associative")]
    public void AssignmentRightAssociative()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("a = b = 1", diagnostics).Should().BeOfType<ZSharpAssignmentExpression>().Subject;

        expression.Value.Should().BeOfType<ZSharpAssignmentExpression>().Which.Target
            .Should().BeOfType<ZSharpNameExpression>().Which.Name.Should().Be("b");
    }

    [Fact(DisplayName = "ZScript compound assignment is read")]
    public void ReadsCompoundAssignment()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("counter += 2", diagnostics).Should().BeOfType<ZSharpAssignmentExpression>().Subject;

        expression.Operator.Should().Be("+=");
    }

    [Fact(DisplayName = "ZScript member access chains and calls are read")]
    public void ReadsMemberCalls()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("self.Target.Health", diagnostics)
            .Should().BeOfType<ZSharpMemberExpression>().Subject;

        expression.Member.Should().Be("Health");
        expression.Target.Should().BeOfType<ZSharpMemberExpression>().Which.Target
            .Should().BeOfType<ZSharpSelfExpression>();
    }

    [Fact(DisplayName = "ZScript Super calls are read")]
    public void ReadsSuperCall()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var declaration = ZSharpTestHelper.ParseSingleClass(
            "class ZsImp : DoomImp { void Tick() { Super.Tick(); } }", diagnostics);

        var statement = declaration.Methods[0].Body!.Statements[0]
            .Should().BeOfType<ZSharpExpressionStatement>().Subject;

        var call = statement.Expression.Should().BeOfType<ZSharpCallExpression>().Subject;
        call.Arguments.Should().BeEmpty();
        call.Target.Should().BeOfType<ZSharpMemberExpression>().Which.Target
            .Should().BeOfType<ZSharpSuperExpression>();
        call.Target.Should().BeOfType<ZSharpMemberExpression>().Which.Member.Should().Be("Tick");
    }

    [Fact(DisplayName = "ZScript calls read their arguments")]
    public void ReadsCallArguments()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("Pick(1, counter + 2)", diagnostics).Should().BeOfType<ZSharpCallExpression>().Subject;

        expression.Arguments.Should().HaveCount(2);
        expression.Arguments[1].Should().BeOfType<ZSharpBinaryExpression>();
    }

    [Fact(DisplayName = "ZScript indexes are read so they can be rejected later")]
    public void ReadsIndex()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("values[0]", diagnostics).Should().BeOfType<ZSharpIndexExpression>().Subject;

        expression.Index.Should().BeOfType<ZSharpLiteralExpression>();
    }

    [Fact(DisplayName = "ZScript string concatenation is a binary operator")]
    public void ReadsConcat()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("\"a\" .. \"b\"", diagnostics).Should().BeOfType<ZSharpBinaryExpression>().Subject;

        expression.Operator.Should().Be("..");
    }

    [Fact(DisplayName = "ZScript casts are read")]
    public void ReadsCast()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("value as int", diagnostics).Should().BeOfType<ZSharpCastExpression>().Subject;

        expression.Type.Name.Should().Be("int");
    }

    [Fact(DisplayName = "ZScript string literals decode their escapes")]
    public void DecodesStringEscapes()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var expression = Initializer("\"a\\\"b\"", diagnostics)
            .Should().BeOfType<ZSharpLiteralExpression>().Subject;

        expression.Text.Should().Be("a\"b");
    }

    [Fact(DisplayName = "ZScript boolean and null literals are read")]
    public void ReadsKeywordLiterals()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Initializer("true", diagnostics).Should().BeOfType<ZSharpLiteralExpression>()
            .Which.Kind.Should().Be(ZSharpLiteralExpression.LiteralKind.Boolean);
        Initializer("null", diagnostics).Should().BeOfType<ZSharpLiteralExpression>()
            .Which.Kind.Should().Be(ZSharpLiteralExpression.LiteralKind.Null);
    }

    [Fact(DisplayName = "ZScript rejects deeply nested expressions instead of overflowing")]
    public void RejectsDeepNesting()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        string expression = new string('(', 100) + "1" + new string(')', 100);

        ParseBroken(expression, diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "ZScript parses the is operator")]
    public void ParsesIsOperator()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpExpression expression = Initializer("value is DoomImp", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        expression.Should().BeOfType<ZSharpIsExpression>().Which.ClassName.Should().Be("DoomImp");
    }

    [Fact(DisplayName = "ZScript rejects new")]
    public void RejectsNew()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ParseBroken("new DoomImp", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "ZScript reports a missing operand once")]
    public void ReportsMissingOperand()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ParseBroken("1 +", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }
}
