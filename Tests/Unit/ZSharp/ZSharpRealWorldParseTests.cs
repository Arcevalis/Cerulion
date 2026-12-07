using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.ZSharp;

/// <summary>
/// Parses the scripts of a real mod (RadiusDebug) straight out of the test fixture.
/// This is the compatibility metric that catches a regression in the parts of the
/// language real mods actually use, without needing a world.
/// </summary>
public class ZSharpRealWorldParseTests
{
    private const string FixturePath = "Resources/realworld.zip";

    private const string ModEntry = "radiusdebug.pk3";

    private const string RootScript = "zscript.zc";

    private const string IncludedScript = "zscript/RadiusDebug/RadiusDebug.zc";

    private static Dictionary<string, string> ReadModScripts()
    {
        using ZipArchive outer = ZipFile.OpenRead(FixturePath);
        ZipArchiveEntry mod = outer.GetEntry(ModEntry) ?? throw new InvalidOperationException($"{ModEntry} is missing");
        using Stream modStream = mod.Open();
        using ZipArchive inner = new(modStream, ZipArchiveMode.Read);

        Dictionary<string, string> scripts = new(StringComparer.OrdinalIgnoreCase);

        foreach (ZipArchiveEntry entry in inner.Entries)
        {
            if (!entry.Name.EndsWith(".zc", StringComparison.OrdinalIgnoreCase) &&
                !entry.Name.Equals("ZSCRIPT", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            using StreamReader reader = new(entry.Open());
            scripts[entry.FullName.Replace('\\', '/')] = reader.ReadToEnd();
        }

        return scripts;
    }

    [Fact(DisplayName = "RadiusDebug scripts parse as one unit")]
    public void ParsesRealMod()
    {
        Dictionary<string, string> scripts = ReadModScripts();
        scripts.Should().ContainKey(RootScript);
        scripts.Should().ContainKey(IncludedScript);

        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse(scripts[RootScript], diagnostics, scripts);

        script.Sources.Should().HaveCount(2);
        script.Version.Should().Be("4.5.0");
        script.Classes.Select(x => x.Name).Should().BeEquivalentTo("RadiusDebug", "RadiusDebugMe", "RadiusDebugHandler");

        // The file has Windows line endings and starts with a long comment block.
        // Nothing here may be a lexical or structural error: the only diagnostics
        // allowed are the documented M1 limits.
        string[] structuralCodes =
        [
            ZSharpDiagnosticCode.LexicalError,
            ZSharpDiagnosticCode.UnexpectedToken,
            ZSharpDiagnosticCode.InvalidClassBody,
            ZSharpDiagnosticCode.DefinitionExpansionFailed,
            ZSharpDiagnosticCode.RecoveredMember
        ];

        diagnostics.Diagnostics.Should().NotContain(x => structuralCodes.Contains(x.Code));
    }

    [Fact(DisplayName = "RadiusDebug classes have the shape the engine expects")]
    public void ReadsRealModClasses()
    {
        Dictionary<string, string> scripts = ReadModScripts();
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var script = ZSharpTestHelper.Parse(scripts[RootScript], diagnostics, scripts);

        var dialog = script.ClassLookup["RadiusDebug"];
        dialog.ParentName.Should().Be("Actor");
        dialog.Fields.Should().HaveCount(1);
        dialog.Methods.Should().HaveCount(3);
        dialog.States.Should().NotBeNull();

        var spawn = dialog.States!.Elements.OfType<ZSharpStateFrame>().First();
        spawn.Sprite.Should().Be("0000");
        spawn.Frames.Should().Be("A");
        spawn.Tics.Should().Be("-1");
        spawn.FrameProperties.Should().Contain("Bright");

        // Inline state code parses into a block on the frame that owns it. The
        // block is what M2 binds and runs.
        var effect = script.ClassLookup["RadiusDebugMe"];
        effect.StateCodeCount.Should().Be(1);
        ZSharpStateFrame codeFrame = effect.States!.Elements.OfType<ZSharpStateFrame>().Single(f => f.Code != null);
        codeFrame.CodeIndex.Should().Be(0);
        codeFrame.Code!.Statements.Should().NotBeEmpty();
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.InlineStateCode);

        // The handler extends an engine class that is not an actor.
        script.ClassLookup["RadiusDebugHandler"].ParentName.Should().Be("EventHandler");
    }

    [Fact(DisplayName = "RadiusDebug parses every construct it uses")]
    public void ParsesEveryConstruct()
    {
        Dictionary<string, string> scripts = ReadModScripts();
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpTestHelper.Parse(scripts[RootScript], diagnostics, scripts);

        // The mod uses the runtime class check operator, a local array, a
        // CVARINFO global and inline state code. All of them parse; the binder and
        // code generator are covered by ZSharpRealWorldCompileTests.
        diagnostics.ErrorCount.Should().Be(0,
            string.Join("\n", diagnostics.Diagnostics.Select(x => x.ToString())));
        diagnostics.Diagnostics.Should().NotContain(x => x.Code == ZSharpDiagnosticCode.SemanticError);
    }
}
