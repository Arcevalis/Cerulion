using System;
using System.Linq;
using Cerulion.ZSharp;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The value and alias types M2.5 adds for the screen layer: <c>Vector2</c>,
/// <c>Color</c>, <c>TextureID</c> and <c>Font</c>, plus the engine constants,
/// globals and vararg calls that go with them.
/// </summary>
public class ZSharpValueTypeTests
{
    private static ZSharpBoundTree Bind(string zscript, ZSharpDiagnosticBag diagnostics,
        params string[] knownActors) => ZSharpTestHelper.BindSemantics(zscript, diagnostics, knownActors);

    private static ZSharpBoundClass Class(ZSharpBoundTree tree, string name) =>
        tree.Classes.Single(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string Generated(string zscript, params string[] knownActors)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics, knownActors);
        diagnostics.ErrorCount.Should().Be(0, "the test script must type check before it is compiled");

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    private static void ShouldReject(string zscript, string message)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind(zscript, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x =>
                x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains(message),
            $"'{message}' should be reported");
    }

    // ── Vector2 ─────────────────────────────────────────────────────────────

    [Fact(DisplayName = "ZScript binds a pair literal as a Vector2")]
    public void BindsPairLiteral()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void PostBeginPlay() { offset = (4, 9); }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        Class(tree, "ZsThing").Fields[0].Field.Type.Should().Be(ZSharpTypeInfo.Vector2);
    }

    [Fact(DisplayName = "ZScript generates a pair literal as a ZVec2")]
    public void GeneratesPairLiteral()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void PostBeginPlay() { offset = (4, 9); }
            }
            """);

        source.Should().Contain("new ZVec2(4.0d, 9.0d)");
    }

    [Fact(DisplayName = "ZScript still binds a triple literal as a Vector3")]
    public void BindsTripleLiteral()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                Vector3 spot;
                override void PostBeginPlay() { spot = (1, 2, 3); }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        Class(tree, "ZsThing").Fields[0].Field.Type.Should().Be(ZSharpTypeInfo.Vector3);
    }

    [Fact(DisplayName = "ZScript rejects a pair where a Vector3 is expected")]
    public void RejectsPairForVector3()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                Vector3 spot;
                override void PostBeginPlay() { spot = (1, 2); }
            }
            """, "Cannot assign 'Vector2' to 'Vector3'");
    }

    [Fact(DisplayName = "ZScript rejects a triple where a Vector2 is expected")]
    public void RejectsTripleForVector2()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void PostBeginPlay() { offset = (1, 2, 3); }
            }
            """, "Cannot assign 'Vector3' to 'Vector2'");
    }

    [Fact(DisplayName = "ZScript compares two Vector2 values")]
    public void ComparesVector2()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void Tick()
                {
                    if (offset == (0, 0))
                    {
                        Health = 1;
                    }
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var body = Class(tree, "ZsThing").Methods[0].Body;
        var statement = body.Statements[0].Should().BeOfType<ZSharpBoundIf>().Subject;
        var compare = statement.Condition.Should().BeOfType<ZSharpBoundBinary>().Subject;
        compare.Operator.Should().Be("==");
        compare.OperandType.Should().Be(ZSharpTypeInfo.Vector2);
    }

    [Fact(DisplayName = "ZScript generates a Vector2 comparison as a value comparison")]
    public void GeneratesVectorComparison()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void Tick()
                {
                    offset = (1, 2);
                    if (offset != (0, 0)) { Health = 1; }
                }
            }
            """);

        source.Should().Contain("new ZVec2(0.0d, 0.0d))");
        source.Should().Contain("!=");
    }

    [Fact(DisplayName = "ZScript rejects comparing a Vector2 with a Vector3")]
    public void RejectsMixedVectorComparison()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void Tick()
                {
                    if (offset == (0, 0, 0)) { Health = 1; }
                }
            }
            """, "Cannot compare 'Vector2' with 'Vector3'");
    }

    [Fact(DisplayName = "ZScript scales a Vector2 by a number")]
    public void ScalesVector2()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                Vector2 size;
                override void PostBeginPlay() { size = (1, 2) * 2; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var statement = Class(tree, "ZsThing").Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = statement.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        assignment.Value.Type.Should().Be(ZSharpTypeInfo.Vector2);
    }

    [Fact(DisplayName = "ZScript reads Vector2 components and rejects Z")]
    public void ReadsVector2Components()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsThing : Actor
            {
                Vector2 size;
                override void Tick()
                {
                    double w = size.X;
                    double h = size.Y;
                    double l = size.Length;
                    Health = 1;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);

        ShouldReject("""
            class ZsThing : Actor
            {
                Vector2 size;
                override void Tick() { double d = size.Z; }
            }
            """, "Vector2 has no member 'Z'");
    }

    [Fact(DisplayName = "ZScript builds a Vector2 through its constructor form")]
    public void BindsVector2Construction()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                Vector2 offset;
                override void PostBeginPlay() { offset = Vector2(3, 4); }
            }
            """);

        source.Should().Contain("new ZVec2(3.0d, 4.0d)");
    }

    // ── Color ───────────────────────────────────────────────────────────────

    [Fact(DisplayName = "ZScript packs a Color with an explicit alpha")]
    public void PacksColorWithAlpha()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                int tint;
                override void PostBeginPlay() { tint = Color(255, 128, 64, 32); }
            }
            """);

        source.Should().Contain("ZColors.Pack(255, 128, 64, 32)");
    }

    [Fact(DisplayName = "ZScript packs a three component Color")]
    public void PacksColorWithoutAlpha()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                int tint;
                override void PostBeginPlay() { tint = Color(128, 64, 32); }
            }
            """);

        source.Should().Contain("ZColors.Pack(128, 64, 32)");
    }

    [Fact(DisplayName = "ZScript accepts a Color where an int is expected")]
    public void ColorWidensToInt()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsThing : Actor
            {
                int tint;
                override void PostBeginPlay()
                {
                    Color color = Color(255, 1, 2, 3);
                    tint = color;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript rejects a Color component that is not an integer")]
    public void RejectsNonIntegerColorComponent()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                int tint;
                override void PostBeginPlay() { tint = Color(1, 2, "three"); }
            }
            """, "A color component must be an integer");
    }

    // ── TextureID and Font ──────────────────────────────────────────────────

    [Fact(DisplayName = "ZScript takes a string literal as a TextureID and a Font")]
    public void BindsTextAliases()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                TextureID icon;
                Font label;
                override void PostBeginPlay()
                {
                    icon = "HUDICON";
                    label = "SmallFont";
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var bound = Class(tree, "ZsThing");
        bound.Fields[0].Field.Type.Should().Be(ZSharpTypeInfo.TextureId);
        bound.Fields[1].Field.Type.Should().Be(ZSharpTypeInfo.Font);
    }

    [Fact(DisplayName = "ZScript generates a TextureID and a Font as a string")]
    public void GeneratesTextAliasesAsStrings()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                TextureID icon;
                override void PostBeginPlay() { icon = "HUDICON"; }
            }
            """);

        source.Should().Contain("internal string F0_0 = string.Empty;");
        source.Should().Contain("F0_0 = \"HUDICON\";");
    }

    [Fact(DisplayName = "ZScript rejects a number as a TextureID")]
    public void RejectsNumberAsTextureId()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                TextureID icon;
                override void PostBeginPlay() { icon = 5; }
            }
            """, "Cannot assign 'int' to 'TextureID'");
    }

    [Fact(DisplayName = "ZScript rejects a TextureID where a Font is expected")]
    public void RejectsTextureIdAsFont()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                TextureID icon;
                Font label;
                override void PostBeginPlay()
                {
                    icon = "HUDICON";
                    label = icon;
                }
            }
            """, "Cannot assign 'TextureID' to 'Font'");
    }

    [Fact(DisplayName = "ZScript compares a TextureID and a Font as text")]
    public void ComparesAliasesAsText()
    {
        // Both are strings at run time, so a mod's `if (icon == "HUDICON")` is a string
        // comparison. Rejecting it would fail a script the reference accepts, and both
        // operands reach the generated C# as `string`, so compare them there.
        string source = Generated("""
            class ZsThing : Actor
            {
                TextureID icon;
                Font label;
                bool same() { return icon == "HUDICON" && label != ""; }
                bool both(TextureID other) { return icon == other; }
            }
            """);

        // The proof is that the generated C# compiled: both operands are CLR strings
        // there, so an emitted comparison is a string comparison.
        source.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "ZScript compares a Color as the number it is")]
    public void ComparesColorAsNumber()
    {
        // Color is a packed int, so it compares with another colour and with a number.
        string source = Generated("""
            class ZsThing : Actor
            {
                Color tint;
                Color other;
                bool same() { return tint == other && tint != 0; }
            }
            """);

        // Color is a packed int at run time, so the comparison is an int comparison and
        // the generated C# compiling is the proof that both operands line up.
        source.Should().NotBeNullOrEmpty();
    }

    [Fact(DisplayName = "ZScript still rejects comparing unrelated value types")]
    public void RejectsMismatchedValueComparison()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                TextureID icon;
                bool same() { return icon == 1; }
            }
            """, "Cannot compare 'TextureID' with 'int'");
    }

    // ── Engine constants ────────────────────────────────────────────────────

    [Theory(DisplayName = "ZScript resolves an engine constant to the reference value")]
    [InlineData("DTA_Alpha", 1073746827L)]
    [InlineData("DTA_320x200", 1073746832L)]
    [InlineData("DTA_SrcWidth", 1073746877L)]
    [InlineData("TAG_USER", 1073741824L)]
    [InlineData("FSMode_Fit320x200", 1000L)]
    [InlineData("STYLE_Add", 7L)]
    public void ResolvesEngineConstant(string name, long expected)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind($$"""
            class ZsThing : Actor
            {
                int tag;
                override void PostBeginPlay() { tag = {{name}}; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var statement = Class(tree, "ZsThing").Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = statement.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        assignment.Value.Should().BeOfType<ZSharpBoundLiteral>()
            .Which.Integer.Should().Be(expected);
    }

    [Theory(DisplayName = "ZScript resolves a qualified native constant")]
    [InlineData("Font.CR_RED", 6L)]
    [InlineData("Font.CR_GREY", 2L)]
    [InlineData("TexMan.Type_MiscPatch", 8L)]
    [InlineData("TexMan.TYPE_Wall", 1L)]
    [InlineData("PSprite.WEAPON", 1L)]
    [InlineData("PSprite.FLASH", 1000L)]
    public void ResolvesQualifiedConstant(string expression, long expected)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind($$"""
            class ZsThing : Actor
            {
                int value;
                override void PostBeginPlay() { value = {{expression}}; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var statement = Class(tree, "ZsThing").Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = statement.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        assignment.Value.Should().BeOfType<ZSharpBoundLiteral>().Which.Integer.Should().Be(expected);
    }

    [Fact(DisplayName = "ZScript resolves a text colour constant to its escape sequence")]
    public void ResolvesTextColorConstant()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                string text;
                override void PostBeginPlay() { text = TEXTCOLOR_RED; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var statement = Class(tree, "ZsThing").Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = statement.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        assignment.Value.Should().BeOfType<ZSharpBoundLiteral>().Which.Text.Should().Be("\u001CG");
    }

    [Fact(DisplayName = "ZScript lets a declaration shadow an engine constant")]
    public void DeclarationShadowsEngineConstant()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            const DTA_Alpha = 7;
            class ZsThing : Actor
            {
                int tag;
                override void PostBeginPlay() { tag = DTA_Alpha; }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var statement = Class(tree, "ZsThing").Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = statement.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        assignment.Value.Should().BeOfType<ZSharpBoundLiteral>().Which.Integer.Should().Be(7);
    }

    [Fact(DisplayName = "ZScript reports a qualified constant on an unknown host as unknown")]
    public void ReportsUnknownQualifiedConstant()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                int tag;
                override void PostBeginPlay() { tag = DTA_NoSuchTag; }
            }
            """, "Unknown name 'DTA_NoSuchTag'");
    }

    // ── Engine globals ──────────────────────────────────────────────────────

    [Fact(DisplayName = "ZScript binds engine globals with their reference types")]
    public void BindsEngineGlobals()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsThing : Actor
            {
                int timer;
                Font label;
                bool networked;
                override void PostBeginPlay()
                {
                    timer = gametic + leveltime + consoleplayer;
                    label = smallfont;
                    networked = multiplayer || netgame;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var bound = Class(tree, "ZsThing");

        var timer = bound.Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = timer.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        assignment.Value.Type.Should().Be(ZSharpTypeInfo.Int);
        assignment.Value.ToString().Should().NotBeNull();

        var fontAssignment = bound.Methods[0].Body.Statements[1]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject
            .Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        fontAssignment.Value.Should().BeOfType<ZSharpBoundGlobal>().Which.Property.Should().Be("SmallFont");
    }

    [Fact(DisplayName = "ZScript generates an engine global as a ZGlobals read")]
    public void GeneratesEngineGlobal()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                int timer;
                override void PostBeginPlay() { timer = gametic; }
            }
            """);

        source.Should().Contain("ZGlobals.Gametic");
    }

    [Fact(DisplayName = "ZScript rejects an assignment to an engine global")]
    public void RejectsGlobalAssignment()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                override void PostBeginPlay() { gametic = 5; }
            }
            """, "Only a variable, a field or an array element can be assigned to");
    }

    // ── Vararg calls ────────────────────────────────────────────────────────

    [Fact(DisplayName = "ZScript boxes the arguments of a vararg native call")]
    public void BoxesVarArgCall()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                override void PostBeginPlay()
                {
                    Console.Printf("%d %s", health, "hp");
                }
            }
            """);

        source.Should().Contain("ZNative.Printf(\"%d %s\", new object[] { (object)(Self.Health), (object)(\"hp\") })");
    }

    [Fact(DisplayName = "ZScript accepts a vararg call with no extra arguments")]
    public void BoxesEmptyVarArgCall()
    {
        string source = Generated("""
            class ZsThing : Actor
            {
                override void PostBeginPlay() { Console.Printf("plain"); }
            }
            """);

        source.Should().Contain("ZNative.Printf(\"plain\", new object[] { })");
    }

    [Fact(DisplayName = "ZScript rejects an array as a vararg argument")]
    public void RejectsArrayVarArg()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                override void PostBeginPlay()
                {
                    int values[] = { 1, 2 };
                    Console.Printf("%d", values);
                }
            }
            """, "has no boxed form");
    }

    [Fact(DisplayName = "ZScript rejects a vararg call that is missing its fixed arguments")]
    public void RejectsShortVarArgCall()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                override void PostBeginPlay() { Console.Printf(); }
            }
            """, "expects at least 1 argument(s) but was given 0");
    }

    [Fact(DisplayName = "ZScript rejects a non string printf format")]
    public void RejectsNonStringPrintfFormat()
    {
        ShouldReject("""
            class ZsThing : Actor
            {
                override void PostBeginPlay() { Console.Printf(5); }
            }
            """, "Argument 1 of 'Console.Printf' is 'string' but got 'int'");
    }
}

/// <summary>
/// The M2.5 runtime value types, tested directly: they are plain structs and
/// helpers, so no world is needed.
/// </summary>
public class ZSharpValueRuntimeTests
{
    [Fact(DisplayName = "ZVec2 equality compares both components")]
    public void Vec2Equality()
    {
        (new ZVec2(1, 2) == new ZVec2(1, 2)).Should().BeTrue();
        (new ZVec2(1, 2) != new ZVec2(1, 3)).Should().BeTrue();
        (new ZVec2(1, 2) == new ZVec2(1, 3)).Should().BeFalse();
    }

    [Fact(DisplayName = "ZVec2 arithmetic follows the vector rules")]
    public void Vec2Arithmetic()
    {
        (new ZVec2(1, 2) + new ZVec2(3, 4)).Should().Be(new ZVec2(4, 6));
        (new ZVec2(3, 4) - new ZVec2(1, 1)).Should().Be(new ZVec2(2, 3));
        (new ZVec2(1, 2) * 2).Should().Be(new ZVec2(2, 4));
        (2 * new ZVec2(1, 2)).Should().Be(new ZVec2(2, 4));
        (new ZVec2(2, 4) / 2).Should().Be(new ZVec2(1, 2));
        new ZVec2(-3, 4).Length.Should().Be(5);
    }

    [Fact(DisplayName = "ZVec2 widens to a Vector3 with a zero Z")]
    public void Vec2Widens()
    {
        new ZVec2(2, 3).ToVec3().Should().Be(new ZVec3(2, 3, 0));
    }

    [Fact(DisplayName = "ZColors packs alpha first and clamps every component")]
    public void ColorsPack()
    {
        ZColors.Pack(255, 128, 64, 32).Should().Be(unchecked((int)0xFF804020));
        ZColors.Alpha(unchecked((int)0xFF804020)).Should().Be(255);
        ZColors.Red(unchecked((int)0xFF804020)).Should().Be(128);
        ZColors.Green(unchecked((int)0xFF804020)).Should().Be(64);
        ZColors.Blue(unchecked((int)0xFF804020)).Should().Be(32);

        ZColors.Pack(300, -5, 0, 0).Should().Be(unchecked((int)0xFF000000));
    }

    [Fact(DisplayName = "ZColors leaves alpha at zero when it is omitted")]
    public void ColorsOmittedAlpha()
    {
        // The reference's three argument form leaves alpha at 0 rather than 255.
        ZColors.Alpha(ZColors.Pack(128, 64, 32)).Should().Be(0);
        ZColors.Red(ZColors.Pack(128, 64, 32)).Should().Be(128);
    }

    [Fact(DisplayName = "ZVarArgs reads a flat tag list by slot")]
    public void VarArgsReads()
    {
        ZVarArgs args = new([1073746827, 0.5d, 1073746832, true]);

        args.Count.Should().Be(4);
        args.Int(0).Should().Be(1073746827);
        args.Double(1).Should().Be(0.5d);
        args.Bool(3).Should().BeTrue();
    }

    [Fact(DisplayName = "ZVarArgs finds a tag's value or reports it missing")]
    public void VarArgsFindsTag()
    {
        ZVarArgs args = new([1073746827, 0.5d, 1073746832, true]);

        args.IndexOfValue(1073746827).Should().Be(1);
        args.IndexOfValue(1073746832).Should().Be(3);
        args.IndexOfValue(1073749999).Should().Be(-1);
        args.Has(1073746832).Should().BeTrue();
        args.Has(1073749999).Should().BeFalse();
    }

    [Fact(DisplayName = "ZVarArgs reads a missing or mistyped value as the default")]
    public void VarArgsIsTotal()
    {
        ZVarArgs args = new(["text"]);

        args.Int(5).Should().Be(0);
        args.Double(5).Should().Be(0);
        args.Bool(5).Should().BeFalse();
        args.String(5).Should().BeEmpty();
        args.ValueAt(5).Should().BeNull();

        // A number where a string is read still yields the number's text.
        ZVarArgs numbers = new([42]);
        numbers.String(0).Should().Be("42");
        numbers.Int(0).Should().Be(42);

        ZVarArgs empty = ZVarArgs.Empty;
        empty.Count.Should().Be(0);
        empty.Int(0).Should().Be(0);
    }

    [Fact(DisplayName = "ZVarArgs reports whether a slot holds a number or a string")]
    public void VarArgsKindChecks()
    {
        ZVarArgs args = new([1, "two", null]);

        args.IsNumber(0).Should().BeTrue();
        args.IsNumber(1).Should().BeFalse();
        args.IsString(1).Should().BeTrue();
        args.IsString(2).Should().BeFalse();
    }
}
