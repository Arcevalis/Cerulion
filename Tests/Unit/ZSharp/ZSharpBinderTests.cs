using System.Linq;
using Cerulion.Resources.Definitions.Decorate.States;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

public class ZSharpBinderTests
{
    [Fact(DisplayName = "ZScript binder produces actor definitions with properties and flags")]
    public void BindsPropertiesAndFlags()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                default
                {
                    Health 1000;
                    Radius 24;
                    Speed 12;
                    +SOLID
                    -FLOAT
                    SeeSound "imp/sight";
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        definitions.Should().HaveCount(1);

        var definition = definitions[0];
        definition.Name.Should().Be("ZsImp");
        definition.Parent.Should().Be("DoomImp");
        definition.Properties.Health.Should().Be(1000);
        definition.Properties.Radius.Should().Be(24);
        definition.Properties.Speed.Should().Be(12);
        definition.Properties.SeeSound.Should().Be("imp/sight");
        definition.Flags.Solid.Should().BeTrue();
        definition.Flags.Float.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript binder lowers states with labels, frames and actions")]
    public void BindsStates()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A 10 A_Look
                    POSS B 10 A_Chase
                    Loop
                Death:
                    POSS C 5
                    Stop
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var definition = definitions[0];

        definition.States.Labels["Spawn"].Should().Be(0);
        definition.States.Labels["Death"].Should().Be(2);
        definition.States.Frames.Should().HaveCount(3);

        definition.States.Frames[0].Sprite.Should().Be("POSS");
        definition.States.Frames[0].Ticks.Should().Be(10);
        definition.States.Frames[0].ActionFunction.Should().NotBeNull();
        definition.States.Frames[0].ActionFunction!.FunctionName.Should().Be("A_Look");
        definition.States.Frames[2].FlowControl!.Value.FlowType.Should().Be(ActorStateBranch.Stop);
    }

    [Fact(DisplayName = "ZScript binder resolves Super gotos against the declared parent")]
    public void BindsSuperGoto()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A 4
                    Goto Super::See
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var frame = definitions[0].States.Frames.Last();
        frame.FlowControl.Should().NotBeNull();
        frame.FlowControl!.Value.FlowType.Should().Be(ActorStateBranch.Goto);
        frame.FlowControl!.Value.Parent.Should().Be("DoomImp");
        frame.FlowControl!.Value.Label.Should().Be("See");
    }

    [Fact(DisplayName = "ZScript binder reports an unknown property without dropping the mod")]
    public void ReportsUnknownProperty()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                default
                {
                    Health 100;
                    TotallyNotAProperty 5;
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        Errors(diagnostics).Should().Contain(x => x.Code == ZSharpDiagnosticCode.DefinitionExpansionFailed);
        definitions.Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript binder lowers a class that uses inline state code")]
    public void LowersInlineStateCodeClass()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A 10 { A_Look(); }
                    Loop
                }
            }
            """, diagnostics), diagnostics);

        definitions.Should().HaveCount(1);
        definitions[0].Name.Should().Be("ZsImp");
        Errors(diagnostics).Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript binder drops a custom action function but keeps the frame")]
    public void DropsCustomActionFunction()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                states
                {
                Spawn:
                    POSS A 10 MyCustomAttack()
                    Loop
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        diagnostics.WarningCount.Should().BeGreaterThan(0);
        var frame = definitions[0].States.Frames[0];
        frame.Sprite.Should().Be("POSS");
        frame.ActionFunction.Should().BeNull();
    }

    private static System.Collections.Generic.IEnumerable<ZSharpDiagnostic> Errors(ZSharpDiagnosticBag bag) =>
        bag.WithSeverity(ZSharpSeverity.Error);
}
