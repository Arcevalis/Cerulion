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
using NLog;
using NLog.Config;
using NLog.Targets;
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

    /// <summary>
    /// One of a generated class's instance fields, in declaration order. The generated
    /// name is <c>F{slot}_{field}</c>, and the test scripts declare a single class.
    /// </summary>
    private static FieldInfo InstanceField(object behavior, int index) =>
        behavior.GetType().GetField($"F0_{index}",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;

    [Fact(DisplayName = "ZSharp resets a behavior's fields when the saved layout changed")]
    public void ResetsFieldsOnLayoutChange()
    {
        var (tree, diagnostics) = Bind("""
            class ZsLayout : Actor
            {
                int first;
                String second;
            }
            """);

        ulong savedSignature;
        byte[] state;

        using (ZSharpRuntime runtime = Load("", diagnostics, tree))
        {
            ZBehavior behavior = runtime.Create("ZsLayout", ZEntityRef.None)!;
            behavior.Initialize();

            InstanceField(behavior, 0).SetValue(behavior, 7);
            InstanceField(behavior, 1).SetValue(behavior, "seven");

            savedSignature = behavior.StateLayoutSignature;
            savedSignature.Should().NotBe(0, "the class saves two fields");
            state = behavior.SaveState();
        }

        // The same class name with the same number of fields and the two types
        // exchanged, so a positional read would put "seven" where an int belongs and
        // then run off the end of the blob. The initializers are not the defaults, so
        // the assertions below can only pass if the load ran the initializers and then
        // dropped the blob.
        var (changedTree, changedDiagnostics) = Bind("""
            class ZsLayout : Actor
            {
                String first = "fresh";
                int second = 42;
            }
            """);

        using ZSharpRuntime changed = Load("", changedDiagnostics, changedTree);
        ZBehavior reloaded = changed.Create("ZsLayout", ZEntityRef.None)!;
        reloaded.Initialize();

        reloaded.StateLayoutSignature.Should().NotBe(savedSignature);
        reloaded.LoadState(state);

        reloaded.IsFaulted.Should().BeFalse("a blob this class cannot read resets it instead of faulting it");
        InstanceField(reloaded, 0).GetValue(reloaded).Should().Be("fresh");
        InstanceField(reloaded, 1).GetValue(reloaded).Should().Be(42);

        reloaded.Tick();
        reloaded.IsFaulted.Should().BeFalse("the class keeps running with its initializer values");
    }

    [Fact(DisplayName = "ZSharp resets fields saved by an older state format")]
    public void ResetsOlderFormat()
    {
        var (tree, diagnostics) = Bind("""
            class ZsOldSaver : Actor
            {
                int counter;
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsOldSaver", ZEntityRef.None)!;
        behavior.Initialize();
        InstanceField(behavior, 0).GetValue(behavior).Should().Be(0);

        // Format version 1 is the envelope before the layout signature, and this body
        // would set the field if it were read.
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(1);
            writer.Write(99);
        }

        behavior.LoadState(stream.ToArray());

        behavior.IsFaulted.Should().BeFalse("an older envelope is a changed class, not a broken save");
        InstanceField(behavior, 0).GetValue(behavior).Should().Be(0, "the saved body was dropped with the envelope");
    }

    [Fact(DisplayName = "ZSharp faults a saved state whose body cannot be read")]
    public void FaultsTruncatedBody()
    {
        var (tree, diagnostics) = Bind("""
            class ZsShortSaver : Actor
            {
                int counter;
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);
        ZBehavior behavior = runtime.Create("ZsShortSaver", ZEntityRef.None)!;
        behavior.Initialize();

        // A valid envelope followed by one byte where an int belongs: the header is
        // current, so this is a broken file rather than a changed class.
        using MemoryStream stream = new();
        using (BinaryWriter writer = new(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(2);
            writer.Write(behavior.StateLayoutSignature);
            writer.Write((byte)3);
        }

        behavior.LoadState(stream.ToArray());

        behavior.IsFaulted.Should().BeTrue("a blob that cannot be read is a fault, not a layout change");
    }

    /// <summary>
    /// Collects the warnings <paramref name="action"/> logs. The configuration is global,
    /// so it is restored afterwards and the caller matches on the message it expects
    /// rather than counting every warning another test happens to write meanwhile.
    /// </summary>
    private static List<string> CaptureWarnings(Action action)
    {
        MemoryTarget target = new("zs-warnings") { Layout = "${message}" };
        LoggingConfiguration previous = LogManager.Configuration ?? new LoggingConfiguration();
        LoggingConfiguration config = new();
        config.AddTarget(target);
        config.AddRule(LogLevel.Warn, LogLevel.Fatal, target);
        LogManager.Configuration = config;

        try
        {
            action();
        }
        finally
        {
            LogManager.Configuration = previous;
        }

        return [.. target.Logs];
    }

    [Fact(DisplayName = "ZSharp reports a reset once per class and names the class")]
    public void ReportsResetOncePerClass()
    {
        var (tree, diagnostics) = Bind("""
            class ZsResetOnce : Actor
            {
                int counter;
            }
            """);

        using ZSharpRuntime runtime = Load("", diagnostics, tree);

        // Two instances of the same class, each loading a format this build does not
        // know: the second one must not repeat the warning.
        List<string> warnings = CaptureWarnings(() =>
        {
            for (int i = 0; i < 2; i++)
            {
                ZBehavior behavior = runtime.Create("ZsResetOnce", ZEntityRef.None)!;
                behavior.Initialize();
                behavior.LoadState([1, 0, 0, 0]);
                behavior.IsFaulted.Should().BeFalse();
            }
        });

        List<string> resets = [.. warnings.Where(x => x.Contains("ZS0022"))];
        resets.Should().HaveCount(1, "the reset is reported once per class, not once per entity");
        resets[0].Should().Contain("class 'ZsResetOnce'", "the message names the class, not the reason");
        resets[0].Should().Contain("incompatible script state format");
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
