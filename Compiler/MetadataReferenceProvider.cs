using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Metadata;
using System.Runtime.Loader;
using Cerulion.ZSharp.Compilation;
using Microsoft.CodeAnalysis;

namespace Cerulion.ZSharp.Compiler;

/// <summary>
/// Builds the metadata references a script compilation needs, from the
/// assemblies already loaded in this process.
/// </summary>
/// <remarks>
/// Paths are not usable: <c>SelfContainedRelease</c> is a single file publish,
/// where <see cref="Assembly.Location"/> is empty. Reading the raw metadata of a
/// loaded assembly works from a normal build, a single file bundle and a
/// ReadyToRun publish alike.
/// </remarks>
internal static class MetadataReferenceProvider
{
    private static readonly string[] FrameworkAssemblies =
    [
        "System.Private.CoreLib",
        "System.Runtime",
        "System.Collections",
        "netstandard"
    ];

    private static readonly object CacheLock = new();
    private static IReadOnlyList<MetadataReference>? s_references;

    /// <summary>
    /// The references for a compilation. They come from assemblies that cannot
    /// change while the process runs, so they are created once: rebuilding them per
    /// compilation allocated a metadata blob that was never freed.
    /// </summary>
    public static IReadOnlyList<MetadataReference> Create()
    {
        lock (CacheLock)
            return s_references ??= CreateCore();
    }

    private static List<MetadataReference> CreateCore()
    {
        List<MetadataReference> references = [];
        List<string> failures = [];

        foreach (string name in EnumerateNames())
        {
            PortableExecutableReference? reference = TryCreate(name, failures);
            if (reference != null)
                references.Add(reference);
        }

        if (failures.Count > 0)
        {
            throw new ZSharpCompilerException(
                $"Cannot create metadata references for the script compilation: {string.Join("; ", failures)}");
        }

        return references;
    }

    private static IEnumerable<string> EnumerateNames()
    {
        foreach (string name in FrameworkAssemblies)
            yield return name;

        // The runtime bridge lives in the engine assembly, which the generated
        // code references by name.
        yield return typeof(Runtime.ZBehavior).Assembly.GetName().Name ?? "Cerulion";
    }

    private static unsafe PortableExecutableReference? TryCreate(string name, List<string> failures)
    {
        Assembly assembly;

        try
        {
            assembly = AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name));
        }
        catch (Exception e)
        {
            failures.Add($"'{name}' cannot be loaded ({e.GetType().Name})");
            return null;
        }

        if (System.Reflection.Metadata.AssemblyExtensions.TryGetRawMetadata(assembly, out byte* metadata,
                out int length))
        {
            // A metadata-only module has to be wrapped in an AssemblyMetadata,
            // otherwise Roslyn treats it as a netmodule and refuses it (CS1542).
            ModuleMetadata module = ModuleMetadata.CreateFromMetadata((IntPtr)metadata, length);
            AssemblyMetadata assemblyMetadata = AssemblyMetadata.Create(module);
            return assemblyMetadata.GetReference(null, default, false, null, name);
        }

        string location = assembly.Location;
        if (!string.IsNullOrEmpty(location) && System.IO.File.Exists(location))
            return MetadataReference.CreateFromFile(location);

        failures.Add($"'{name}' has no readable metadata");
        return null;
    }
}
