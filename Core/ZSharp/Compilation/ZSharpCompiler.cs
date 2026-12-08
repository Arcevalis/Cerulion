using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
using NLog;

namespace Cerulion.ZSharp.Compilation;

/// <summary>
/// Orchestrates one script compilation: cache, backend, load, and the map from
/// class name to generated type. Every failure path returns
/// <see cref="ZSharpRuntime.None"/> and reports once, so the map always loads.
/// </summary>
public sealed class ZSharpCompiler(IZSharpCompilerBackend? backend, ZSharpCompilationCache cache)
{
    private const int MaxReportedErrors = 5;

    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly IZSharpCompilerBackend? m_backend = backend;
    private readonly ZSharpCompilationCache m_cache = cache;

    /// <summary>
    /// Engine version, part of the cache key so an upgraded engine never loads an
    /// assembly compiled against the old one. The module id is part of it because a
    /// development build keeps the same assembly version between releases, and a
    /// cached assembly that binds to a member this runtime no longer has would fault
    /// the script instead of recompiling.
    /// </summary>
    public static string EngineVersion => EngineVersionKey;

    private static readonly string EngineVersionKey = BuildEngineVersion();

    private static string BuildEngineVersion()
    {
        Assembly assembly = typeof(ZSharpCompiler).Assembly;
        string version = assembly.GetName().Version?.ToString() ?? "0";
        return $"{version}/{assembly.ManifestModule.ModuleVersionId:N}";
    }

    /// <summary>Uses the process wide configuration installed by the host.</summary>
    public static ZSharpCompiler FromHost() => new(ZSharpCompilationHost.Backend,
        new ZSharpCompilationCache(ZSharpCompilationHost.CacheDirectory));

    public ZSharpRuntime Compile(ZSharpBoundTree tree, ZSharpDiagnosticBag diagnostics)
    {
        if (!tree.HasExecutableCode)
            return ZSharpRuntime.None;

        if (m_backend == null)
        {
            diagnostics.Warning(ZSharpDiagnosticCode.ExecutionUnavailable,
                "Script execution is not available in this build; ZScript classes load as definitions only",
                FirstSpan(tree));
            return ZSharpRuntime.None;
        }

        string key = ZSharpCompilationCache.ComputeKey(tree.Sources, m_backend.Name, m_backend.Version, EngineVersion);

        if (m_cache.TryRead(key, out byte[] cachedBytes, out _))
        {
            ZSharpRuntime? cached = TryLoad(tree, cachedBytes);
            if (cached != null)
                return cached;

            // A cached assembly that no longer loads is worse than no cache.
            Log.Warn("ZScript: the cached script assembly could not be loaded, recompiling");
            m_cache.Delete(key);
        }

        ZSharpCompilationResult result;
        try
        {
            result = m_backend.Compile(new ZSharpCompilationRequest(tree, AssemblyNameFor(key)));
        }
        catch (Exception e)
        {
            diagnostics.Error(ZSharpDiagnosticCode.CodeGenerationFailed,
                $"The script compiler failed: {e.GetType().Name}: {e.Message}", FirstSpan(tree));
            return ZSharpRuntime.None;
        }

        if (!result.Success || result.AssemblyBytes == null)
        {
            ReportBackendDiagnostics(tree, result, diagnostics);
            return ZSharpRuntime.None;
        }

        m_cache.Write(key, result.AssemblyBytes, result.GeneratedSource);
        if (m_cache.LastError != null)
        {
            diagnostics.Warning(ZSharpDiagnosticCode.CacheFailure, m_cache.LastError, FirstSpan(tree));
        }

        ZSharpRuntime? runtime = TryLoad(tree, result.AssemblyBytes);
        if (runtime != null)
        {
            Log.Info("ZScript: compiled {0} class(es) into {1} generated type(s)", tree.Classes.Count,
                runtime.BehaviorClassCount);
            return runtime;
        }

        diagnostics.Error(ZSharpDiagnosticCode.CodeGenerationFailed,
            "The generated script assembly could not be loaded; scripts will not run", FirstSpan(tree));
        return ZSharpRuntime.None;
    }

    /// <summary>Assembly names have to be stable per source set and safe as an identifier.</summary>
    private static string AssemblyNameFor(string key) => $"Cerulion.ZSharp.Scripts.{key[..16]}";

    /// <summary>
    /// How many base classes a script class has. "Most derived" is decided with it
    /// when a mod declares more than one status bar, because only one can own the HUD.
    /// </summary>
    private static int DepthOf(ZSharpClassInfo info)
    {
        int depth = 0;
        ZSharpClassInfo? current = info.BaseClass;
        while (current != null && depth < 256)
        {
            depth++;
            current = current.BaseClass;
        }

        return depth;
    }

    /// <summary>
    /// True when the class or one of its script ancestors declares
    /// <paramref name="hook"/>.
    /// </summary>
    /// <remarks>
    /// The check walks the script chain rather than looking at the class alone: a
    /// generated class inherits its base's generated override, so a bar built on a
    /// script base that declares <c>Draw</c> still draws and must still own the HUD.
    /// The walk stops at the native class, whose <c>Draw</c> is the runtime's own hook
    /// rather than an override a mod wrote.
    /// </remarks>
    private static bool OverridesHook(ZSharpClassInfo info, string hook)
    {
        ZSharpClassInfo? current = info;

        for (int depth = 0; current != null && !current.IsNative && depth < 256; depth++)
        {
            if (current.FindOwnMethod(hook) != null)
                return true;

            current = current.BaseClass;
        }

        return false;
    }

    /// <summary>
    /// The class a world level object is registered under. A concrete class stands
    /// for itself; an abstract one is replaced by the first concrete subclass that
    /// shares its generated type, and is not instantiated at all when there is none,
    /// because an abstract class only exists to be inherited from.
    /// </summary>
    private static ZSharpBoundClass? RegistrationName(ZSharpBoundClass owner, ZSharpBoundTree tree)
    {
        if (!owner.Info.IsAbstract)
            return owner;

        foreach (var candidate in tree.Classes)
        {
            if (candidate.Info.IsAbstract || !ReferenceEquals(candidate.BehaviorOwner, owner))
                continue;

            return candidate;
        }

        return null;
    }

    /// <summary>
    /// Loads the generated assembly and resolves one type per behavior slot.
    /// </summary>
    /// <remarks>
    /// Loading code at run time is inherently invisible to the trimmer: neither
    /// the assembly nor the members script code calls can be seen from here.
    /// Trimmed publishes therefore root the engine assembly (see Client.csproj),
    /// and script execution is absent from AOT publishes, which cannot generate
    /// code at all.
    /// </remarks>
    // The pragma covers the compile time AOT analyzer; the attribute covers the
    // trim analysis that runs after the assembly is built, which pragmas cannot
    // silence. Rooting the engine assembly is what makes the loaded code safe.
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "Script assemblies are loaded from memory and their types resolved by name. A trimmed publish roots the engine assembly; an AOT publish never reaches this method because it installs no compiler backend.")]
#pragma warning disable IL2026
    private static ZSharpRuntime? TryLoad(ZSharpBoundTree tree, byte[] assemblyBytes)
    {
        ZSharpScriptLoadContext? context = null;

        try
        {
            context = new ZSharpScriptLoadContext("Cerulion.ZSharp.Scripts");

            using MemoryStream stream = new(assemblyBytes, writable: false);
            Assembly assembly = context.LoadFromStream(stream);

            Dictionary<string, ZSharpBehaviorInfo> behaviors = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, ZSharpEventHandlerInfo> eventHandlers = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> eventHandlerAliases = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, ZSharpStatusBarInfo> statusBars = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<int, Type> typesBySlot = [];

            foreach (var boundClass in tree.Classes)
            {
                if (boundClass.BehaviorOwner == null)
                    continue;

                int slot = boundClass.BehaviorOwner.Slot;

                if (!typesBySlot.TryGetValue(slot, out Type? behaviorType))
                {
                    behaviorType = assembly.GetType(ZSharpGeneratedContract.TypeName(slot), throwOnError: false);
                    if (behaviorType == null)
                    {
                        throw new InvalidOperationException(
                            $"the generated type '{ZSharpGeneratedContract.TypeName(slot)}' is missing");
                    }

                    typesBySlot[slot] = behaviorType;
                }

                // A world event handler is not an entity behavior: the world
                // instantiates it and calls its hooks. A handler subclass that
                // declares nothing shares its base class's generated type, so only
                // the class that owns the type is registered: one instance and one
                // set of saved fields instead of two under two names.
                if (ZSharpNativeClasses.IsEventHandlerClass(boundClass.Info))
                {
                    if (!ReferenceEquals(boundClass.BehaviorOwner, boundClass))
                    {
                        // A subclass that declares nothing shares its base class's
                        // generated type, so it is not registered under its own name.
                        // Remember it, so a MAPINFO list naming it finds the one
                        // instance that type can hold.
                        ZSharpBoundClass? owner = RegistrationName(boundClass.BehaviorOwner, tree);
                        if (owner != null && !owner.Name.Equals(boundClass.Name, StringComparison.OrdinalIgnoreCase))
                            eventHandlerAliases[boundClass.Name] = owner.Name;

                        continue;
                    }

                    // An abstract handler exists to be inherited from, and the
                    // reference never creates one. When a concrete subclass shares
                    // its generated type, that subclass is the one the mod meant to
                    // run, so it is registered under its own name instead.
                    ZSharpBoundClass? registered = RegistrationName(boundClass, tree);
                    if (registered == null)
                        continue;

                    eventHandlers[registered.Name] = new ZSharpEventHandlerInfo(registered.Name, behaviorType);
                    continue;
                }

                // A status bar is a world level object too, but only one of them owns
                // the HUD, so the runtime picks the most derived class. Whether it
                // declares Draw decides if the engine's own bar is drawn.
                if (ZSharpNativeClasses.IsStatusBarClass(boundClass.Info))
                {
                    if (!ReferenceEquals(boundClass.BehaviorOwner, boundClass))
                        continue;

                    ZSharpBoundClass? registered = RegistrationName(boundClass, tree);
                    if (registered == null)
                        continue;

                    bool hasCustomDraw = OverridesHook(registered.Info, "Draw");
                    bool hasCustomCrosshair = OverridesHook(registered.Info, "DrawCrosshair");
                    statusBars[registered.Name] = new ZSharpStatusBarInfo(registered.Name, behaviorType,
                        DepthOf(registered.Info), hasCustomDraw, hasCustomCrosshair);
                    continue;
                }

                behaviors[boundClass.Name] = new ZSharpBehaviorInfo(boundClass.Name, behaviorType);
            }

            return new ZSharpRuntime(context, behaviors, eventHandlers, eventHandlerAliases, statusBars, typesBySlot.Count);
        }
        catch (Exception e)
        {
            try
            {
                context?.Unload();
            }
            catch (Exception unloadError)
            {
                Log.Warn(unloadError, "ZScript: the failed script load context did not unload");
            }

            Log.Error(e, "ZScript: cannot load the generated script assembly");
            return null;
        }
    }
#pragma warning restore IL2026

    private static void ReportBackendDiagnostics(ZSharpBoundTree tree, ZSharpCompilationResult result,
        ZSharpDiagnosticBag diagnostics)
    {
        int reported = 0;

        foreach (var diagnostic in result.Diagnostics)
        {
            if (diagnostic.Severity != ZSharpSeverity.Error)
                continue;

            if (reported++ >= MaxReportedErrors)
                break;

            ZSharpSpan span = diagnostic.Span.IsValid ? diagnostic.Span : FirstSpan(tree);
            diagnostics.Error(ZSharpDiagnosticCode.CodeGenerationFailed,
                $"Script compilation failed: {diagnostic.Code}: {diagnostic.Message}", span);
        }

        if (reported == 0)
        {
            diagnostics.Error(ZSharpDiagnosticCode.CodeGenerationFailed,
                "Script compilation failed without a reported reason", FirstSpan(tree));
        }
    }

    private static ZSharpSpan FirstSpan(ZSharpBoundTree tree)
    {
        foreach (var boundClass in tree.Classes)
        {
            if (boundClass.Info.Span.IsValid)
                return boundClass.Info.Span;
        }

        return ZSharpSpan.None;
    }
}
