using System.Collections.Generic;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Semantic;

namespace Cerulion.ZSharp.Compilation;

/// <summary>
/// The seam between the ZScript frontend and whatever turns the typed tree into
/// an assembly. <see cref="Compilation"/> knows nothing about the implementation,
/// so the frontend never references a compiler and AOT builds can ship without
/// one.
/// </summary>
public interface IZSharpCompilerBackend
{
    /// <summary>Stable name, used in the cache key and in diagnostics.</summary>
    string Name { get; }

    /// <summary>
    /// Implementation version. Bumping it invalidates every cached assembly, so
    /// any change in generated code must bump it.
    /// </summary>
    string Version { get; }

    ZSharpCompilationResult Compile(ZSharpCompilationRequest request);
}

public sealed class ZSharpCompilationRequest
{
    public readonly ZSharpBoundTree Tree;

    /// <summary>
    /// Assembly name to emit. It is derived from the source hash, so it differs
    /// between script sets and stays stable for the same set.
    /// </summary>
    public readonly string AssemblyName;

    public ZSharpCompilationRequest(ZSharpBoundTree tree, string assemblyName)
    {
        Tree = tree;
        AssemblyName = assemblyName;
    }
}

public sealed class ZSharpBackendDiagnostic
{
    public readonly ZSharpSeverity Severity;
    public readonly string Code;
    public readonly string Message;
    public readonly string FileName;
    public readonly int Line;
    public readonly int Column;

    public ZSharpBackendDiagnostic(ZSharpSeverity severity, string code, string message, string fileName, int line,
        int column)
    {
        Severity = severity;
        Code = code;
        Message = message;
        FileName = fileName;
        Line = line;
        Column = column;
    }

    public ZSharpSpan Span => new(FileName, Line, Column);

    public override string ToString() =>
        string.IsNullOrEmpty(FileName) ? $"{Code}: {Message}" : $"{FileName}({Line},{Column}): {Code}: {Message}";
}

public sealed class ZSharpCompilationResult
{
    public readonly bool Success;
    public readonly byte[]? AssemblyBytes;
    public readonly string? GeneratedSource;
    public readonly IReadOnlyList<ZSharpBackendDiagnostic> Diagnostics;

    private ZSharpCompilationResult(bool success, byte[]? assemblyBytes, string? generatedSource,
        IReadOnlyList<ZSharpBackendDiagnostic> diagnostics)
    {
        Success = success;
        AssemblyBytes = assemblyBytes;
        GeneratedSource = generatedSource;
        Diagnostics = diagnostics;
    }

    public static ZSharpCompilationResult CompilationSucceeded(byte[] assemblyBytes, string generatedSource) =>
        new(true, assemblyBytes, generatedSource, []);

    public static ZSharpCompilationResult CompilationFailed(string? generatedSource,
        IReadOnlyList<ZSharpBackendDiagnostic> diagnostics) => new(false, null, generatedSource, diagnostics);
}
