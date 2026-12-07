using System;
using System.Collections.Generic;
using System.Linq;
using Cerulion.Resources.Definitions.CVarInfo;
using Cerulion.ZSharp;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;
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
        result.GeneratedSource.Should().Contain("internal static int M0_1(");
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

    [Fact(DisplayName = "ZSharp writes an array element")]
    public void AssignsArrayElement()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    int values[] = { 10, 20 };
                    values[0] = 5;
                    values[1] += Health;
                    Health = values[0] + values[1];
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("[0] = 5");
    }

    [Fact(DisplayName = "ZSharp compiles a for loop with several declarators")]    public void CompilesForWithSeveralDeclarators()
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

    [Fact(DisplayName = "ZSharp binds invoker inside a state code block")]
    public void BindsInvokerInStateCode()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                states
                {
                Spawn:
                    0000 A 1
                    0000 B 1 { invoker.Health = 314; return true; }
                    Stop;
                }
            }
            """);

        // `invoker` is a real parameter of the generated block, so the write goes
        // through it rather than being rejected as an unknown name.
        source.Should().Contain("ZNative.Health(invoker, 314)");
    }

    [Fact(DisplayName = "ZSharp checks a class cast and drops one that cannot fail")]
    public void CompilesClassCast()
    {
        string source = Generated("""
            class ZsBase : Actor
            {
            }

            class ZsChild : ZsBase
            {
            }

            class ZsCaster : ZsBase
            {
                override void Tick()
                {
                    ZsChild child = ZsChild(self);
                    if (child)
                    {
                        Health = 1;
                    }

                    ZsBase up = ZsBase(self);
                    if (up)
                    {
                        Health = 2;
                    }
                }
            }
            """);

        // A downcast can fail, so it yields the null handle when the object is not
        // of that class. An upcast cannot fail, so the binder leaves it alone.
        source.Should().Contain("ZNative.CastAs(Self, \"ZsChild\")");
        source.Should().NotContain("ZNative.CastAs(Self, \"ZsBase\")");
    }

    [Fact(DisplayName = "ZSharp checks an as cast the same way as a class cast")]
    public void CompilesAsCast()
    {
        string source = Generated("""
            class ZsChild : Actor
            {
            }

            class ZsCaster : Actor
            {
                override void Tick()
                {
                    ZsChild other = self as ZsChild;
                    if (other)
                    {
                        Health = other.Health;
                    }
                }
            }
            """);

        // `as` is the same expression as the call form, so it gets the same check
        // instead of quietly keeping a handle that is not of the class.
        source.Should().Contain("ZNative.CastAs(Self, \"ZsChild\")");
    }

    [Fact(DisplayName = "ZSharp compiles an inline state code block")]
    public void CompilesStateCode()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                int counter;

                states
                {
                Spawn:
                    0000 A 1
                    0000 B 1 { counter = 42; return true; }
                    Stop;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("private bool StateCode_0(ZEntityRef invoker)");
        result.GeneratedSource.Should().Contain("protected override bool OnStateCode(int ordinal, ZEntityRef invoker)");
        result.GeneratedSource.Should().Contain("case 0:");
    }

    [Fact(DisplayName = "ZSharp emits the native action surface through ZNative")]
    public void EmitsNativeActions()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    A_SetSize(32, 56, false);
                    A_GiveInventory("ZsToken", 2);
                    A_TakeInventory("ZsToken");
                }
            }
            """);

        source.Should().Contain("ZNative.SetSize(Self,");
        source.Should().Contain("ZNative.GiveInventory(Self, \"ZsToken\", 2)");
        // The omitted amount comes from the declaration's default.
        source.Should().Contain("ZNative.TakeInventory(Self, \"ZsToken\", 1)");
    }

    [Fact(DisplayName = "ZSharp fills in constant parameter defaults")]
    public void EmitsParameterDefaults()
    {
        string source = Generated("""
            class ZsImp : Actor
            {
                static int Boost(int value, int extra = 3) { return value + extra; }
                override void Tick() { Health = Boost(4); }
            }
            """);

        source.Should().MatchRegex(@"M\d+_\d+\(4, 3\)");
    }

    [Fact(DisplayName = "ZSharp compiles an EventHandler with world hooks")]
    public void CompilesEventHandler()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsHandler : EventHandler
            {
                int counter;

                override void WorldTick() { counter = counter + 1; }

                override void WorldThingSpawned(WorldEvent e)
                {
                    if (e.Thing) { counter = counter + 2; }
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("public class ZsClass0 : ZEventHandler");
        result.GeneratedSource.Should().Contain("public ZsClass0()");
        result.GeneratedSource.Should().Contain("protected override void OnWorldTick()");
        result.GeneratedSource.Should().Contain("protected override void OnWorldThingSpawned(ZWorldEvent P0)");
    }

    [Fact(DisplayName = "ZSharp compiles the world load hooks with their event argument")]
    public void CompilesWorldLoadHooks()
    {
        // WorldLoaded and WorldUnloaded take the event struct, like every level
        // scoped hook except WorldTick. A mod that overrides them as the reference
        // port declares them has to match, and the event fields have to be
        // reachable through it.
        ZSharpCompilationResult result = Compile("""
            class ZsHandler : EventHandler
            {
                int loads;
                int unloads;
                bool fromSave;

                override void WorldLoaded(WorldEvent e)
                {
                    if (e.IsSaveGame) { fromSave = true; }
                    if (e.IsReopen) { loads = loads + 100; }
                    loads = loads + 1;
                }

                override void WorldUnloaded(WorldEvent e) { unloads = unloads + 1; }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("protected override void OnWorldLoaded(ZWorldEvent P0)");
        result.GeneratedSource.Should().Contain("protected override void OnWorldUnloaded(ZWorldEvent P0)");
        result.GeneratedSource.Should().Contain("P0.IsSaveGame");
        result.GeneratedSource.Should().Contain("P0.IsReopen");
    }

    [Fact(DisplayName = "ZSharp reads a field through an explicit object in a static function")]
    public void StaticFunctionReadsExplicitField()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsImp : Actor
            {
                int counter;

                static void Bump(ZsImp other)
                {
                    other.counter = other.counter + 1;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("ZNative.ScriptBehavior<ZsClass0>");
    }

    [Fact(DisplayName = "ZSharp compiles an EventHandler subclass")]
    public void CompilesEventHandlerSubclass()
    {
        ZSharpCompilationResult result = Compile("""
            class ZsBaseHandler : EventHandler
            {
                int counter;

                override void WorldTick() { counter = counter + 1; }
            }

            class ZsChildHandler : ZsBaseHandler
            {
                int ticks;

                override void WorldTick()
                {
                    Super.WorldTick();
                    ticks = ticks + 1;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("public class ZsClass1 : ZsClass0");
        result.GeneratedSource.Should().Contain("public ZsClass1()");
        result.GeneratedSource.Should().Contain("base.OnWorldTick()");
    }

    [Fact(DisplayName = "ZSharp compiles a Super call to the native handler hook")]
    public void CompilesHandlerSuperCall()
    {
        // The hook is declared on the native EventHandler, which is not an override
        // of a script function, so its generated name has to come from its own name.
        ZSharpCompilationResult result = Compile("""
            class ZsHandler : EventHandler
            {
                int counter;

                override void WorldTick()
                {
                    Super.WorldTick();
                    counter = counter + 1;
                }
            }
            """);

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("base.OnWorldTick()");
        result.GeneratedSource.Should().NotContain("base.(");
    }

    [Fact(DisplayName = "ZSharp increments a cvar and a Scale component")]
    public void IncrementsCVarAndScaleComponent()
    {
        // Neither is a C# variable: both are written through ZNative, so the
        // increment has to become the matching compound assignment.
        const string script = """
            class ZsImp : Actor
            {
                override void Tick()
                {
                    radiusdebugmode++;
                    zs_scale--;
                    Self.Scale.X--;
                    Self.Scale.Y++;
                }
            }
            """;

        Dictionary<string, CVarInfo> cvars = new(StringComparer.OrdinalIgnoreCase)
        {
            ["radiusdebugmode"] = new("radiusdebugmode", CVarValueType.Int, 0, 0, false, string.Empty, false, false,
                false, false),
            ["zs_scale"] = new("zs_scale", CVarValueType.Float, 0, 0, false, string.Empty, false, false, false,
                false)
        };

        ZSharpDiagnosticBag diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpScript parsed = ZSharpTestHelper.Parse(script, diagnostics);
        ZSharpBoundTree tree = new ZSharpSemanticBinder(diagnostics, null, cvars)
            .Bind(parsed, [new ZSharpSourceFile(ZSharpTestHelper.FileName, script)]);
        diagnostics.ErrorCount.Should().Be(0, string.Join("\n", diagnostics.Diagnostics.Select(x => x.ToString())));

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource.Should().Contain("ZNative.CVarSetInt(\"radiusdebugmode\"");
        result.GeneratedSource.Should().Contain("ZNative.CVarSetDouble(\"zs_scale\"");
        result.GeneratedSource.Should().Contain("ZNative.SetScaleComponent(Self, 0,");
        result.GeneratedSource.Should().Contain("ZNative.SetScaleComponent(Self, 1,");
    }

    [Fact(DisplayName = "ZSharp serializes an entity's script fields")]
    public void EmitsScriptState()    {
        string source = Generated("""
            class ZsSaver : Actor
            {
                int counter;
                bool flag;
                String label;
                Vector3 where;
                Actor who;
                static int shared;

                override void Tick() { counter = counter + 1; }
            }
            """);

        source.Should().Contain("protected override void SaveScriptState(System.IO.BinaryWriter writer)");
        source.Should().Contain("protected override void LoadScriptState(System.IO.BinaryReader reader)");
        source.Should().Contain("base.SaveScriptState(writer);");
        source.Should().Contain("base.LoadScriptState(reader);");

        // Every instance field is written and read in the same order, through the
        // helper for the types that are not a single primitive.
        source.Should().Contain("writer.Write(F0_0);");
        source.Should().Contain("F0_0 = reader.ReadInt32();");
        source.Should().Contain("F0_1 = reader.ReadBoolean();");
        source.Should().Contain("F0_2 = reader.ReadString();");
        source.Should().Contain("ZScriptState.WriteVector(writer, F0_3);");
        source.Should().Contain("F0_3 = ZScriptState.ReadVector(reader);");
        source.Should().Contain("ZScriptState.WriteEntity(writer, F0_4);");
        source.Should().Contain("F0_4 = ZScriptState.ReadEntity(reader);");

        // A static field belongs to the class, not the entity, so it is not saved.
        source.Should().NotContain("writer.Write(F0_5);");
    }
}
