using System;
using System.IO;
using System.Linq;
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
}
