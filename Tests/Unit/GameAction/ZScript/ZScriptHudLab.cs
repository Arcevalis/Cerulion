using System;
using System.Linq;
using System.Reflection;
using Cerulion.Render.Common.Enums;
using Cerulion.Resources.Definitions.CVarInfo;
using Cerulion.Resources.IWad;
using Cerulion.Tests.Unit.ZSharp;
using Cerulion.World;
using Cerulion.World.Impl.SinglePlayer;
using Cerulion.ZSharp;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.GameAction.ZScript;

/// <summary>
/// HudLab, the acceptance mod for the scripted HUD: a <c>BaseStatusBar</c> that owns
/// the bar, and an <c>EventHandler</c> that draws under and over it. It has to load
/// with no diagnostics and run its hooks against a real world.
/// </summary>
[Collection("GameActions")]
public class ZScriptHudLab
{
    private const string Resource = "Resources/hudlab.zip";

    private const string Mod = "hudlab.pk3";

    private static SinglePlayerWorld LoadWorld(string testKey) =>
        WorldAllocator.LoadMap(Resource, "box.WAD", "MAP01", testKey, _ => { }, IWadType.Doom2, cacheWorld: false,
            extraFiles: [Mod]);

    private static FieldInfo Field(object instance, string name) =>
        instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;

    [Fact(DisplayName = "HudLab's sources bind with no diagnostics")]
    public void BindsWithoutDiagnostics()
    {
        // The engine hands the binder the CVARINFO table the mod declares, because a
        // cvar is a global to a script. The test does the same so the shipped text is
        // checked against the same environment it runs in.
        var cvars = new System.Collections.Generic.Dictionary<string, CVarInfo>(
            StringComparer.OrdinalIgnoreCase)
        {
            ["hudlabmode"] = new("hudlabmode", CVarValueType.Int, 1, 0, false, string.Empty,
                isUser: false, isNoSave: false, isCheat: false, isLatch: false)
        };

        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpScript script = ZSharpTestHelper.Parse(ReadSource(), diagnostics);
        new ZSharpSemanticBinder(diagnostics, definitions: null, cvars: cvars)
            .Bind(script, [new ZSharpSourceFile(ZSharpTestHelper.FileName, ReadSource())]);

        diagnostics.ErrorCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics) + "\nHudLab must load with no ZSharp diagnostics");
        diagnostics.WarningCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics) + "\nHudLab must load with no ZSharp warnings");
    }

    /// <summary>Reads <c>zscript.zs</c> out of the packaged mod, so the test checks the shipped text.</summary>
    private static string ReadSource()
    {
        using var zip = new System.IO.Compression.ZipArchive(System.IO.File.OpenRead(Resource));
        var pk3 = zip.GetEntry(Mod) ?? throw new InvalidOperationException($"{Mod} is missing from {Resource}");
        using var pk3Stream = pk3.Open();
        using var pk3Archive = new System.IO.Compression.ZipArchive(pk3Stream);
        var entry = pk3Archive.GetEntry("zscript.zs")
                    ?? throw new InvalidOperationException("zscript.zs is missing from the mod");
        using var reader = new System.IO.StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    [Fact(DisplayName = "HudLab loads as a ZScript mod with no classes of its own")]
    public void Loads()
    {
        var world = LoadWorld(nameof(Loads));

        world.WorldState.Should().Be(WorldState.Normal);
        world.Player.Should().NotBeNull();

        var entries = world.ArchiveCollection.Definitions.ZScript;
        entries.Enabled.Should().BeTrue();
        entries.SourceCount.Should().Be(1);
        entries.ClassCount.Should().Be(0);

        // The cvar the mod declares is reachable, which is also its on/off switch.
        world.ArchiveCollection.CVars.Get("hudlabmode").Should().NotBeNull();
        world.ArchiveCollection.CVars.Get("hudlabmode")!.AsInt.Should().Be(1);
    }

    [Fact(DisplayName = "HudLab registers a status bar and an overlay handler")]
    public void RegistersHudObjects()
    {
        var world = LoadWorld(nameof(RegistersHudObjects));
        var runtime = world.ArchiveCollection.Definitions.ZScript.Runtime;

        runtime.HasExecution.Should().BeTrue();
        runtime.Behaviors.Should().BeEmpty();
        runtime.StatusBars.Keys.Should().BeEquivalentTo("HudLabBar");
        runtime.EventHandlers.Keys.Should().BeEquivalentTo("HudLabOverlay");

        // The mod lists its handler in ZMAPINFO, and only a listed class runs.
        world.MapInfo.EventHandlers.Should().Contain("HudLabOverlay");
        world.ScriptEventHandlers.Should().ContainSingle()
            .Which.ScriptClassName.Should().Be("HudLabOverlay");

        world.HasScriptStatusBar.Should().BeTrue();
        world.ScriptStatusBar!.ScriptClassName.Should().Be("HudLabBar");
        world.ScriptStatusBar.HasCustomDraw.Should().BeTrue();
        world.ScriptStatusBarReplacesNative.Should().BeTrue();
        world.ScriptStatusBar.CPlayer.Should().NotBeNull();
        world.ScriptStatusBar.CPlayer!.IsValid.Should().BeTrue();
        world.ScriptStatusBar.CPlayer.Health.Should().Be(world.Player.Health);
    }

    [Fact(DisplayName = "HudLab's status bar ticks with the world")]
    public void BarTicks()
    {
        var world = LoadWorld(nameof(BarTicks));
        ZStatusBar bar = world.ScriptStatusBar!;

        FieldInfo ticks = Field(bar, "F0_0");
        ticks.GetValue(bar).Should().Be(0);

        GameActions.TickWorld(world, 3);

        ticks.GetValue(bar).Should().Be(3);
        bar.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "HudLab's status bar draws through a captured screen target")]
    public void BarDraws()
    {
        var world = LoadWorld(nameof(BarDraws));
        RecordingScreenTarget target = new();

        ZRenderFrame frame = new(ZVec3.Zero, 90, 0, 0, 0.5, ZEntityRef.From(world.Player));
        world.DrawScriptStatusBar(target, frame, 0, 0.5);

        target.Calls.Should().Contain("FillRect", "the bar paints its panel");
        target.Calls.Should().Contain(x => x.StartsWith("Text HUDLAB", StringComparison.Ordinal));
        world.ScriptStatusBar!.IsFaulted.Should().BeFalse();
    }

    [Fact(DisplayName = "HudLab's overlay draws under and over the HUD")]
    public void OverlayDraws()
    {
        var world = LoadWorld(nameof(OverlayDraws));
        ZRenderFrame frame = new(ZVec3.Zero, 90, 0, 0, 0.5, ZEntityRef.From(world.Player));

        RecordingScreenTarget underlay = new();
        world.DrawScriptUnderlay(underlay, frame);
        underlay.Calls.Should().Contain(x => x.StartsWith("Line ", StringComparison.Ordinal));
        underlay.Calls.Should().Contain(x => x.StartsWith("Text UNDERLAY", StringComparison.Ordinal));

        // The text carries the angle the frame was given, so the whole path - the
        // render frame, the render event and the script's read of ViewAngle - is
        // checked rather than just "something was drawn".
        underlay.Calls.Should().Contain(x => x.Contains("ANGLE 90", StringComparison.Ordinal));

        RecordingScreenTarget overlay = new();
        world.DrawScriptOverlay(overlay, frame);
        overlay.Calls.Should().Contain("FillRect", "the overlay draws a frame");
        overlay.Calls.Should().Contain(x => x.StartsWith("Text OVERLAY", StringComparison.Ordinal));
    }

    [Fact(DisplayName = "HudLab draws nothing when its cvar is off")]
    public void DrawsNothingWhenDisabled()
    {
        var world = LoadWorld(nameof(DrawsNothingWhenDisabled));
        world.ArchiveCollection.CVars.Get("hudlabmode")!.SetInt(0);

        RecordingScreenTarget target = new();
        ZRenderFrame frame = new(ZVec3.Zero, 0, 0, 0, 0.5, ZEntityRef.From(world.Player));

        world.DrawScriptStatusBar(target, frame, 0, 0.5);
        world.DrawScriptUnderlay(target, frame);
        world.DrawScriptOverlay(target, frame);

        target.Calls.Should().BeEmpty();
    }
}
