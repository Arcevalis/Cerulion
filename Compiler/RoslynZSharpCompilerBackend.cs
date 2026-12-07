using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Diagnostics;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace Cerulion.ZSharp.Compiler;

/// <summary>
/// Compiles generated C# with Roslyn into an in-memory assembly. This is the only
/// implementation of <see cref="IZSharpCompilerBackend"/> in the build, and the
/// only place that depends on a compiler.
/// </summary>
public sealed class RoslynZSharpCompilerBackend : IZSharpCompilerBackend
{
    /// <summary>
    /// Bump whenever generated code or the emitted shape changes: the disk cache
    /// key includes it, so stale assemblies are never reused.
    /// </summary>
    private const string BackendVersion = "4";

    /// <summary>
    /// The version that identifies this backend in the cache key: the manual
    /// constant plus the module id of this assembly, which changes on every rebuild.
    /// A development build between releases keeps the same assembly version, so the
    /// constant alone would let it load an assembly compiled against an older
    /// backend and fault the script on a member that has moved.
    /// </summary>
    private static readonly string FullVersion =
        $"{BackendVersion}/{typeof(RoslynZSharpCompilerBackend).Assembly.ManifestModule.ModuleVersionId:N}";

    private const int MaxReportedDiagnostics = 12;

    public string Name => "roslyn";

    public string Version => FullVersion;

    public ZSharpCompilationResult Compile(ZSharpCompilationRequest request)
    {
        string source;

        try
        {
            source = new CSharpCodeGenerator().Generate(request.Tree);
        }
        catch (Exception e)
        {
            return ZSharpCompilationResult.CompilationFailed(null,
            [
                new ZSharpBackendDiagnostic(ZSharpSeverity.Error, ZSharpDiagnosticCode.CodeGenerationFailed,
                    $"Code generation failed: {e.Message}", string.Empty, 0, 0)
            ]);
        }

        try
        {
            return CompileSource(request.AssemblyName, source);
        }
        catch (Exception e)
        {
            return ZSharpCompilationResult.CompilationFailed(source,
            [
                new ZSharpBackendDiagnostic(ZSharpSeverity.Error, ZSharpDiagnosticCode.CodeGenerationFailed,
                    $"Compilation failed: {e.GetType().Name}: {e.Message}", string.Empty, 0, 0)
            ]);
        }
    }

    private static ZSharpCompilationResult CompileSource(string assemblyName, string source)
    {
        CSharpParseOptions parseOptions = new(LanguageVersion.Latest);
        SyntaxTree syntaxTree = CSharpSyntaxTree.ParseText(source, parseOptions, "zsharp.g.cs", Encoding.UTF8);

        CSharpCompilationOptions compilationOptions = new(
            OutputKind.DynamicallyLinkedLibrary,
            optimizationLevel: OptimizationLevel.Release,
            checkOverflow: false,
            allowUnsafe: false,
            deterministic: true,
            concurrentBuild: false,
            nullableContextOptions: NullableContextOptions.Disable);

        CSharpCompilation compilation = CSharpCompilation.Create(assemblyName, [syntaxTree],
            MetadataReferenceProvider.Create(), compilationOptions);

        using MemoryStream stream = new();
        EmitResult result = compilation.Emit(stream,
            options: new EmitOptions(debugInformationFormat: DebugInformationFormat.Embedded));

        List<ZSharpBackendDiagnostic> diagnostics = [];
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            if (diagnostic.Severity is not (DiagnosticSeverity.Error or DiagnosticSeverity.Warning))
                continue;

            if (diagnostics.Count >= MaxReportedDiagnostics)
                break;

            FileLinePositionSpan span = diagnostic.Location.GetLineSpan();
            diagnostics.Add(new ZSharpBackendDiagnostic(
                diagnostic.Severity == DiagnosticSeverity.Error ? ZSharpSeverity.Error : ZSharpSeverity.Warning,
                diagnostic.Id,
                diagnostic.GetMessage(CultureInfo.InvariantCulture),
                span.Path ?? string.Empty,
                span.StartLinePosition.Line + 1,
                span.StartLinePosition.Character + 1));
        }

        return result.Success
            ? ZSharpCompilationResult.CompilationSucceeded(stream.ToArray(), source)
            : ZSharpCompilationResult.CompilationFailed(source, diagnostics);
    }
}
