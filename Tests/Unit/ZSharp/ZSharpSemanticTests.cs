using System;
using System.Linq;
using System.Text;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Type checking and scope rules. These tests never compile or execute anything:
/// they assert that the typed tree is built and that bad code is reported
/// without throwing.
/// </summary>
public class ZSharpSemanticTests
{
    private static ZSharpBoundTree Bind(string zscript, ZSharpDiagnosticBag diagnostics,
        params string[] knownActors) => ZSharpTestHelper.BindSemantics(zscript, diagnostics, knownActors);

    private static ZSharpBoundClass Class(ZSharpBoundTree tree, string name) =>
        tree.Classes.Single(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static void ShouldHaveSemanticError(ZSharpDiagnosticBag diagnostics) =>
        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.SemanticError);

    private const string DeclareCounter = "int counter;";

    [Fact(DisplayName = "ZScript semantics bind a field and a Tick override")]
    public void BindsFieldAndTick()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsImp : DoomImp
            {
                int counter;
                override void Tick()
                {
                    counter = counter + 1;
                }
            }
            """, diagnostics, "DoomImp");

        diagnostics.ErrorCount.Should().Be(0);
        tree.HasExecutableCode.Should().BeTrue();
        var bound = Class(tree, "ZsImp");
        bound.HasOwnBehavior.Should().BeTrue();
        bound.Fields.Should().HaveCount(1);
        bound.Methods.Should().HaveCount(1);
        bound.Fields[0].Field.CodegenName.Should().Be("F0_0");
    }

    [Fact(DisplayName = "ZScript semantics resolve native self members")]
    public void ResolvesNativeSelfMembers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsImp : Actor
            {
                override void PostBeginPlay()
                {
                    self.health = 100;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var body = Class(tree, "ZsImp").Methods[0].Body;
        var statement = body.Statements[0].Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        var assignment = statement.Expression.Should().BeOfType<ZSharpBoundAssignment>().Subject;
        var field = assignment.Target.Should().BeOfType<ZSharpBoundFieldAccess>().Subject;
        field.Field.Native.Should().Be(ZSharpNativeField.Health);
    }

    [Fact(DisplayName = "ZScript semantics report an unknown name")]
    public void ReportsUnknownName()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("class ZsImp : Actor { override void Tick() { missing = 1; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
        tree.HasExecutableCode.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript semantics report an unknown member")]
    public void ReportsUnknownMember()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { override void Tick() { self.NoSuchField = 1; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "ZScript semantics check argument count and types")]
    public void ChecksArguments()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                int Add(int a, int b) { return a + b; }
                override void Tick()
                {
                    counter = Add(1);
                    counter = Add("x", 2);
                }
                int counter;
            }
            """, diagnostics);

        diagnostics.Diagnostics.Count(x => x.Code == ZSharpDiagnosticCode.SemanticError).Should().BeGreaterThanOrEqualTo(2);
    }

    [Fact(DisplayName = "ZScript semantics check return types")]
    public void ChecksReturns()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { int Value() { return \"text\"; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "ZScript semantics require a return on every path")]
    public void RequiresReturnOnEveryPath()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { int Value() { int x = 1; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "ZScript semantics accept an if else that both return")]
    public void AcceptsIfElseReturn()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                int Value(bool flag)
                {
                    if (flag) { return 1; } else { return 2; }
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript semantics reject break and continue outside loops")]
    public void RejectsStrayBreakAndContinue()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { override void Tick() { break; continue; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
        diagnostics.Diagnostics.Count(x => x.Code == ZSharpDiagnosticCode.SemanticError).Should().Be(2);
    }

    [Fact(DisplayName = "ZScript semantics reject a duplicate local but allow inner shadowing")]
    public void ScopingRules()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    int value = 1;
                    int value = 2;
                }
            }
            """, diagnostics);
        ShouldHaveSemanticError(diagnostics);

        var shadowDiagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    int value = 1;
                    { int value = 2; }
                }
            }
            """, shadowDiagnostics);
        shadowDiagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript semantics reject self in a static function")]
    public void RejectsSelfInStatic()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { static void Help() { self.health = 1; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "ZScript semantics enforce private access")]
    public void EnforcesPrivateAccess()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class Parent : Actor
            {
                private int secret;
                override void Tick() { secret = 1; }
            }

            class Child : Parent
            {
                override void Tick() { secret = 2; }
            }
            """, diagnostics);

        var errors = diagnostics.Diagnostics.Where(x => x.Code == ZSharpDiagnosticCode.SemanticError).ToList();
        errors.Should().HaveCount(1);
        errors[0].Message.Should().Contain("not accessible");
    }

    [Fact(DisplayName = "ZScript semantics validate overrides")]
    public void ValidatesOverrides()
    {
        var noBase = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { override void Nope() { } }", noBase);
        ShouldHaveSemanticError(noBase);

        var wrongSignature = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { override void Tick(int count) { } }", wrongSignature);
        ShouldHaveSemanticError(wrongSignature);

        var missingKeyword = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { void Tick() { } }", missingKeyword);
        ShouldHaveSemanticError(missingKeyword);
    }

    [Fact(DisplayName = "ZScript semantics accept a script virtual and its override")]
    public void AcceptsScriptVirtualOverride()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class Parent : Actor
            {
                virtual void Speak() { }
            }

            class Child : Parent
            {
                override void Speak() { }
                override void Tick() { Speak(); Super.Tick(); }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var child = Class(tree, "Child");
        child.HasOwnBehavior.Should().BeTrue();
        child.BehaviorBase!.Name.Should().Be("Parent");

        // The override keeps the base implementation's generated name so C#
        // virtual dispatch works.
        child.Methods.Single(x => x.Method.Name == "Speak").Method.CodegenName
            .Should().Be(Class(tree, "Parent").Methods[0].Method.CodegenName);
    }

    [Fact(DisplayName = "ZScript semantics resolve Super calls")]
    public void ResolvesSuperCalls()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("class ZsImp : Actor { override void Tick() { Super.Tick(); } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var statement = Class(tree, "ZsImp").Methods[0].Body.Statements[0]
            .Should().BeOfType<ZSharpBoundExpressionStatement>().Subject;
        statement.Expression.Should().BeOfType<ZSharpBoundMethodCall>().Which.IsSuperCall.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript semantics allow extending Actor directly")]
    public void ExtendsActorDirectly()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("class RadiusDebug : Actor { override void Tick() { health = health - 1; } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        Class(tree, "RadiusDebug").HasOwnBehavior.Should().BeTrue();
    }

    [Fact(DisplayName = "A class with an unknown parent keeps its definition but cannot execute")]
    public void UnknownParentIsNotExecutable()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("class MyClass : TotallyUnknownClass { override void Tick() { } }", diagnostics);

        tree.HasExecutableCode.Should().BeFalse();
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.SemanticError);
    }

    [Fact(DisplayName = "A class with a native function cannot execute")]
    public void NativeFunctionIsNotExecutable()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsImp : Actor
            {
                native int Points();
                override void Tick() { Points(); }
            }
            """, diagnostics);

        tree.HasExecutableCode.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript semantics treat an object as a condition")]
    public void ObjectTruthiness()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("class ZsImp : Actor { override void Tick() { if (target) { health = 1; } } }", diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var body = Class(tree, "ZsImp").Methods[0].Body;
        var @if = body.Statements[0].Should().BeOfType<ZSharpBoundIf>().Subject;
        @if.Condition.Should().BeOfType<ZSharpBoundTruthTest>();
    }

    [Fact(DisplayName = "ZScript semantics allow an assignment as a condition")]
    public void AssignmentAsCondition()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    Actor other;
                    if (other = target) { health = 1; }
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript semantics read class casts and numeric casts")]
    public void Casts()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    Actor other = Actor(self);
                    double height = double(health);
                    health = int(height);
                    other = null;
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);

        var bad = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { override void Tick() { Actor other = Actor(1); } }", bad);
        ShouldHaveSemanticError(bad);
    }

    [Fact(DisplayName = "ZScript semantics concatenate strings with .. and +")]
    public void Concatenation()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                string label;
                override void Tick()
                {
                    label = "a" .. 1;
                    label = "b" + "c";
                }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
    }

    [Fact(DisplayName = "ZScript semantics validate switch cases")]
    public void ValidatesSwitch()
    {
        var duplicate = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    switch (health)
                    {
                        case 1: break;
                        case 1: break;
                    }
                }
            }
            """, duplicate);
        duplicate.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.SemanticError &&
            x.Message.Contains("Duplicate"));

        var wrongType = ZSharpTestHelper.NewDiagnostics();
        Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    switch ("text") { case 1: break; }
                }
            }
            """, wrongType);
        ShouldHaveSemanticError(wrongType);
    }

    [Fact(DisplayName = "ZScript semantics reject writing to a read only native field")]
    public void ReadOnlyNativeField()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { override void Tick() { self.pos = self.pos; } }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "A DECORATE weapon parent exposes the weapon properties")]
    public void DecorateWeaponParentExposesWeaponProperties()
    {
        // Pistol is a DECORATE weapon, so a class extending it is a Weapon descendant
        // and reads the definition's properties the way the reference lets it.
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemanticsWithWeapons("""
            class ZsGun : Pistol
            {
                int ammo;

                override void PostBeginPlay()
                {
                    ammo = self.AmmoUse1 + self.MinSelAmmo1 + int(self.BobSpeed);
                }
            }
            """, diagnostics, ["Pistol"], ["Pistol"]);

        diagnostics.Diagnostics.Should().BeEmpty();
        tree.HasExecutableCode.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript semantics reject writing a weapon property")]
    public void WeaponPropertyIsReadOnly()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemanticsWithWeapons(
            "class ZsGun : Pistol { override void Tick() { self.AmmoUse1 = 2; } }", diagnostics,
            ["Pistol"], ["Pistol"]);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "A subclass without members reuses its parent behavior")]
    public void MemberlessSubclassReusesParentBehavior()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class Parent : Actor
            {
                int counter;
                override void Tick() { counter = counter + 1; }
            }

            class Child : Parent
            {
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        var parent = Class(tree, "Parent");
        var child = Class(tree, "Child");

        parent.HasOwnBehavior.Should().BeTrue();
        child.HasOwnBehavior.Should().BeFalse();
        child.BehaviorOwner.Should().BeSameAs(parent);
    }

    [Fact(DisplayName = "ZScript semantics report circular inheritance")]
    public void ReportsCircularInheritance()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("class A : B { } class B : A { }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
        tree.HasExecutableCode.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript semantics reject deeply nested statements instead of overflowing")]
    public void RejectsDeepStatementNesting()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        StringBuilder body = new();
        for (int i = 0; i < 200; i++)
            body.Append("if (true) { ");

        for (int i = 0; i < 200; i++)
            body.Append("} ");

        Bind("class ZsImp : Actor { override void Tick() { " + body + " } }", diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);
    }

    [Fact(DisplayName = "ZScript semantics report a function used as a value")]
    public void RejectsFunctionAsValue()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { int value = Tick; }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "ZScript semantics check field initializer types")]
    public void ChecksFieldInitializerTypes()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        Bind("class ZsImp : Actor { int counter = \"text\"; }", diagnostics);

        ShouldHaveSemanticError(diagnostics);
    }

    [Fact(DisplayName = "ZScript semantics keep the last duplicate class declaration")]
    public void KeepsLastDuplicateClass()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = Bind("""
            class ZsImp : Actor { int first; }
            class ZsImp : Actor { int second; }
            """, diagnostics);

        tree.Classes.Should().HaveCount(1);
        tree.Classes[0].Fields[0].Field.Name.Should().Be("second");
    }
}
