using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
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
/// The full frontend on a real mod's script: parse, lower, type check and
/// compile. This is the compatibility metric that has to stay at zero errors,
/// because the mod is what the runtime surface exists for.
/// </summary>
public class ZSharpRealWorldCompileTests
{
    private const string FixturePath = "Resources/realworld.zip";

    private const string ModEntry = "radiusdebug.pk3";

    private const string RootScript = "zscript.zc";

    private const string IncludedScript = "zscript/RadiusDebug/RadiusDebug.zc";

    /// <summary>Engine classes the mod names but no script declares.</summary>
    private static readonly string[] KnownActors =
    [
        "Inventory", "CustomInventory", "PlayerPawn", "DoomPlayer", "DoomImp", "Zombieman", "ShotgunGuy", "Imp"
    ];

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

    private static readonly Dictionary<string, CVarInfo> CVars = new(StringComparer.OrdinalIgnoreCase)
    {
        ["radiusdebugmode"] = new("radiusdebugmode", CVarValueType.Int, 0, 0, false, string.Empty, false, false,
            false, false),
        ["compat_nopassover"] = new("compat_nopassover", CVarValueType.Bool, 0, 0, false, string.Empty, false, false,
            false, false)
    };

    private static ZSharpBoundTree Bind(out ZSharpDiagnosticBag diagnostics)
    {
        Dictionary<string, string> scripts = ReadModScripts();
        diagnostics = ZSharpTestHelper.NewDiagnostics();
        ZSharpScript script = ZSharpTestHelper.Parse(scripts[RootScript], diagnostics, scripts);

        return new ZSharpSemanticBinder(diagnostics, new KnownActorsSink(), CVars)
            .Bind(script, [new ZSharpSourceFile(IncludedScript, scripts[IncludedScript])]);
    }

    private static string Describe(ZSharpDiagnosticBag diagnostics) =>
        string.Join("\n", diagnostics.Diagnostics.Select(x => x.ToString()));

    [Fact(DisplayName = "RadiusDebug type checks without an error")]
    public void BindsWithoutErrors()
    {
        Bind(out ZSharpDiagnosticBag diagnostics);

        diagnostics.ErrorCount.Should().Be(0, Describe(diagnostics));
    }

    [Fact(DisplayName = "RadiusDebug compiles to an assembly with a behavior for every script class")]
    public void Compiles()
    {
        ZSharpBoundTree tree = Bind(out ZSharpDiagnosticBag diagnostics);
        diagnostics.ErrorCount.Should().Be(0, Describe(diagnostics));

        var result = new RoslynZSharpCompilerBackend().Compile(
            new ZSharpCompilationRequest(tree, "Cerulion.ZSharp.RealWorld"));

        result.Success.Should().BeTrue(string.Join("\n", result.Diagnostics));
        result.AssemblyBytes.Should().NotBeNull();
        tree.Classes.Should().HaveCount(3);
        tree.Classes.Should().OnlyContain(x => x.HasOwnBehavior);
    }

    private sealed class KnownActorsSink : Cerulion.ZSharp.Binding.IDefinitionSink
    {
        public void Add(Cerulion.Resources.Definitions.Decorate.ActorDefinition definition)
        {
        }

        public bool Contains(string className) =>
            KnownActors.Contains(className, StringComparer.OrdinalIgnoreCase);
    }
}
