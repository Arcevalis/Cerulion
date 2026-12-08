using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Loading a compiled script unit and running its behaviors. The entity handle is
/// invalid here on purpose: field writes go nowhere, but fault handling, budget
/// enforcement and the type identity of the generated class are all observable.
/// </summary>
public class ZSharpRuntimeTests
{
    private static (ZSharpBoundTree Tree, ZSharpDiagnosticBag Diagnostics) Bind(string zscript)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, "the test script must type check");
        return (tree, diagnostics);
    }

    private static ZSharpRuntime Load(string zscript, ZSharpDiagnosticBag diagnostics, ZSharpBoundTree tree,
        string? cacheDirectory = null)
    {
        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
            new ZSharpCompilationCache(cacheDirectory, enabled: cacheDirectory != null));

        return compiler.Compile(tree, diagnostics);
    }

    [Fact(DisplayName = "ZSharp loads a compiled unit and creates a behavior")]
    public void LoadsAndCreatesBehavior()
    {
        var (tree, diagnostics) = Bind("""
            class ZsImp : Actor
            {
                int counter;
                override void PostBeginPlay() { counter = 5; }
                override void Tick() { counter = counter + 1; }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);

        runtime.HasExecution.Should().BeTrue();
        runtime.BehaviorClassCount.Should().Be(1);
        runtime.Behaviors.Should().ContainKey("ZsImp");

        ZBehavior? behavior = runtime.Create("ZsImp", ZEntityRef.None);
        behavior.Should().NotBeNull();
        behavior!.ScriptClassName.Should().Be("ZsImp");
        behavior.IsFaulted.Should().BeFalse();

        behavior.Initialize();
        behavior.PostBeginPlay();
        behavior.Tick();
        behavior.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "ZSharp faults a behavior that throws instead of crashing")]
    public void FaultsOnException()
    {
        var (tree, diagnostics) = Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    int zero = 0;
                    Health = 10 / zero;
                }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsImp", ZEntityRef.None)!;

        behavior.Tick();
        behavior.IsFaulted.Should().BeTrue();

        // A faulted behavior stays inert, so a bad script cannot flood the log.
        behavior.Tick();
        behavior.IsFaulted.Should().BeTrue();
    }

    [Fact(DisplayName = "ZSharp stops a runaway script with the execution budget")]
    public void FaultsOnRunawayLoop()
    {
        var (tree, diagnostics) = Bind("""
            class ZsImp : Actor
            {
                override void Tick()
                {
                    while (true) { }
                }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsImp", ZEntityRef.None)!;

        behavior.Tick();
        behavior.IsFaulted.Should().BeTrue();
    }

    [Fact(DisplayName = "ZSharp disposes the load context")]
    public void DisposesLoadContext()
    {
        var (tree, diagnostics) = Bind("class ZsImp : Actor { override void Tick() { Health = 1; } }");

        ZSharpRuntime runtime = Load("", diagnostics, tree);
        runtime.HasExecution.Should().BeTrue();

        runtime.Dispose();
        runtime.HasExecution.Should().BeFalse();
        runtime.Create("ZsImp", ZEntityRef.None).Should().BeNull();
    }

    [Fact(DisplayName = "ZSharp reports execution as unavailable without a backend")]
    public void ReportsUnavailableWithoutBackend()
    {
        var (tree, diagnostics) = Bind("class ZsImp : Actor { override void Tick() { Health = 1; } }");

        var compiler = new ZSharpCompiler(null, ZSharpCompilationCache.Disabled);
        ZSharpRuntime runtime = compiler.Compile(tree, diagnostics);

        runtime.HasExecution.Should().BeFalse();
        diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.ExecutionUnavailable);
    }

    [Fact(DisplayName = "ZSharp skips compilation when nothing can execute")]
    public void SkipsCompilationWithoutCode()
    {
        var (tree, diagnostics) = Bind("""
            class ZsImp : DoomImp
            {
                default { Health 60; }
            }
            """);

        tree.HasExecutableCode.Should().BeFalse();

        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(), ZSharpCompilationCache.Disabled);
        ZSharpRuntime runtime = compiler.Compile(tree, diagnostics);

        runtime.HasExecution.Should().BeFalse();
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.ExecutionUnavailable);
    }

    [Fact(DisplayName = "ZSharp behavior types derive from ZBehavior in the engine assembly")]
    public void BehaviorTypeIsEngineType()
    {
        var (tree, diagnostics) = Bind("class ZsImp : Actor { int counter; }");

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        var info = runtime.Behaviors["ZsImp"];

        info.BehaviorType.BaseType.Should().Be(typeof(ZBehavior));
        typeof(ZBehavior).IsAssignableFrom(info.BehaviorType).Should().BeTrue();
    }

    [Fact(DisplayName = "ZSharp shares one generated type between memberless subclasses")]
    public void SharesTypeForMemberlessSubclass()
    {
        var (tree, diagnostics) = Bind("""
            class Parent : Actor { int counter; override void Tick() { counter = counter + 1; } }
            class Child : Parent { }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);

        runtime.BehaviorClassCount.Should().Be(1);
        runtime.Behaviors["Child"].BehaviorType.Should().BeSameAs(runtime.Behaviors["Parent"].BehaviorType);
    }

    [Fact(DisplayName = "ZSharp skips a class whose body failed to bind")]
    public void SkipsFailedClass()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class Good : Actor { int counter; override void Tick() { counter = counter + 1; } }
            class Bad : Actor { override void Tick() { missing = 1; } }
            """, diagnostics);

        diagnostics.ErrorCount.Should().BeGreaterThan(0);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);

        runtime.Behaviors.Should().ContainKey("Good");
        runtime.Behaviors.Should().NotContainKey("Bad");
    }

    [Fact(DisplayName = "ZSharp runs an inline state code block by its ordinal")]
    public void RunsStateCode()
    {
        var (tree, diagnostics) = Bind("""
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

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsImp", ZEntityRef.None)!;
        behavior.Should().NotBeNull();

        behavior.RunStateCode(0).Should().BeTrue();

        var field = behavior.GetType().GetField("F0_0", BindingFlags.Instance | BindingFlags.NonPublic);
        field.Should().NotBeNull();
        field!.GetValue(behavior).Should().Be(42);

        // An ordinal with no block is a no-op, not a fault.
        behavior.RunStateCode(99).Should().BeTrue();
        behavior.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "ZSharp state code can stop the frame with a false return")]
    public void StateCodeCanReturnFalse()
    {
        var (tree, diagnostics) = Bind("""
            class ZsImp : Actor
            {
                states
                {
                Spawn:
                    0000 A 1
                    0000 B 1 { return false; }
                    Stop;
                }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsImp", ZEntityRef.None)!;

        behavior.RunStateCode(0).Should().BeFalse();
    }

    [Fact(DisplayName = "ZSharp saves an unset string field as the empty string")]
    public void SavesUnsetStringField()
    {
        var (tree, diagnostics) = Bind("""
            class ZsSaver : Actor
            {
                String label;
                int counter;

                override void Tick() { counter = counter + 1; }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsSaver", ZEntityRef.None)!;
        behavior.Initialize();

        // A field that was never assigned defaults to the empty string, not null,
        // so the generated writer cannot throw on a null string.
        byte[] state = behavior.SaveState();
        state.Should().NotBeEmpty();

        behavior.LoadState(state);
        behavior.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "ZSharp creates an event handler and round trips its fields")]
    public void HandlerStateRoundTrips()
    {
        var (tree, diagnostics) = Bind("""
            class ZsHandler : EventHandler
            {
                int counter;
                override void WorldTick() { counter = counter + 1; }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        runtime.EventHandlers.Should().ContainKey("ZsHandler");
        runtime.Behaviors.Should().NotContainKey("ZsHandler");

        List<ZEventHandler> handlers = runtime.CreateEventHandlers();
        handlers.Should().HaveCount(1);

        ZEventHandler handler = handlers[0];
        handler.ScriptClassName.Should().Be("ZsHandler");
        handler.Initialize();
        handler.WorldTick();
        handler.WorldTick();

        FieldInfo counter = handler.GetType().GetField("F0_0",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
        counter.GetValue(handler).Should().Be(2);

        // A new instance starts from its initializers, then the saved blob wins.
        byte[] state = handler.SaveState();
        state.Should().NotBeEmpty();

        ZEventHandler restored = runtime.CreateEventHandlers()[0];
        restored.Initialize();
        counter.GetValue(restored).Should().Be(0);
        restored.LoadState(state);
        counter.GetValue(restored).Should().Be(2);

        restored.WorldTick();
        counter.GetValue(restored).Should().Be(3);
        restored.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "ZSharp gives the world hooks their event")]
    public void WorldHooksReceiveTheEvent()
    {
        var (tree, diagnostics) = Bind("""
            class ZsHandler : EventHandler
            {
                int loads;
                int saves;
                int unloads;

                override void WorldLoaded(WorldEvent e)
                {
                    loads = loads + 1;
                    if (e.IsSaveGame) { saves = saves + 1; }
                }

                override void WorldUnloaded(WorldEvent e) { unloads = unloads + 1; }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        List<ZEventHandler> handlers = runtime.CreateEventHandlers();
        handlers.Should().HaveCount(1);

        ZEventHandler handler = handlers[0];
        handler.Initialize();

        handler.WorldLoaded(new ZWorldEvent());
        handler.WorldLoaded(new ZWorldEvent { IsSaveGame = true });
        handler.WorldUnloaded(new ZWorldEvent());

        // Two loads, one of them from a save, and one unload. The handler is the
        // only class in the unit, so its fields are the F0_ ones in order.
        int Field(string name) => (int)handler.GetType()
            .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(handler)!;

        Field("F0_0").Should().Be(2);
        Field("F0_1").Should().Be(1);
        Field("F0_2").Should().Be(1);
        handler.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "ZSharp faults a behavior that reads past the end of an array")]
    public void ArrayIndexOutOfRangeFaults()    {
        var (tree, diagnostics) = Bind("""
            class ZsIndexer : Actor
            {
                override void Tick()
                {
                    int values[] = { 1, 2 };
                    Health = values[5];
                }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior? behavior = runtime.Create("ZsIndexer", ZEntityRef.None);
        behavior.Should().NotBeNull();

        behavior!.Tick();

        behavior.IsFaulted.Should().BeTrue("reading past the array has to fault instead of reading garbage");
    }

    [Fact(DisplayName = "ZSharp creates one event handler per generated class")]
    public void HandlerSubclassSharesOneInstance()
    {
        // A handler subclass with no members of its own has no generated class of
        // its own, so registering it as well would instantiate the same hooks twice
        // and save the same fields under two names.
        var (tree, diagnostics) = Bind("""
            class ZsHandler : EventHandler
            {
                int counter;
                override void WorldTick() { counter = counter + 1; }
            }

            class ZsChildHandler : ZsHandler
            {
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);

        runtime.EventHandlers.Keys.Should().BeEquivalentTo("ZsHandler");
        runtime.CreateEventHandlers().Should().ContainSingle();

        // The subclass still runs: it uses its base class's generated type.
        tree.Classes.Single(x => x.Name == "ZsChildHandler").HasBehavior.Should().BeTrue();
    }

    [Fact(DisplayName = "ZSharp runs a state block inherited from a generated base")]
    public void RunsInheritedStateCode()
    {
        var (tree, diagnostics) = Bind("""
            class ZsBase : Actor
            {
                int baseValue;

                states
                {
                Spawn:
                    0000 A 1 { baseValue = 11; }
                    Stop;
                }
            }

            class ZsDerived : ZsBase
            {
                int derivedValue;

                states
                {
                Spawn:
                    0000 A 1 { derivedValue = 22; }
                    Stop;
                }
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsDerived", ZEntityRef.None)!;

        // The base class owns ordinal 0 and the derived class owns 1. The derived
        // class declares its own blocks, so its dispatch has to chain to the base
        // class's generated type for an inherited frame.
        behavior.RunStateCode(0).Should().BeTrue();
        behavior.RunStateCode(1).Should().BeTrue();

        Type baseType = behavior.GetType().BaseType!;
        baseType.Name.Should().Be("ZsClass0");
        Field(behavior, baseType, "F0_0").Should().Be(11);
        Field(behavior, behavior.GetType(), "F1_0").Should().Be(22);
    }

    private static int Field(ZBehavior behavior, Type type, string name) =>
        (int)type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!
            .GetValue(behavior)!;
}
