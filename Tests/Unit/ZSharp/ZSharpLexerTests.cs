using System.Collections.Generic;
using System.Linq;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Lexer;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

public class ZSharpLexerTests
{
    private static List<ZSharpToken> Tokenize(string text, ZSharpDiagnosticBag diagnostics) =>
        ZSharpLexer.Tokenize(ZSharpTestHelper.FileName, text, diagnostics);

    [Fact(DisplayName = "ZScript lexer reads identifiers, numbers and symbols")]
    public void ReadsBasicTokens()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("class MyImp : DoomImp { Health 1000; }", diagnostics);

        tokens.Select(x => x.Text).Should().ContainInOrder(
            "class", "MyImp", ":", "DoomImp", "{", "Health", "1000", ";", "}", "");
        diagnostics.Count.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript lexer records line and column for every token")]
    public void RecordsPositions()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("class A\n{\n    Health 5;\n}", diagnostics);

        var health = tokens.First(x => x.Text == "Health");
        health.Span.Line.Should().Be(3);
        health.Span.Column.Should().Be(5);
        health.Span.FileName.Should().Be(ZSharpTestHelper.FileName);
    }

    [Fact(DisplayName = "ZScript lexer skips line and block comments")]
    public void SkipsComments()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("// leading\nclass A /* mid\nline */ { }", diagnostics);

        tokens.Select(x => x.Text).Should().NotContain("//");
        tokens.Select(x => x.Text).Should().NotContain("/*");
        tokens.Select(x => x.Text).Should().Contain("class");
        diagnostics.Count.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript lexer decodes string escapes")]
    public void DecodesStringEscapes()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("\"a\\tb\\n\\\"c\\\"\"", diagnostics);

        tokens[0].Kind.Should().Be(ZSharpTokenKind.String);
        tokens[0].Text.Should().Be("a\tb\n\"c\"");
    }

    [Fact(DisplayName = "ZScript lexer reads include directives")]
    public void ReadsIncludeDirective()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("#include \"actors/imp.zs\"\n", diagnostics);

        tokens[0].Kind.Should().Be(ZSharpTokenKind.Include);
        tokens[0].Text.Should().Be("actors/imp.zs");
        diagnostics.Count.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript lexer ignores the UTF-8 byte order mark")]
    public void IgnoresByteOrderMark()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("\uFEFFclass A { }", diagnostics);

        tokens[0].Text.Should().Be("class");
        tokens[0].Span.Column.Should().Be(1);
    }

    [Fact(DisplayName = "ZScript lexer keeps range and concat operators apart")]
    public void SplitsDotDot()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("1..2", diagnostics);

        tokens[0].Kind.Should().Be(ZSharpTokenKind.Integer);
        tokens[1].Text.Should().Be("..");
        tokens[2].Kind.Should().Be(ZSharpTokenKind.Integer);
    }

    [Fact(DisplayName = "ZScript lexer reports an unterminated string at its start")]
    public void ReportsUnterminatedString()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Tokenize("const A = \"oops;", diagnostics);

        diagnostics.ErrorCount.Should().Be(1);
        var error = diagnostics.Diagnostics[0];
        error.Code.Should().Be(ZSharpDiagnosticCode.LexicalError);
        error.Span.Line.Should().Be(1);
        error.Span.Column.Should().Be(11);
    }

    [Fact(DisplayName = "ZScript lexer reports unexpected characters and continues")]
    public void ReportsUnexpectedCharacter()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tokens = Tokenize("class A ` { }", diagnostics);

        diagnostics.ErrorCount.Should().Be(1);
        tokens.Select(x => x.Text).Should().Contain("class");
        tokens.Select(x => x.Text).Should().Contain("{");
    }
}
