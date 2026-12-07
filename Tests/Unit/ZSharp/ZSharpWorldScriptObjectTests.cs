using System;
using System.Linq;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Compiler;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
using Cerulion.World.Entities.Definition.States;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// The world level script object M2.5 generalizes out of the event handler, and the
/// class kind that decides which runtime base a generated class gets.
/// </summary>
public class ZSharpWorldScriptObjectTests
{
    private static ZSharpBoundClass Class(ZSharpBoundTree tree, string name) =>
        tree.Classes.Single(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    [Fact(DisplayName = "ZScript marks an event handler class and its subclasses")]
    public void MarksEventHandlerKind()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsHandler : EventHandler
            {
                override void WorldTick() { }
            }

            class ZsDerivedHandler : ZsHandler
            {
            }

            class ZsImp : Actor
            {
                override void Tick() { }
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        Class(tree, "ZsHandler").Info.Kind.Should().Be(ZSharpClassKind.EventHandler);
        Class(tree, "ZsDerivedHandler").Info.Kind.Should().Be(ZSharpClassKind.EventHandler);
        Class(tree, "ZsImp").Info.Kind.Should().Be(ZSharpClassKind.Actor);
        ZSharpNativeClasses.IsEventHandlerClass(Class(tree, "ZsDerivedHandler").Info).Should().BeTrue();
        ZSharpNativeClasses.IsEventHandlerClass(Class(tree, "ZsImp").Info).Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript marks a class with no parent as an actor")]
    public void DefaultsToActorKind()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsThing : Actor
            {
                int counter;
            }
            """, diagnostics);

        diagnostics.ErrorCount.Should().Be(0);
        Class(tree, "ZsThing").Info.Kind.Should().Be(ZSharpClassKind.Actor);
    }

    [Fact(DisplayName = "An event handler is a world script object")]
    public void EventHandlerIsWorldScriptObject()
    {
        typeof(ZWorldScriptObject).IsAssignableFrom(typeof(ZEventHandler)).Should().BeTrue();
        typeof(ZScriptHost).IsAssignableFrom(typeof(ZWorldScriptObject)).Should().BeTrue();
    }

    [Fact(DisplayName = "A generated event handler still initializes through the shared base")]
    public void GeneratedHandlerInitializes()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsHandler : EventHandler
            {
                int counter = 7;
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);

        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
            new ZSharpCompilationCache(null, enabled: false));

        using ZSharpRuntime runtime = compiler.Compile(tree, diagnostics);
        ZEventHandler handler = runtime.CreateEventHandlers()[0];

        handler.Initialize();
        handler.IsFaulted.Should().BeFalse();
        handler.ScriptClassName.Should().Be("ZsHandler");
    }

    // ── Parameterized frame actions ─────────────────────────────────────────

    [Fact(DisplayName = "An action without an argument taking form is dispatched the old way")]
    public void FindWithArgumentsReturnsNullForPlainActions()
    {
        EntityActionFunctions.FindWithArguments("A_Chase").Should().BeNull();
        EntityActionFunctions.FindWithArguments("no_such_action").Should().BeNull();
        EntityActionFunctions.FindWithArguments(null).Should().BeNull();

        // The zero argument delegate is untouched, so every existing action still
        // resolves.
        EntityActionFunctions.Find("A_Chase").Should().NotBeNull();
    }
}
