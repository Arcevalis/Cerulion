using System;
using System.Collections.Generic;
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
/// The on disk script cache. A cache problem must never stop scripts from
/// running, and a stale or corrupt entry must be recovered from.
/// </summary>
public class ZSharpCacheTests : IDisposable
{
    private const string Script = """
        class ZsImp : Actor
        {
            int counter;
            override void Tick() { counter = counter + 1; }
        }
        """;

    private readonly List<string> m_directories = [];

    private string NewCacheDirectory()
    {
        string path = Path.Combine(Path.GetTempPath(), "cerulion-zsharp-cache", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        m_directories.Add(path);
        return path;
    }

    public void Dispose()
    {
        foreach (string directory in m_directories)
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp directory is harmless.
            }
        }
    }

    private sealed class CountingBackend : IZSharpCompilerBackend
    {
        private readonly RoslynZSharpCompilerBackend m_inner = new();

        public int Calls { get; private set; }

        public string Name => m_inner.Name;

        public string Version => m_inner.Version;

        public ZSharpCompilationResult Compile(ZSharpCompilationRequest request)
        {
            Calls++;
            return m_inner.Compile(request);
        }
    }

    private static (ZSharpBoundTree Tree, ZSharpDiagnosticBag Diagnostics) Bind(string script)
    {
        var diagnostics = ZSharpTestHelper.NewDiagnostics();
        var tree = ZSharpTestHelper.BindSemantics(script, diagnostics);
        diagnostics.ErrorCount.Should().Be(0);
        return (tree, diagnostics);
    }

    private static ZSharpRuntime CompileWith(ZSharpCompiler compiler, ZSharpBoundTree tree,
        ZSharpDiagnosticBag diagnostics) => compiler.Compile(tree, diagnostics);

    [Fact(DisplayName = "ZSharp reuses a cached script assembly")]
    public void ReusesCachedAssembly()
    {
        string directory = NewCacheDirectory();
        var backend = new CountingBackend();

        for (int i = 0; i < 2; i++)
        {
            var (tree, diagnostics) = Bind(Script);
            var compiler = new ZSharpCompiler(backend, new ZSharpCompilationCache(directory));
            using var runtime = CompileWith(compiler, tree, diagnostics);
            runtime.HasExecution.Should().BeTrue();
        }

        backend.Calls.Should().Be(1, "the second compile must come from the cache");
        Directory.GetFiles(directory, "*.dll").Should().HaveCount(1);
        Directory.GetFiles(directory, "*.cs").Should().HaveCount(1);
    }

    [Fact(DisplayName = "ZSharp keeps generated source next to the cached assembly for debugging")]
    public void KeepsGeneratedSource()
    {
        string directory = NewCacheDirectory();
        var (tree, diagnostics) = Bind(Script);

        var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
            new ZSharpCompilationCache(directory));
        using var runtime = CompileWith(compiler, tree, diagnostics);
        runtime.HasExecution.Should().BeTrue();

        string source = Directory.GetFiles(directory, "*.cs").Single();
        File.ReadAllText(source).Should().Contain("class ZsClass0");
    }

    [Fact(DisplayName = "ZSharp recompiles after a corrupt cache entry")]
    public void RecompilesAfterCorruptEntry()
    {
        string directory = NewCacheDirectory();
        var backend = new CountingBackend();
        var (tree, diagnostics) = Bind(Script);

        var compiler = new ZSharpCompiler(backend, new ZSharpCompilationCache(directory));
        using (var first = CompileWith(compiler, tree, diagnostics))
        {
            first.HasExecution.Should().BeTrue();
        }

        string key = ZSharpCompilationCache.ComputeKey(tree.Sources, backend.Name, backend.Version,
            ZSharpCompiler.EngineVersion);
        File.WriteAllBytes(Path.Combine(directory, key + ".dll"), [1, 2, 3, 4]);

        var (secondTree, secondDiagnostics) = Bind(Script);
        var secondCompiler = new ZSharpCompiler(backend, new ZSharpCompilationCache(directory));
        using var runtime = CompileWith(secondCompiler, secondTree, secondDiagnostics);

        runtime.HasExecution.Should().BeTrue();
        backend.Calls.Should().Be(2, "a corrupt entry has to be recompiled");
    }

    [Fact(DisplayName = "ZSharp runs without the cache when the directory is unusable")]
    public void RunsWithoutUsableCache()
    {
        string blocked = Path.Combine(Path.GetTempPath(), "cerulion-zsharp-blocked-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocked, "not a directory");

        try
        {
            var (tree, diagnostics) = Bind(Script);
            var compiler = new ZSharpCompiler(new RoslynZSharpCompilerBackend(),
                new ZSharpCompilationCache(blocked));
            using var runtime = CompileWith(compiler, tree, diagnostics);

            runtime.HasExecution.Should().BeTrue();
            diagnostics.Diagnostics.Should().Contain(x => x.Code == ZSharpDiagnosticCode.CacheFailure);
        }
        finally
        {
            File.Delete(blocked);
        }
    }

    [Fact(DisplayName = "ZSharp cache keys depend on the sources and the backend version")]
    public void KeysDependOnInputs()
    {
        var (tree, _) = Bind(Script);
        var other = ZSharpTestHelper.BindSemantics(Script.Replace("counter + 1", "counter + 2"),
            ZSharpTestHelper.NewDiagnostics());

        string key = ZSharpCompilationCache.ComputeKey(tree.Sources, "roslyn", "1", "1.0.0");
        string sameKey = ZSharpCompilationCache.ComputeKey(tree.Sources, "roslyn", "1", "1.0.0");
        string otherSourceKey = ZSharpCompilationCache.ComputeKey(other.Sources, "roslyn", "1", "1.0.0");
        string otherVersionKey = ZSharpCompilationCache.ComputeKey(tree.Sources, "roslyn", "2", "1.0.0");
        string otherEngineKey = ZSharpCompilationCache.ComputeKey(tree.Sources, "roslyn", "1", "1.0.1");

        key.Should().Be(sameKey);
        key.Should().NotBe(otherSourceKey);
        key.Should().NotBe(otherVersionKey);
        key.Should().NotBe(otherEngineKey);
    }

    [Fact(DisplayName = "ZSharp cache keys include both module ids so a rebuild invalidates them")]
    public void KeysIncludeModuleIds()
    {
        // A development build keeps its assembly version between releases, so the
        // version alone would let it reuse an assembly compiled against an older
        // runtime and fault on a member that has moved. Both halves therefore carry
        // the module id of the assembly they are compiled against.
        ZSharpCompiler.EngineVersion.Should().EndWith(
            "/" + typeof(ZSharpCompiler).Assembly.ManifestModule.ModuleVersionId.ToString("N"));

        new RoslynZSharpCompilerBackend().Version.Should().EndWith(
            "/" + typeof(RoslynZSharpCompilerBackend).Assembly.ManifestModule.ModuleVersionId.ToString("N"));
    }

    [Fact(DisplayName = "ZSharp cache delete removes both files")]
    public void DeleteRemovesEntry()
    {
        string directory = NewCacheDirectory();
        var cache = new ZSharpCompilationCache(directory);

        cache.Write("abc", [1, 2, 3], "source");
        Directory.GetFiles(directory).Should().HaveCount(2);

        cache.Delete("abc");
        Directory.GetFiles(directory).Should().BeEmpty();
    }
}
