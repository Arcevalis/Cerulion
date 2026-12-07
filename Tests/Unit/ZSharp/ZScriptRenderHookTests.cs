using System;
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
/// The <c>RenderUnderlay</c> / <c>RenderOverlay</c> frame hooks: they are recognized
/// as event handler hooks, they see the camera state, and they only draw while a
/// screen target is captured.
/// </summary>
public class ZScriptRenderHookTests
{
    private static ZEventHandler LoadHandler(string zscript, out ZSharpBoundTree tree)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, string.Join("\n", diagnostics.Diagnostics));

        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
            new ZSharpCompilationCache(null, enabled: false));
        using ZSharpRuntime runtime = compiler.Compile(tree, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, string.Join("\n", diagnostics.Diagnostics));

        return runtime.CreateEventHandlers()[0];
    }

    private static FieldInfo Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;

    [Fact(DisplayName = "ZScript generates the frame hooks as overrides")]
    public void GeneratesHookOverrides()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsHandler : EventHandler
            {
                override void RenderOverlay(RenderEvent e) { }
                override void RenderUnderlay(RenderEvent e) { }
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));

        result.GeneratedSource!.Should().Contain("protected override void OnRenderOverlay(ZRenderEvent P0)");
        result.GeneratedSource!.Should().Contain("protected override void OnRenderUnderlay(ZRenderEvent P0)");
    }

    [Fact(DisplayName = "ZScript reads the camera state from a render event")]
    public void ReadsRenderEvent()
    {
        ZEventHandler handler = LoadHandler("""
            class ZsHandler : EventHandler
            {
                int angle;
                int pitch;
                int frac;
                int hasCamera;
                override void RenderOverlay(RenderEvent e)
                {
                    angle = int(e.ViewAngle);
                    pitch = int(e.ViewPitch);
                    frac = int(e.FracTic);
                    hasCamera = e.Camera == null ? 0 : 1;
                }
            }
            """, out _);

        RecordingScreenTarget target = new();
        ZRenderFrame frame = new(new ZVec3(1, 2, 3), 90, -15, 0, 1.0, default);

        ZScreen.Begin(target, frame);
        try
        {
            handler.RenderOverlay(new ZRenderEvent { ViewAngle = 90, ViewPitch = -15, FracTic = 1.0 });
        }
        finally
        {
            ZScreen.End();
        }

        handler.IsFaulted.Should().BeFalse();
        Field(handler, "F0_0").GetValue(handler).Should().Be(90);
        Field(handler, "F0_1").GetValue(handler).Should().Be(-15);
        Field(handler, "F0_2").GetValue(handler).Should().Be(1);
        Field(handler, "F0_3").GetValue(handler).Should().Be(0);
    }

    [Fact(DisplayName = "ZScript draws from an overlay while a frame hook runs")]
    public void DrawsFromOverlay()
    {
        ZEventHandler handler = LoadHandler("""
            class ZsHandler : EventHandler
            {
                override void RenderOverlay(RenderEvent e)
                {
                    Screen.DrawLine(0, 0, 8, 8, Font.CR_WHITE, 255);
                }
            }
            """, out _);

        RecordingScreenTarget target = new();
        ZRenderFrame frame = new(ZVec3.Zero, 0, 0, 0, 0.5, default);

        ZScreen.Begin(target, frame);
        try
        {
            handler.RenderOverlay(new ZRenderEvent());
        }
        finally
        {
            ZScreen.End();
        }

        target.Calls.Should().Contain("Line 0,0-8,8");
    }

    [Fact(DisplayName = "ZScript drops an overlay draw when no frame hook is running")]
    public void DropsOverlayWithoutTarget()
    {
        ZEventHandler handler = LoadHandler("""
            class ZsHandler : EventHandler
            {
                override void RenderOverlay(RenderEvent e)
                {
                    Screen.DrawLine(0, 0, 8, 8, Font.CR_WHITE, 255);
                }
            }
            """, out _);

        // No target is captured, so the hook runs and its drawing is dropped. It must
        // not fault the handler, because the world calls these hooks every frame.
        handler.RenderOverlay(new ZRenderEvent());
        handler.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript reaches the base frame hook through Super")]
    public void SuperCallsBaseHook()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsHandler : EventHandler
            {
                override void RenderOverlay(RenderEvent e) { Super.RenderOverlay(e); }
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));

        result.GeneratedSource!.Should().Contain("base.OnRenderOverlay(P0)");
    }

    [Fact(DisplayName = "ZScript rejects a frame hook with the wrong signature")]
    public void RejectsWrongSignature()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemantics("""
            class ZsHandler : EventHandler
            {
                override void RenderOverlay() { }
            }
            """, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x =>
            x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains("does not match the signature"));
    }

    [Fact(DisplayName = "An abstract event handler is never instantiated")]
    public void SkipsAbstractHandlers()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsHandlerBase : EventHandler abstract
            {
                override void WorldTick() { }
            }

            class ZsHandler : ZsHandlerBase
            {
                override void WorldTick() { }
            }

            class ZsSharedBase abstract : EventHandler
            {
                override void WorldTick() { }
            }

            class ZsSharedChild : ZsSharedBase
            {
            }

            class ZsUnusedBase : EventHandler abstract
            {
                override void WorldTick() { }
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, string.Join("\n", diagnostics.Diagnostics));

        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
            new ZSharpCompilationCache(null, enabled: false));
        using ZSharpRuntime runtime = compiler.Compile(tree, diagnostics);
        diagnostics.ErrorCount.Should().Be(0, string.Join("\n", diagnostics.Diagnostics));

        // A handler that declares its own hooks runs under its own name. An abstract
        // one is replaced by the concrete subclass that shares its generated type, and
        // one with no such subclass does not run at all, because the reference only
        // ever creates a class a mod asked for by name.
        runtime.HasExecution.Should().BeTrue(string.Join("\n", diagnostics.Diagnostics));
        runtime.EventHandlers.Keys.Should().BeEquivalentTo("ZsHandler", "ZsSharedChild");
        runtime.CreateEventHandlers().Should().HaveCount(2);
    }
}
