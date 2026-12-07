using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The randomness intrinsics a script calls by bare name: <c>Random</c>,
/// <c>FRandom</c>, <c>Random2</c>, <c>RandomPick</c>, <c>FRandomPick</c> and
/// <c>SetRandomSeed</c>, including the <c>[Name]</c> stream suffix the reference
/// grammar puts between the name and the argument list.
/// </summary>
public class ZSharpRandomTests
{
    private static string Script(string body) =>
        $"class ZsRandom : Actor {{ int counter; double fraction; override void Tick() {{ {body} }} }}";

    private static ZSharpDiagnosticBag Bind(string body) =>
        BindSource(Script(body));

    private static ZSharpDiagnosticBag BindSource(string zscript)
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        return diagnostics;
    }

    private static string Generated(string body) => GeneratedSource(Script(body));

    private static string GeneratedSource(string zscript)
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpBoundTree tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0,
            string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message)));

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    private static void ShouldReject(string body, string message)
    {
        ZSharpDiagnosticBag diagnostics = Bind(body);

        diagnostics.Diagnostics.Should().Contain(
            x => x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains(message),
            $"'{message}' should be reported, got: {string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message))}");
    }

    [Fact(DisplayName = "ZSharp compiles random() to the default stream")]
    public void CompilesDefaultStream()
    {
        string source = Generated("counter = random(1, 6);");

        // The stream name is the first argument of the CLR member, and the empty
        // name is the default stream. `random` and `Random` are the same call.
        source.Should().Contain("ZRandom.Random(\"\", 1, 6)");
    }

    [Fact(DisplayName = "Random without arguments defaults to the 0..255 range")]
    public void CompilesDefaultRange()
    {
        Generated("counter = Random();").Should().Contain("ZRandom.Random(\"\", 0, 255)");
    }

    [Fact(DisplayName = "The [Name] suffix picks the named stream")]
    public void CompilesNamedStream()
    {
        Generated("counter = Random[Loot](1, 6);").Should().Contain("ZRandom.Random(\"Loot\", 1, 6)");
    }

    [Fact(DisplayName = "A quoted stream name is accepted as well")]
    public void CompilesQuotedStream()
    {
        Generated("counter = Random[\"Loot\"](1, 6);").Should().Contain("ZRandom.Random(\"Loot\", 1, 6)");
    }

    [Fact(DisplayName = "ZSharp compiles FRandom to a real stream draw")]
    public void CompilesFloat()
    {
        Generated("fraction = FRandom(0.5, 2.5);")
            .Should().Contain("ZRandom.FRandom(\"\", 0.5d, 2.5d)");
    }

    [Fact(DisplayName = "ZSharp compiles Random2 with its mask default")]
    public void CompilesRandom2()
    {
        Generated("counter = Random2(15);").Should().Contain("ZRandom.Random2(\"\", 15)");
        Generated("counter = Random2();").Should().Contain("ZRandom.Random2(\"\", 255)");
    }

    [Fact(DisplayName = "ZSharp compiles SetRandomSeed")]
    public void CompilesSeed()
    {
        Generated("SetRandomSeed(42);").Should().Contain("ZRandom.SetRandomSeed(\"\", 42)");
    }

    [Fact(DisplayName = "RandomPick returns one of the given values")]
    public void CompilesPick()
    {
        Generated("counter = RandomPick(1, 4, 9);")
            .Should().Contain("ZRandom.RandomPick(\"\", new object[] { (object)(1), (object)(4), (object)(9) })");
    }

    [Fact(DisplayName = "FRandomPick returns one of the given reals")]
    public void CompilesFloatPick()
    {
        Generated("fraction = FRandomPick(0.5, 2.5);")
            .Should().Contain("ZRandom.FRandomPick(\"\", new object[] { (object)(0.5d), (object)(2.5d) })");
    }

    [Fact(DisplayName = "The C spellings use the client streams")]
    public void CompilesClientStreams()
    {
        Generated("counter = CRandom(1, 6);").Should().Contain("ZRandom.CRandom(\"\", 1, 6)");
        Generated("counter = CRandomPick(1, 2);")
            .Should().Contain("ZRandom.CRandomPick(\"\", new object[] { (object)(1), (object)(2) })");
    }

    [Fact(DisplayName = "A picked value has to be a number")]
    public void RejectsNonNumericPick()
    {
        ShouldReject("counter = RandomPick(1, \"two\", 3);", "must be a number");
    }

    [Fact(DisplayName = "A stream suffix has to be a name")]
    public void RejectsStreamExpression()
    {
        ShouldReject("counter = Random[1](1, 6);", "takes a stream name");
    }

    [Fact(DisplayName = "A stream suffix is only valid on a random function")]
    public void RejectsStreamOnOtherNames()
    {
        ShouldReject("counter = Health[Loot](1, 6);", "cannot be called");
    }

    [Fact(DisplayName = "A script function of the same name wins over the intrinsic")]
    public void ScriptFunctionShadowsIntrinsic()
    {
        string source = GeneratedSource("""
            class ZsRandom : Actor
            {
                int Random(int min, int max) { return min + max; }
                override void Tick() { Health = Random(1, 6); }
            }
            """);

        // The class member was found first, which is the order the reference
        // resolves in: the intrinsic is a fallback, not an override.
        source.Should().NotContain("ZRandom.Random");
    }
}
