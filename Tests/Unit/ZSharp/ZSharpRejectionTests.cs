using System.Linq;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Shapes the binder accepts in ZScript but the M1 backend cannot express. Each
/// one has to be reported instead of reaching the code generator, because a
/// generator that emits uncompilable C# loses every behavior in the mod.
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

    [Fact(DisplayName = "ZScript rejects a script field reached through another object")]
    public void RejectsCrossObjectField()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                int counter;

                void Bump(ZsImp other)
                {
                    other.counter = 1;
                }
            }
            """, "through another object");
    }

    [Fact(DisplayName = "ZScript rejects a script function called on another object")]
    public void RejectsCrossObjectCall()
    {
        ShouldReject("""
            class ZsImp : Actor
            {
                void Bump() { }

                void Run(ZsImp other)
                {
                    other.Bump();
                }
            }
            """, "on another object");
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

    [Fact(DisplayName = "ZScript reads a hex case value on a uint switch")]
    public void AcceptsWrappedUintCase()
    {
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
