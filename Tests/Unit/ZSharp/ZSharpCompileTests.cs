using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The Roslyn backend: generated C# has to compile, and the output has to be
/// deterministic because the disk cache is keyed by it.
/// </summary>
public class ZSharpCompileTests
{
    private static ZSharpCompilationResult Compile(string zscript, params string[] knownActors)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics, knownActors);
        diagnostics.ErrorCount.Should().Be(0, "the test script must type check before it is compiled");

        return new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
    }

    private static string Generated(string zscript, params string[] knownActors)
    {
        ZSharpCompilationResult result = Compile(zscript, knownActors);
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    [Fact(DisplayName = "ZSharp compiles a Tick override to an assembly")]
    public void CompilesTickOverride()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                int counter;
                override void PostBeginPlay() { counter = 5; }
                override void Tick() { counter = counter + 1; Health = counter; }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.AssemblyBytes.Should().NotBeNull();
        result.AssemblyBytes!.Length.Should().BeGreaterThan(0);
        result.Diagnostics.Should().NotContain(x => x.Severity == ZSharpSeverity.Error);
    }

    [Fact(DisplayName = "ZSharp generated source is deterministic")]
    public void GeneratedSourceIsDeterministic()
    {
        const string script = """
            class ZsImp : Actor
            {
                int counter;
                override void Tick() { counter = counter + 1; }
            }
            """;

        Generated(script).Should().Be(Generated(script));
    }

    [Fact(DisplayName = "ZSharp generated source maps statements back to the script")]
    public void EmitsLineDirectives()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    Health = 1;
                }
            }
            """);

        source.Should().Contain("#line ");
        source.Should().Contain("zscript.zs");
        source.Should().Contain("class ZsClass0 : ZBehavior");
        source.Should().Contain("protected override void OnTick()");
    }

    [Fact(DisplayName = "ZSharp generated source escapes string literals")]
    public void EscapesStringLiterals()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                string label;
                override void Tick()
                {
                    label = "quote \" backslash \\ newline \n";
                }
            }
            """);

        source.Should().Contain("\\\"");
        source.Should().Contain("\\\\");
        source.Should().Contain("\\n");
    }

    [Fact(DisplayName = "ZSharp compiles a class hierarchy with Super calls")]
    public void CompilesInheritance()
    {
        ZSharpCompilationResult result = Compile("""
            class Parent : Actor
            {
                int counter;
                virtual void Speak() { counter = counter + 1; }
                override void Tick() { Speak(); }
            }

            class Child : Parent
            {
                int extra;
                override void Speak() { extra = extra + 1; Super.Speak(); }
                override void Tick() { Super.Tick(); }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("class ZsClass1 : ZsClass0");
        result.GeneratedSource.Should().Contain("base.M0_0()");
        result.GeneratedSource.Should().Contain("base.OnTick()");
    }

    [Fact(DisplayName = "ZSharp compiles loops, switch and locals")]
    public void CompilesStatements()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                int counter;
                int Compute(int limit)
                {
                    int total = 0;
                    for (int i = 0; i < limit; i++)
                    {
                        total = total + i;
                    }

                    while (total > 100) { total = total - 10; }

                    switch (total)
                    {
                        case 0: return 0;
                        case 1: break;
                        default: total = total + 1; break;
                    }

                    return total;
                }

                override void Tick() { counter = Compute(4); }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("for (int L");
        result.GeneratedSource.Should().Contain("switch (");
    }

    [Fact(DisplayName = "ZSharp compiles native members, names and logging")]
    public void CompilesNativeMembers()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                name state;
                override void Tick()
                {
                    if (state == "Idle") { Health = Health + 1; }
                    if (target) { A_Log("saw the player"); }
                    Angle = Angle + 1;
                    Vel = Pos;
                    Target = target;
                    Owner = self;
                    if (IsDead()) { Health = 0; }
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("ZSharpFormat.NameEquals(");
        result.GeneratedSource.Should().Contain(".Log(");
        result.GeneratedSource.Should().Contain(".IsValid");
    }

    [Fact(DisplayName = "ZSharp compiles unsigned, float and bool conversions")]
    public void CompilesConversions()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                float ratio;
                uint flags;
                bool ready;
                override void Tick()
                {
                    ratio = 1;
                    flags = uint(2);
                    ready = Health > 0;
                    Health = int(ratio);
                    ready = bool(flags);
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("((float)(1))");
        result.GeneratedSource.Should().Contain("((uint)(2))");
    }

    [Fact(DisplayName = "ZSharp reports an unusable assembly name instead of throwing")]
    public void ReportsUnusableAssemblyName()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(
            "class ZsImp : Actor { override void Tick() { Health = 1; } }", diagnostics);

        ZSharpCompilationResult result = new RoslynZSharpCompilerBackend()
            .Compile(new ZSharpCompilationRequest(tree, ""));

        result.Success.Should().BeFalse();
        result.Diagnostics.Should().NotBeEmpty();
    }

    [Fact(DisplayName = "ZSharp emits a class only for classes with members")]
    public void EmitsOnlyClassesWithBehavior()
    {
        string source = Generated("""
            class Parent : Actor { int counter; }
            class Child : Parent { }
            """);

        source.Should().Contain("class ZsClass0");
        source.Should().NotContain("class ZsClass1");
    }

    [Fact(DisplayName = "ZSharp compiles a static function and charges the static budget")]
    public void CompilesStaticFunction()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                static int total;

                static void Bump()
                {
                    total = total + 1;
                }

                static int Count()
                {
                    int sum = 0;
                    for (int i = 0; i < 4; i++)
                    {
                        sum = sum + i;
                    }

                    Bump();
                    return sum;
                }

                override void Tick()
                {
                    Health = 20 + Count();
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("protected static int M0_1(");
        result.GeneratedSource.Should().Contain("StepStaticBudget();");
    }

    [Fact(DisplayName = "ZSharp compiles writes to another entity's native fields")]
    public void CompilesNativeWritesThroughTarget()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                void Hurt(Actor other)
                {
                    other.Health = 5;
                    other.Health -= 10;
                    other.Health++;
                    other.Angle = 90;
                    other.Target = self;
                    if (other.Health > 0) { other.A_Log("still up"); }
                }

                override void Tick()
                {
                    Hurt(target);

                    // `target` is a property, so this is the shape that a plain
                    // property write cannot express (CS1612).
                    target.Health = 20;
                    target.Health -= 1;
                    target.Health++;
                    target.Angle = 45;
                    target.Owner = self;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("ZNative.Health(");
        result.GeneratedSource.Should().Contain("ZNative.Angle(");
        result.GeneratedSource.Should().Contain("ZNative.Target(");
        result.GeneratedSource.Should().Contain("ZNative.Owner(");

        // A write to a property result is what C# rejects (CS1612). Reading one is
        // fine, which is why the compound forms can read `Self.Target.Health`.
        result.GeneratedSource.Should().NotContain("Self.Target.Health =");
        result.GeneratedSource.Should().NotContain("Self.Target.Health++");
        result.GeneratedSource.Should().NotContain("Self.Target.Health -=");
    }

    [Fact(DisplayName = "ZSharp compiles vector members")]
    public void CompilesVectorMembers()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    double speed = vel.Length;
                    double squared = vel.LengthSquared;
                    if (vel.X > 0) { Health = 1; }
                    if (pos.Z > 0) { Health = 2; }
                    Health = int(speed + squared);
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain(".Vel.Length");
        result.GeneratedSource.Should().Contain(".Vel.X");
        result.GeneratedSource.Should().Contain(".Pos.Z");
    }

    [Fact(DisplayName = "ZSharp compiles a for loop with several declarators")]
    public void CompilesForWithSeveralDeclarators()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    int sum = 0;
                    for (int i = 0, j = 10; i < j; i++)
                    {
                        sum = sum + i;
                    }

                    Health = sum;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("for (int L1 = 0, L2 = 10;");
    }

    [Fact(DisplayName = "ZSharp compiles a switch with an empty final case")]
    public void CompilesEmptySwitchCase()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    switch (Health)
                    {
                        case 1:
                        case 2:
                            Health = 5;
                            break;
                        case 3:
                    }
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("case 3:");
    }

    [Fact(DisplayName = "ZSharp compiles a bool cast and a widening compound assignment")]
    public void CompilesBoolCastAndCompoundAssignment()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    bool alive = Health > 0;
                    int flag = int(alive);
                    double ratio = double(alive);
                    float speed = 1;
                    speed += 1.5;
                    if (flag > 0 && ratio > 0 && speed > 2) { Health = 10; }
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("? 1 : 0");
    }

    [Fact(DisplayName = "ZSharp compiles a constant past the int range")]
    public void CompilesWideConstant()
    {
        ZSharpCompilationResult result = Compile("""
            enum ZsBig
            {
                First = 2147483647,
                Second
            }

            class ZsImp : Actor
            {
                override void Tick()
                {
                    Health = ZsBig.Second;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("unchecked((int)2147483648)");
    }

    [Fact(DisplayName = "ZSharp compiles a name used where a string is expected")]
    public void CompilesNameAsString()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                name label = "DoomImp";
                string text;

                override void Tick()
                {
                    text = label;
                    A_Log(label);
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
    }

    [Fact(DisplayName = "ZSharp compiles a function whose loop always returns")]
    public void CompilesLoopThatAlwaysReturns()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                int First()
                {
                    while (true)
                    {
                        return 1;
                    }
                }

                override void Tick()
                {
                    Health = First();
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
    }

    [Fact(DisplayName = "ZSharp compiles a uint switch with a hex case value")]
    public void CompilesWrappedUintCase()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                uint flags;

                override void Tick()
                {
                    switch (flags)
                    {
                        case 0xFFFFFFFF:
                            Health = 1;
                            break;
                    }
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("case unchecked((uint)(-1)):");
    }
}
