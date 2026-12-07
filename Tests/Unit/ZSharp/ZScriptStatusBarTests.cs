using System;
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
/// The <c>BaseStatusBar</c> surface: the class is recognized, its type is
/// registered instead of an actor behavior, and its hooks run.
/// </summary>
public class ZScriptStatusBarTests
{
    private static ZSharpRuntime Load(string zscript, out ZSharpBoundTree tree)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        tree = ZSharpTestHelper.BindSemantics(zscript, diagnostics);
        diagnostics.ErrorCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics) + "\nthe test script must type check");

        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
            new ZSharpCompilationCache(null, enabled: false));

        ZSharpRuntime runtime = compiler.Compile(tree, diagnostics);
        diagnostics.ErrorCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics) + "\nthe test script must compile");
        runtime.HasExecution.Should().BeTrue();
        return runtime;
    }

    private static void ShouldReject(string zscript, string message)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.BindSemantics(zscript, diagnostics);

        diagnostics.Diagnostics.Should().Contain(x =>
                x.Code == ZSharpDiagnosticCode.SemanticError && x.Message.Contains(message),
            $"'{message}' should be reported");
    }

    [Fact(DisplayName = "ZScript registers a status bar instead of a behavior")]
    public void RegistersStatusBar()
    {
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                int counter;
                override void Init() { counter = 1; }
                override void Draw(int state, double TicFrac) { counter = state; }
            }
            """, out _);

        runtime.StatusBars.Should().ContainKey("ZsBar");
        runtime.Behaviors.Should().NotContainKey("ZsBar");
        runtime.EventHandlers.Should().NotContainKey("ZsBar");
        runtime.StatusBars["ZsBar"].HasCustomDraw.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript marks a bar without a Draw override as using the native bar")]
    public void BarWithoutDrawUsesNativeBar()
    {
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                override void Tick() { }
            }
            """, out _);

        runtime.StatusBars["ZsBar"].HasCustomDraw.Should().BeFalse();
    }

    [Fact(DisplayName = "ZScript treats an inherited Draw as owning the bar")]
    public void InheritedDrawOwnsBar()
    {
        // The generated subclass inherits its base's generated Draw override, so the
        // script does draw. Reporting HasCustomDraw false here would draw the engine's
        // bar underneath it.
        using ZSharpRuntime runtime = Load("""
            class ZsBase : BaseStatusBar
            {
                override void Draw(int state, double TicFrac) { }
            }
            class ZsBar : ZsBase
            {
                override void Tick() { }
            }
            """, out _);

        runtime.StatusBars["ZsBar"].HasCustomDraw.Should().BeTrue();
    }

    [Fact(DisplayName = "ZScript resolves a world class kind regardless of declaration order")]
    public void KindIgnoresDeclarationOrder()
    {
        // The parent is declared after the child, which is legal: the kind has to come
        // from the native root, not from a parent that is still unset when it is read.
        using ZSharpRuntime runtime = Load("""
            class ZsBar : ZsBase
            {
                override void Tick() { }
            }
            class ZsBase : BaseStatusBar
            {
                override void Draw(int state, double TicFrac) { }
            }
            """, out ZSharpBoundTree tree);

        tree.Classes.Single(x => x.Name == "ZsBar").Info.Kind.Should().Be(ZSharpClassKind.StatusBar);
        runtime.StatusBars.Should().ContainKey("ZsBar");
        runtime.Behaviors.Should().NotContainKey("ZsBar");
    }

    [Fact(DisplayName = "ZScript runs a bar's field and static initializers once")]
    public void RunsFieldInitializers()
    {
        // Field and static initializers are emitted into OnInitialize, which only
        // Initialize reaches. Init alone would leave a zero-initialized bar.
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                int top = 12;
                static int shared = 4;
                int seen;
                override void Init() { seen = top + shared; }
            }
            """, out _);

        ZStatusBar bar = runtime.CreateStatusBar()!;
        bar.Initialize();
        bar.Init();

        bar.IsFaulted.Should().BeFalse();
        Field(bar, "F0_0").GetValue(bar).Should().Be(12);
        Field(bar, "F0_2").GetValue(bar).Should().Be(16, "the initializer ran before Init");

        // Initializing twice must not reset what the bar has already built.
        Field(bar, "F0_0").SetValue(bar, 99);
        bar.Initialize();
        Field(bar, "F0_0").GetValue(bar).Should().Be(99);
    }

    [Fact(DisplayName = "ZScript creates the status bar and runs its hooks")]
    public void RunsStatusBarHooks()
    {
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                int ticks;
                int drawn;
                int top;
                override void Init() { ticks = 10; }
                override void Tick() { ticks = ticks + 1; }
                override void Draw(int state, double TicFrac) { drawn = state; }
                override int GetTopOfStatusBar() { top = 32; return 32; }
            }
            """, out _);

        ZStatusBar bar = runtime.CreateStatusBar()!;
        bar.ScriptClassName.Should().Be("ZsBar");
        bar.HasCustomDraw.Should().BeTrue();

        bar.Init();
        bar.Tick();
        bar.Tick();
        bar.Draw(1, 0.5);
        bar.GetTopOfStatusBar().Should().Be(32);
        bar.IsFaulted.Should().BeFalse();

        FieldInfo ticks = Field(bar, "F0_0");
        ticks.GetValue(bar).Should().Be(12);

        FieldInfo drawn = Field(bar, "F0_1");
        drawn.GetValue(bar).Should().Be(1);
    }

    [Fact(DisplayName = "ZScript attaches a player to the status bar")]
    public void AttachesPlayer()
    {
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                int attached;
                override void AttachToPlayer(PlayerInfo player) { attached = 1; }
            }
            """, out _);

        ZStatusBar bar = runtime.CreateStatusBar()!;
        bar.CPlayer.Should().BeNull();

        bar.AttachToPlayer(new ZPlayerInfo(null));
        bar.CPlayer.Should().NotBeNull();
        bar.CPlayer!.IsValid.Should().BeFalse();
        Field(bar, "F0_0").GetValue(bar).Should().Be(1);
    }

    [Fact(DisplayName = "ZScript reads the player surface from a status bar")]
    public void ReadsPlayerSurface()
    {
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                int health;
                int armor;
                int bodyValid;
                override void Draw(int state, double TicFrac)
                {
                    if (CPlayer != null)
                    {
                        health = CPlayer.health;
                        armor = CPlayer.armor;
                        bodyValid = CPlayer.mo == null ? 0 : 1;
                    }
                }
            }
            """, out _);

        ZStatusBar bar = runtime.CreateStatusBar()!;
        bar.AttachToPlayer(new ZPlayerInfo(null));
        bar.Draw(0, 0);
        bar.IsFaulted.Should().BeFalse();

        // A null player reads as zero rather than throwing, so a bar drawn before
        // the player exists still works.
        Field(bar, "F0_0").GetValue(bar).Should().Be(0);
        Field(bar, "F0_2").GetValue(bar).Should().Be(0);
    }

    [Fact(DisplayName = "ZScript picks the most derived of several status bars")]
    public void PicksMostDerivedBar()
    {
        using ZSharpRuntime runtime = Load("""
            class ZsBar : BaseStatusBar
            {
                override void Draw(int state, double TicFrac) { }
            }

            class ZsFancyBar : ZsBar
            {
                override void Draw(int state, double TicFrac) { }
            }
            """, out _);

        runtime.StatusBars.Should().HaveCount(2);
        runtime.StatusBars["ZsFancyBar"].Depth.Should().BeGreaterThan(runtime.StatusBars["ZsBar"].Depth);

        ZStatusBar bar = runtime.CreateStatusBar()!;
        bar.ScriptClassName.Should().Be("ZsFancyBar");
    }

    [Fact(DisplayName = "ZScript rejects self inside a status bar")]
    public void RejectsSelf()
    {
        ShouldReject("""
            class ZsBar : BaseStatusBar
            {
                override void Init() { self.health = 1; }
            }
            """, "'self' has no meaning in a status bar class");
    }

    [Fact(DisplayName = "ZScript reaches the base status bar implementation through Super")]
    public void SuperCallsBase()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsBar : BaseStatusBar
            {
                override void Draw(int state, double TicFrac) { Super.Draw(state, TicFrac); }
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.GeneratedSource!.Should().Contain("base.OnDraw(P0, P1)");
    }

    [Fact(DisplayName = "ZScript generates a status bar class from ZStatusBar")]
    public void GeneratesStatusBarBase()
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics("""
            class ZsBar : BaseStatusBar
            {
                override void Draw(int state, double TicFrac) { }
            }
            """, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);

        ZSharpCompilationResult result =
            new RoslynZSharpCompilerBackend().Compile(new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.Test"));
        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));

        result.GeneratedSource!.Should().Contain("public class ZsClass0 : ZStatusBar");
        result.GeneratedSource!.Should().Contain("protected override void OnDraw(int P0, double P1)");
    }

    [Fact(DisplayName = "ZScript rejects calling a status bar hook on another object")]
    public void RejectsForeignHookCall()
    {
        ShouldReject("""
            class ZsBar : BaseStatusBar
            {
                PlayerInfo other;
                override void Init() { other.mo.Tick(); }
            }
            """, "The engine hook 'Tick' cannot be called on another object");
    }

    [Fact(DisplayName = "ZScript rejects a status bar member it does not declare")]
    public void RejectsUnknownMember()
    {
        ShouldReject("""
            class ZsBar : BaseStatusBar
            {
                override void Init() { missing = 1; }
            }
            """, "Unknown name 'missing'");
    }

    private static FieldInfo Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
}
