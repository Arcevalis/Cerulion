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
    /// <summary>
    /// Assemblies a script compilation references by name. The engine assembly is
    /// not in this list because it is the one reference the compilation cannot do
    /// without and it is always loaded.
    /// </summary>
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

        // The generated code calls the engine's runtime types by name, so this is
        // the reference the compilation cannot survive without.
        PortableExecutableReference? engine = TryCreate(typeof(Runtime.ZBehavior).Assembly, failures);
        if (engine == null)
        {
            throw new ZSharpCompilerException(
                $"Cannot create metadata references for the script compilation: {string.Join("; ", failures)}");
        }

        references.Add(engine);

        int frameworkReferences = 0;
        foreach (string name in FrameworkAssemblies)
        {
            PortableExecutableReference? reference = TryCreate(name, failures);
            if (reference == null)
                continue;

            references.Add(reference);
            frameworkReferences++;
        }

        // A trimmed single file publish drops framework facades that nothing links
        // against, `netstandard` among them, so their absence is not an error: every
        // type the generated code names also lives in the core library, which is
        // always present. Only a run where no framework assembly at all could be
        // read is reported, because then the compiler has no base types to work
        // with and every script would fail with a confusing C# error instead.
        if (frameworkReferences == 0)
        {
            throw new ZSharpCompilerException(
                $"Cannot create metadata references for the script compilation: {string.Join("; ", failures)}");
        }

        return references;
    }

    private static PortableExecutableReference? TryCreate(string name, List<string> failures)
    {
        // A name that is already loaded is the common case and cannot fail. Asking
        // the load context first also keeps a publish that trimmed the assembly from
        // being treated as broken.
        Assembly? loaded = FindLoaded(name);
        if (loaded != null)
            return TryCreate(loaded, failures);

        try
        {
            Assembly assembly = AssemblyLoadContext.Default.LoadFromAssemblyName(new AssemblyName(name));
            return TryCreate(assembly, failures);
        }
        catch (Exception e)
        {
            failures.Add($"'{name}' cannot be loaded ({e.GetType().Name})");
            return null;
        }
    }

    private static Assembly? FindLoaded(string name)
    {
        foreach (Assembly assembly in AssemblyLoadContext.Default.Assemblies)
        {
            if (string.Equals(assembly.GetName().Name, name, StringComparison.OrdinalIgnoreCase))
                return assembly;
        }

        return null;
    }

    private static unsafe PortableExecutableReference? TryCreate(Assembly assembly, List<string> failures)
    {
        string? name = assembly.GetName().Name;

        if (System.Reflection.Metadata.AssemblyExtensions.TryGetRawMetadata(assembly, out byte* metadata,
                out int length))
        {
            // A metadata-only module has to be wrapped in an AssemblyMetadata,
            // otherwise Roslyn treats it as a netmodule and refuses it (CS1542).
            ModuleMetadata module = ModuleMetadata.CreateFromMetadata((IntPtr)metadata, length);
            AssemblyMetadata assemblyMetadata = AssemblyMetadata.Create(module);
            return assemblyMetadata.GetReference(null, default, false, null, name ?? string.Empty);
        }

        string location = assembly.Location;
        if (!string.IsNullOrEmpty(location) && System.IO.File.Exists(location))
            return MetadataReference.CreateFromFile(location);

        failures.Add($"'{name}' has no readable metadata");
        return null;
    }
}
