using System.Collections.Generic;
using System.Linq;
using Cerulion.Resources.Definitions.Decorate;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Regression coverage for the defects found while hardening M0: hostile input
/// must never crash or flood, and content that cannot be expressed must be
/// reported rather than silently mangled.
/// </summary>
public class ZSharpHardeningTests
{
    [Fact(DisplayName = "ZScript rejects deeply nested expressions instead of overflowing the stack")]
    public void RejectsDeeplyNestedExpressions()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        string expression = new string('(', 5000) + "1" + new string(')', 5000);

        var script = ZSharpTestHelper.Parse($"const RESULT = {expression};", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.NonConstantExpression);
        script.ConstantLookup.Should().NotContainKey("RESULT");
    }

    [Fact(DisplayName = "ZScript rejects a long unary chain instead of overflowing the stack")]
    public void RejectsLongUnaryChains()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        string expression = string.Join(' ', Enumerable.Repeat("-", 5000)) + "1";

        var script = ZSharpTestHelper.Parse($"const RESULT = {expression};", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        script.ConstantLookup.Should().NotContainKey("RESULT");
    }

    [Fact(DisplayName = "ZScript caps the number of collected diagnostics")]
    public void CapsDiagnostics()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.Parse(new string('`', 5000), diagnostics);

        diagnostics.Diagnostics.Count.Should().BeLessThanOrEqualTo(250);
        diagnostics.SuppressedCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "ZScript round-trips quotes and backslashes in strings")]
    public void EscapesStringsWhenLowering()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                default
                {
                    Tag "say \"hi\" back\\slash";
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        definitions.Should().HaveCount(1);
        definitions[0].Properties.Tag.Should().Be("say \"hi\" back\\slash");
    }

    [Fact(DisplayName = "ZScript skips a class that uses a dotted state label")]
    public void SkipsDottedStateLabelClass()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("""
            class ZsImp : DoomImp
            {
                states
                {
                Death.Corpse:
                    POSS B 5
                    Stop
                }
            }
            """, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.UnsupportedConstruct);
        script.Classes[0].HasErrors.Should().BeTrue();

        // The label must be read as one label, not invented as "Corpse".
        var labels = script.Classes[0].States!.Elements.OfType<ZSharpStateLabel>().ToList();
        labels.Should().HaveCount(1);
        labels[0].Name.Should().Be("Death.Corpse");

        ZSharpTestHelper.Bind(script.Classes[0], diagnostics).Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript reports an unknown parent class")]
    public void ReportsUnknownParent()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindIntoStore("actor Actor { }",
            "class ZsOrphan : MissingClass { default { Health 1; } }", diagnostics);

        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.UnknownParent);
    }

    [Fact(DisplayName = "ZScript does not lower a handler subclass to an actor definition")]
    public void HandlerSubclassIsNotLowered()
    {
        // The subclass extends a handler, not Actor, so lowering it would register a
        // definition whose parent does not exist and warn about an unknown parent.
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        (List<ActorDefinition> definitions, _) = ZSharpTestHelper.BindIntoStore("actor Actor { }", """
            class ZsHandler : EventHandler
            {
                int counter;

                override void WorldTick() { counter = counter + 1; }
            }

            class ZsChildHandler : ZsHandler
            {
            }
            """, diagnostics);

        definitions.Should().BeEmpty();
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.UnknownParent);
        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript does not keep a prefix of a broken expression")]
    public void RejectsPartiallyParsedExpressions()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                default
                {
                    Speed 2 * unknownVariable;
                }
            }
            """, diagnostics);

        script.HasErrors.Should().BeTrue();
        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.NonConstantExpression);
        ZSharpTestHelper.Bind(script, diagnostics).Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript skips a class whose closing brace is missing")]
    public void SkipsUnclosedClass()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse(
            "class ZsImp : DoomImp { default { Health 100; } states { Spawn: POSS A 4 Loop }", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
        script.Classes.Should().HaveCount(1);
        script.Classes[0].HasErrors.Should().BeTrue();
        ZSharpTestHelper.Bind(script.Classes[0], diagnostics).Should().BeEmpty();
    }

    [Fact(DisplayName = "ZScript lowers negative property values and action arguments")]
    public void LowersNegativeNumbers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var definitions = ZSharpTestHelper.Bind(ZSharpTestHelper.ParseSingleClass("""
            class ZsImp : DoomImp
            {
                default
                {
                    Health -1;
                    Mass -5;
                }

                states
                {
                Spawn:
                    POSS A 4 A_Recoil(-2)
                    Loop
                }
            }
            """, diagnostics), diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var definition = definitions[0];
        definition.Properties.Health.Should().Be(-1);
        definition.Properties.Mass.Should().Be(-5.0);

        var action = definition.States.Frames[0].ActionFunction!;
        action.Args.Should().HaveCount(1);
        ((int)action.Args[0]).Should().Be(-2);
    }

    [Fact(DisplayName = "ZScript applies an include that appears inside a class body")]
    public void AppliesIncludeInsideClassBody()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Dictionary<string, string> includes = new()
        {
            ["extra.zs"] = "default { Health 77; }"
        };

        var script = ZSharpTestHelper.Parse(
            "class ZsImp : DoomImp { #include \"extra.zs\" }", diagnostics, includes);

        diagnostics.ErrorCount.Should().Be(0);
        script.Classes[0].DefaultEntries.Should().HaveCount(1);
        script.Classes[0].DefaultEntries[0].Name.Should().Be("Health");
    }

    [Fact(DisplayName = "ZScript reports a skipped member with its own diagnostic code")]
    public void ReportsRecoveredMembersSeparately()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse("class ZsImp : DoomImp { default { @ } }", diagnostics);

        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.RecoveredMember);
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.InvalidClassBody);
        script.Classes[0].HasErrors.Should().BeFalse();
        ZSharpTestHelper.Bind(script.Classes[0], diagnostics).Should().HaveCount(1);
    }
}
