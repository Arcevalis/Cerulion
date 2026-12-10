using System;
using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The save layout signature: which edits to a class's saved fields it notices, which
/// it deliberately ignores, and that the generated class publishes the value the binder
/// computed. No world and no save file is involved; the runtime side is in
/// <see cref="ZSharpRuntimeTests"/>.
/// </summary>
public class ZSharpSaveLayoutTests
{
    private const string ClassName = "ZsLayout";

    private static ZSharpBoundTree Bind(string zscript)
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpBoundTree tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, string.Join("\n", diagnostics.Diagnostics.Select(x => x.ToString())));
        return tree;
    }

    private static ZSharpBoundClass Bound(ZSharpBoundTree tree, string name) =>
        tree.Classes.Single(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static ulong Signature(string body) =>
        Bound(Bind($"class {ClassName} : Actor\n{{\n{body}\n}}"), ClassName).SaveLayoutSignature;

    [Fact(DisplayName = "ZScript save layout follows the saved fields")]
    public void FollowsTheSavedFields()
    {
        ulong baseline = Signature("int a;");
        baseline.Should().NotBe(0, "a class with a saved field has a layout");

        (string Body, string Why)[] edits =
        [
            ("int a; int b;", "a field was added"),
            ("int a; bool b;", "a field of another type was added"),
            ("", "the field was removed"),
            ("int b;", "the field was renamed"),
            ("String a;", "the field's type changed"),
            ("double a;", "the field's width changed"),
            ("Sector a;", "the field became a geometry handle"),
            ("Actor a;", "the field became an entity"),
            ("int b; int a;", "the fields were reordered")
        ];

        foreach ((string body, string why) in edits)
            Signature(body).Should().NotBe(baseline, $"the layout changed when {why}");
    }

    [Fact(DisplayName = "ZScript save layout tells apart types that save the same way")]
    public void DistinguishesDeclaredTypes()
    {
        // These pairs share a byte layout, so the blob cannot tell them apart: the
        // signature hashes the declared type, and a change between two of them is still
        // a change to the class's fields and resets them.
        (string Left, string Right)[] pairs =
        [
            ("String a;", "Name a;"),
            ("String a;", "TextureID a;"),
            ("TextureID a;", "Font a;"),
            ("int a;", "Color a;"),
            ("int a;", "uint a;"),
            ("Actor a;", "Sector a;")
        ];

        foreach ((string left, string right) in pairs)
            Signature(left).Should().NotBe(Signature(right), $"{left} and {right} are different field lists");
    }

    [Fact(DisplayName = "ZScript save layout ignores what a save does not carry")]
    public void IgnoresWhatASaveDoesNotCarry()
    {
        ulong baseline = Signature("int a;");

        // A method, a state code block, a static field and a default block property are
        // not part of the blob, so none of them may change the layout.
        Signature("""
            int a;
            override void Tick() { a = a + 1; }
            """).Should().Be(baseline, "a method is not saved");

        Signature("""
            int a;
            states
            {
            Spawn:
                0000 A 1 { a = 2; }
                Loop;
            }
            """).Should().Be(baseline, "an inline state code block is not saved");

        Signature("""
            int a;
            static int shared;
            """).Should().Be(baseline, "a static field belongs to the class, not the entity");

        Signature("""
            int a;
            default
            {
                Health 500;
            }
            """).Should().Be(baseline, "a default block property is not a script field");

        // The declaration order of the classes in the unit changes their generated slot
        // numbers, and a signature that followed those would change on a rebuild.
        string first = """
            class ZsAlpha : Actor { int a; }
            class ZsBeta : Actor { int b; }
            """;
        string second = """
            class ZsBeta : Actor { int b; }
            class ZsAlpha : Actor { int a; }
            """;

        Bound(Bind(first), "ZsAlpha").SaveLayoutSignature.Should()
            .Be(Bound(Bind(second), "ZsAlpha").SaveLayoutSignature, "a class's slot is not part of its layout")
            .And.NotBe(Bound(Bind(second), "ZsBeta").SaveLayoutSignature, "the class name is part of the layout");
    }

    [Fact(DisplayName = "ZScript save layout covers the generated bases")]
    public void CoversGeneratedBases()
    {
        ulong baseOnly = Bound(Bind("class ZsBase : Actor { int a; }"), "ZsBase").SaveLayoutSignature;
        baseOnly.Should().NotBe(0);

        ZSharpBoundTree derivedTree = Bind("""
            class ZsBase : Actor { int a; }
            class ZsDerived : ZsBase { int b; }
            """);

        ulong derived = Bound(derivedTree, "ZsDerived").SaveLayoutSignature;
        derived.Should().NotBe(baseOnly, "the derived class writes a field of its own");

        // A change to the base moves every derived class's blob, because the generated
        // writer chains base.SaveScriptState first.
        ZSharpBoundTree changedBase = Bind("""
            class ZsBase : Actor { int a; int c; }
            class ZsDerived : ZsBase { int b; }
            """);

        Bound(changedBase, "ZsDerived").SaveLayoutSignature.Should().NotBe(derived);

        // A subclass that declares nothing has no generated type of its own, so its
        // instances are base instances and it inherits the base's layout.
        ZSharpBoundTree childTree = Bind("""
            class ZsBase : Actor { int a; }
            class ZsChild : ZsBase { }
            """);

        ZSharpBoundClass child = Bound(childTree, "ZsChild");
        child.HasOwnBehavior.Should().BeFalse();
        child.BehaviorOwner.Should().BeSameAs(Bound(childTree, "ZsBase"));
        child.SaveLayoutSignature.Should().Be(0, "a class without a generated type publishes nothing");
    }

    [Fact(DisplayName = "ZSharp publishes the computed layout signature in the generated class")]
    public void PublishesTheSignature()
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpBoundTree tree = ZSharpTestHelper.BindSemantics("""
            class ZsLayout : Actor
            {
                int counter;
                String label;
                static int shared;
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);

        ulong signature = Bound(tree, ClassName).SaveLayoutSignature;
        signature.Should().NotBe(0);

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));

        string literal = signature.ToString("X16", System.Globalization.CultureInfo.InvariantCulture);
        result.GeneratedSource.Should().Contain($"public override ulong StateLayoutSignature => 0x{literal}UL;");

        // A class that saves no field publishes no signature at all, so it keeps the
        // zero default and its generated base's value.
        ZSharpCompilationResult noFields = Compile("""
            class ZsNoFields : Actor
            {
                static int shared;
                override void Tick() { shared = shared + 1; }
            }
            """);
        noFields.Success.Should().BeTrue(string.Join("\n", noFields.Diagnostics));
        noFields.GeneratedSource.Should().NotContain("StateLayoutSignature");
    }

    [Fact(DisplayName = "ZSharp still writes every savable field type the same way")]
    public void WritesEverySavableType()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsEveryType : Actor
            {
                bool flag;
                int number;
                uint count;
                float fraction;
                double precise;
                String text;
                Name tag;
                Vector3 where;
                Vector2 flat;
                Color tint;
                TextureID tex;
                Font font;
                Actor who;
                Sector sec;
                Line ln;
                Side sd;
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        string source = result.GeneratedSource!;

        // The write calls, in declaration order and with the generated field names.
        source.Should().Contain("writer.Write(F0_0);");                 // bool
        source.Should().Contain("writer.Write(F0_1);");                 // int
        source.Should().Contain("writer.Write(F0_2);");                 // uint
        source.Should().Contain("writer.Write(F0_3);");                 // float
        source.Should().Contain("writer.Write(F0_4);");                 // double
        source.Should().Contain("writer.Write(F0_5);");                 // String
        source.Should().Contain("writer.Write(F0_6);");                 // Name
        source.Should().Contain("ZScriptState.WriteVector(writer, F0_7);");
        source.Should().Contain("ZScriptState.WriteVector2(writer, F0_8);");
        source.Should().Contain("writer.Write(F0_9);");                 // Color
        source.Should().Contain("writer.Write(F0_10);");                // TextureID
        source.Should().Contain("writer.Write(F0_11);");                // Font
        source.Should().Contain("ZScriptState.WriteEntity(writer, F0_12);");
        source.Should().Contain("ZScriptState.WriteSector(writer, F0_13);");
        source.Should().Contain("ZScriptState.WriteLine(writer, F0_14);");
        source.Should().Contain("ZScriptState.WriteSide(writer, F0_15);");

        // And the reads, which are what a blob has to match.
        source.Should().Contain("F0_0 = reader.ReadBoolean();");
        source.Should().Contain("F0_1 = reader.ReadInt32();");
        source.Should().Contain("F0_2 = reader.ReadUInt32();");
        source.Should().Contain("F0_3 = reader.ReadSingle();");
        source.Should().Contain("F0_4 = reader.ReadDouble();");
        source.Should().Contain("F0_5 = reader.ReadString();");
        source.Should().Contain("F0_6 = reader.ReadString();");
        source.Should().Contain("F0_7 = ZScriptState.ReadVector(reader);");
        source.Should().Contain("F0_8 = ZScriptState.ReadVector2(reader);");
        source.Should().Contain("F0_9 = reader.ReadInt32();");
        source.Should().Contain("F0_10 = reader.ReadString();");
        source.Should().Contain("F0_11 = reader.ReadString();");
        source.Should().Contain("F0_12 = ZScriptState.ReadEntity(reader);");
        source.Should().Contain("F0_13 = ZScriptState.ReadSector(reader);");
        source.Should().Contain("F0_14 = ZScriptState.ReadLine(reader);");
        source.Should().Contain("F0_15 = ZScriptState.ReadSide(reader);");
    }

    private static ZSharpCompilationResult Compile(string zscript)
    {
        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpBoundTree tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, "the test script must type check before it is compiled");

        return new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
    }
}
