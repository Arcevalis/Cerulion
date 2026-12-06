using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

public class ZSharpConstantExpressionTests
{
    private static long Constant(string expression, ZSharpDiagnosticBag diagnostics)
    {
        var script = ZSharpTestHelper.Parse($"const RESULT = {expression};", diagnostics);
        return script.ConstantLookup["RESULT"].Integer;
    }

    [Theory(DisplayName = "ZScript constant expressions follow C precedence")]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("10 - 4 - 3", 3)]
    [InlineData("1 << 4", 16)]
    [InlineData("255 >> 4", 15)]
    [InlineData("7 & 3", 3)]
    [InlineData("4 | 1", 5)]
    [InlineData("5 ^ 1", 4)]
    [InlineData("~0", -1)]
    [InlineData("-5 + 2", -3)]
    [InlineData("0x10 + 1", 17)]
    [InlineData("2 + 3 == 5", 1)]
    [InlineData("1 < 2 && 2 < 3", 1)]
    public void EvaluatesIntegerExpressions(string expression, long expected)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Constant(expression, diagnostics).Should().Be(expected);
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript constant expressions evaluate doubles")]
    public void EvaluatesDoubleExpressions()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("const RESULT = 1.5 * 2;", diagnostics);

        script.ConstantLookup["RESULT"].Kind.Should().Be(Cerulion.ZSharp.Ast.ZSharpConstantValue.ValueKind.Double);
        script.ConstantLookup["RESULT"].Real.Should().BeApproximately(3.0, 0.0001);
    }

    [Fact(DisplayName = "ZScript constant expressions reference other constants")]
    public void ReferencesOtherConstants()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("const A = 4;\nconst B = A * 2;\nconst C = B + A;", diagnostics);

        script.ConstantLookup["B"].Integer.Should().Be(8);
        script.ConstantLookup["C"].Integer.Should().Be(12);
    }

    [Fact(DisplayName = "ZScript constant expressions stringify with plus")]
    public void ConcatenatesStrings()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("const RESULT = \"a\" + \"b\";", diagnostics);

        script.ConstantLookup["RESULT"].Text.Should().Be("ab");
    }

    [Fact(DisplayName = "ZScript constant expressions reject division by zero")]
    public void RejectsDivisionByZero()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.Parse("const RESULT = 1 / 0;", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        diagnostics.Diagnostics[0].Code.Should().Be(ZSharpDiagnosticCode.NonConstantExpression);
    }

    [Fact(DisplayName = "ZScript constant expressions reject runtime identifiers")]
    public void RejectsRuntimeIdentifiers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.Parse("const RESULT = SomeVar * 2;", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "ZScript default blocks fold constant expressions")]
    public void FoldsDefaultBlockExpressions()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            const BASE = 50;
            class ZsImp : DoomImp
            {
                default
                {
                    Health BASE * 2;
                    Damage (2 * 5, 10 + 2);
                    Scale 0.5 * 2;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var entries = script.Classes[0].DefaultEntries;
        entries[0].Arguments[0].Integer.Should().Be(100);
        entries[1].Arguments[0].Integer.Should().Be(10);
        entries[1].Arguments[1].Integer.Should().Be(12);
        entries[2].Arguments[0].Real.Should().BeApproximately(1.0, 0.0001);
    }
}
