using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Shapes the binder accepts and the backend has to express correctly. Each one
/// ends in compiled code, because a generator that emits uncompilable C# loses
/// every behavior in the mod; the run time side is covered by the GameAction
/// tests.
/// </summary>
public class ZSharpRejectionTests
{
    private static ZSharpDiagnosticBag Bind(string zscript) =>
        Bind(zscript, out _);

    private static ZSharpDiagnosticBag Bind(string zscript, out ZSharpBoundTree tree)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        return diagnostics;
    }

    private static string Generated(string zscript)
    {
        ZSharpDiagnosticBag diagnostics = Bind(zscript, out ZSharpBoundTree tree);
        diagnostics.ErrorCount.Should().Be(0);

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        return result.GeneratedSource!;
    }

    private static void ShouldReject(string zscript, string message)
    {
        var diagnostics = Bind(zscript);

        diagnostics.Diagnostics.Should().Contain(
            x => x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains(message),
            $"'{message}' should be reported, got: {string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message))}");
    }

    [Fact(DisplayName = "ZScript rejects an instance call from a static function")]
    public void RejectsInstanceCallFromStatic()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                void Work() { }

                static void Run()
                {
                    Work();
                }
            }
            """, "cannot be called in a static function");
    }

    [Fact(DisplayName = "ZScript rejects super in a static function")]
    public void RejectsSuperFromStatic()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                static void Run()
                {
                    Super.Tick();
                }
            }
            """, "'super' cannot be used in a static function");
    }

    [Fact(DisplayName = "ZScript writes a script field reached through another object")]
    public void WritesCrossObjectField()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                int counter;

                void Bump(ZsImp other)
                {
                    other.counter = 1;
                }
            }
            """);

        // The write reaches the other entity's own behavior, cast to the class that
        // declares the field, instead of silently writing this entity's field.
        source.Should().Contain("ZNative.ScriptBehavior<ZsClass0>");
        source.Should().Contain(".F0_0 = 1;");
    }

    [Fact(DisplayName = "ZScript calls a script function on another object")]
    public void CallsCrossObjectFunction()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                int counter;

                void Bump() { counter = counter + 1; }

                void Run(ZsImp other)
                {
                    other.Bump();
                }
            }
            """);

        source.Should().Contain("ZNative.ScriptBehavior<ZsClass0>");
        source.Should().MatchRegex(@"\)\)\.M\d+_\d+\(\);");
    }

    [Fact(DisplayName = "ZScript rejects an override of Initialize")]
    public void RejectsInitializeOverride()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Initialize() { }
            }
            """, "cannot be overridden");
    }

    [Fact(DisplayName = "ZScript rejects a bare expression as a statement")]
    public void RejectsBareExpressionStatement()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    Health;
                }
            }
            """, "Only an assignment or a function call");
    }

    [Fact(DisplayName = "ZScript rejects a switch on a bool")]
    public void RejectsBoolSwitch()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    bool alive = Health > 0;
                    switch (alive)
                    {
                        case true:
                            Health = 1;
                            break;
                    }
                }
            }
            """, "Switch requires an integer");
    }

    [Fact(DisplayName = "ZScript rejects a bool case value on an int switch")]
    public void RejectsBoolCaseValue()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    switch (Health)
                    {
                        case true:
                            Health = 1;
                            break;
                    }
                }
            }
            """, "must be an integer constant");
    }

    [Fact(DisplayName = "ZScript rejects a fractional case value")]
    public void RejectsFractionalCase()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    switch (Health)
                    {
                        case 1.5:
                            Health = 1;
                            break;
                    }
                }
            }
            """, "must be an integer constant");
    }

    [Fact(DisplayName = "ZScript rejects a local declared from null")]
    public void RejectsNullLocal()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    let unknown = null;
                }
            }
            """, "cannot be declared from null");
    }

    [Fact(DisplayName = "ZScript rejects an unknown vector member")]
    public void RejectsUnknownVectorMember()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    Health = int(vel.Speed);
                }
            }
            """, "Vector3 has no member");
    }

    [Fact(DisplayName = "ZScript rejects a member access on a class that did not compile")]
    public void RejectsReferenceToUncompilableClass()
    {
        // The user class is declared first, so the class it reaches is still
        // unbound when the access is bound. Without the post binding check the
        // access keeps an empty generated name and the whole assembly fails to
        // compile, which stops every class in the mod instead of one.
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpBoundTree tree = ZSharpTestHelper.BindSemantics("""
            class ZsUser : Actor
            {
                void Poke(ZsBroken other) { other.value = 1; }
            }

            class ZsBroken : Actor
            {
                int value;

                override void Tick() { value = missingName; }
            }

            class ZsBystander : Actor
            {
                int ticks;

                override void Tick() { ticks = ticks + 1; }
            }
            """, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x => x.Message.Contains("did not compile"),
            string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message)));

        // The class that used the broken one stops too; the unrelated class runs.
        tree.Classes.Single(x => x.Name == "ZsUser").HasOwnBehavior.Should().BeFalse();
        tree.Classes.Single(x => x.Name == "ZsBroken").HasOwnBehavior.Should().BeFalse();
        tree.Classes.Single(x => x.Name == "ZsBystander").HasOwnBehavior.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript rejects an engine hook called on another object")]
    public void RejectsEngineHookOnAnotherObject()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                void Poke(Actor other) { other.Tick(); }
            }
            """, "cannot be called on another object");
    }

    [Fact(DisplayName = "ZScript accepts an engine hook called on self")]
    public void AcceptsEngineHookOnSelf()
    {
        var diagnostics = Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    self.Tick();
                    Super.Tick();
                }
            }
            """);

        diagnostics.ErrorCount.Should().Be(0,
            string.Join(" | ", diagnostics.Diagnostics.Select(x => x.Message)));
    }

    [Fact(DisplayName = "ZScript rejects a world hook override without the event argument")]
    public void RejectsWorldLoadedWithoutEvent()
    {
        // The hook takes a WorldEvent. Matching it loosely would accept an override
        // that the reference port rejects, so the arity is part of the signature.
        ShouldReject("""
            class ZsHandler : EventHandler
            {
                int loads;

                override void WorldLoaded() { loads = loads + 1; }
            }
            """, "does not match the signature it overrides");
    }

    [Fact(DisplayName = "ZScript reads a hex case value on a uint switch")]
    public void AcceptsWrappedUintCase()    {
        var diagnostics = Bind("""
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

        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript still reads native members through another object")]
    public void AcceptsNativeMemberThroughTarget()
    {
        var diagnostics = Bind("""
            class ZsImp : Actor
            {
                void Hurt(Actor other)
                {
                    other.Health = 5;
                    if (other.IsDead()) { other.A_Log("down"); }
                }

                override void Tick()
                {
                    Hurt(target);
                }
            }
            """);

        diagnostics.ErrorCount.Should().Be(0);
    }
}
