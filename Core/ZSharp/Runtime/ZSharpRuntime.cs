using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using NLog;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// Loads one generated script assembly into a collectible context, and creates
/// behavior instances from it.
/// </summary>
/// <remarks>
/// The context deliberately resolves nothing itself: every reference (the engine
/// assembly and the framework) has to bind to the already loaded default context,
/// otherwise a script type would be a different type from the engine's and nothing
/// would cast.
/// </remarks>
public sealed class ZSharpRuntime : IDisposable
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly Dictionary<string, ZSharpBehaviorInfo> m_behaviors;
    private readonly Dictionary<string, ZSharpEventHandlerInfo> m_eventHandlers;
    private readonly Dictionary<string, ZSharpStatusBarInfo> m_statusBars;
    private readonly HashSet<Type> m_failedTypes = [];
    private AssemblyLoadContext? m_context;
    private bool m_disposed;

    public static ZSharpRuntime None { get; } = new();

    private readonly bool m_isNone;

    private ZSharpRuntime()
    {
        m_behaviors = new Dictionary<string, ZSharpBehaviorInfo>(StringComparer.OrdinalIgnoreCase);
        m_eventHandlers = new Dictionary<string, ZSharpEventHandlerInfo>(StringComparer.OrdinalIgnoreCase);
        m_statusBars = new Dictionary<string, ZSharpStatusBarInfo>(StringComparer.OrdinalIgnoreCase);
        m_isNone = true;
    }

    /// <summary>
    /// A runtime that has no world event handlers. The frontend that does not
    /// discover handlers yet uses this, and an empty dictionary costs nothing.
    /// </summary>
    internal ZSharpRuntime(AssemblyLoadContext context, Dictionary<string, ZSharpBehaviorInfo> behaviors,
        int behaviorClassCount) : this(context, behaviors,
        new Dictionary<string, ZSharpEventHandlerInfo>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, ZSharpStatusBarInfo>(StringComparer.OrdinalIgnoreCase), behaviorClassCount)
    {
    }

    internal ZSharpRuntime(AssemblyLoadContext context, Dictionary<string, ZSharpBehaviorInfo> behaviors,
        Dictionary<string, ZSharpEventHandlerInfo> eventHandlers, int behaviorClassCount) : this(context, behaviors,
        eventHandlers, new Dictionary<string, ZSharpStatusBarInfo>(StringComparer.OrdinalIgnoreCase), behaviorClassCount)
    {
    }

    internal ZSharpRuntime(AssemblyLoadContext context, Dictionary<string, ZSharpBehaviorInfo> behaviors,
        Dictionary<string, ZSharpEventHandlerInfo> eventHandlers,
        Dictionary<string, ZSharpStatusBarInfo> statusBars, int behaviorClassCount)
    {
        m_context = context;
        m_behaviors = behaviors;
        m_eventHandlers = eventHandlers;
        m_statusBars = statusBars;
        BehaviorClassCount = behaviorClassCount;
    }

    /// <summary>True when this runtime can create behaviors, i.e. scripts can run.</summary>
    public bool HasExecution => m_context != null;

    /// <summary>Number of generated classes, not the number of script classes.</summary>
    public int BehaviorClassCount { get; }

    public IReadOnlyDictionary<string, ZSharpBehaviorInfo> Behaviors => m_behaviors;

    /// <summary>Script classes that are world event handlers rather than actors.</summary>
    public IReadOnlyDictionary<string, ZSharpEventHandlerInfo> EventHandlers => m_eventHandlers;

    /// <summary>Script classes that are status bars rather than actors.</summary>
    public IReadOnlyDictionary<string, ZSharpStatusBarInfo> StatusBars => m_statusBars;

    /// <summary>
    /// Creates the status bar the world should use, or null when the mod declares
    /// none. Several classes are resolved to the most derived one with a warning,
    /// because only one bar can own the HUD.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2077",
        Justification = "Generated types are created by a compiler at run time. A trimmed publish roots the engine assembly, and an AOT publish installs no backend, so no bar type is ever registered there.")]
    public ZStatusBar? CreateStatusBar()
    {
        if (m_disposed || m_statusBars.Count == 0)
            return null;

        ZSharpStatusBarInfo? chosen = null;
        foreach (var info in m_statusBars.Values)
        {
            if (chosen == null || info.Depth > chosen.Depth)
                chosen = info;
        }

        if (chosen == null)
            return null;

        // A base and its derived bar are one bar, not two: the generated types mirror
        // the script inheritance, so the base is assignable from the chosen type and
        // only unrelated classes are worth a warning.
        int unrelated = 0;
        foreach (var info in m_statusBars.Values)
        {
            if (!chosen.BarType.IsAssignableFrom(info.BarType) && !info.BarType.IsAssignableFrom(chosen.BarType))
                unrelated++;
        }

        if (unrelated > 0)
        {
            Log.Warn("ZScript: {0} unrelated status bar classes were declared; using the most derived one, '{1}'",
                unrelated + 1, chosen.ClassName);
        }

        try
        {
#pragma warning disable IL2026, IL2072, IL2077, IL3050
            object? instance = Activator.CreateInstance(chosen.BarType);
#pragma warning restore IL2026, IL2072, IL2077, IL3050

            if (instance is ZStatusBar bar)
            {
                bar.HasCustomDraw = chosen.HasCustomDraw;
                bar.HasCustomCrosshair = chosen.HasCustomCrosshair;
                return bar;
            }

            Log.Error("ZScript: the status bar type for class '{0}' is not a status bar", chosen.ClassName);
        }
        catch (Exception e)
        {
            if (m_failedTypes.Add(chosen.BarType))
                Log.Error(e, "ZScript: cannot create the status bar for class '{0}'", chosen.ClassName);
        }

        return null;
    }

    /// <summary>
    /// Creates one instance of every scripted world event handler. A handler that
    /// cannot be created is logged once and skipped, so one broken class never
    /// stops the world from loading.
    /// </summary>
    /// <remarks>
    /// A handler type only exists after a compiler generated and loaded it, so the
    /// reflective constructor call is unreachable when no backend is installed. The
    /// attribute covers the trim analysis that runs after the assembly is built,
    /// which a pragma cannot silence.
    /// </remarks>
    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2077",
        Justification = "Generated types are created by a compiler at run time. A trimmed publish roots the engine assembly, and an AOT publish installs no backend, so no handler type is ever registered there.")]
    public List<ZEventHandler> CreateEventHandlers()
    {
        List<ZEventHandler> handlers = [];

        if (m_disposed)
            return handlers;

        foreach (var info in m_eventHandlers.Values)
        {
            try
            {
#pragma warning disable IL2026, IL2072, IL2077, IL3050
                object? instance = Activator.CreateInstance(info.HandlerType);
#pragma warning restore IL2026, IL2072, IL2077, IL3050

                if (instance is ZEventHandler handler)
                    handlers.Add(handler);
            }
            catch (Exception e)
            {
                if (m_failedTypes.Add(info.HandlerType))
                    Log.Error(e, "ZScript: cannot create the event handler for class '{0}'", info.ClassName);
            }
        }

        return handlers;
    }

    /// <summary>
    /// Creates the behavior for a script class, or null when the class has none.
    /// </summary>
    public ZBehavior? Create(string className, ZEntityRef self)
    {
        if (m_disposed || !m_behaviors.TryGetValue(className, out ZSharpBehaviorInfo? info))
            return null;

        return Instantiate(info, self);
    }

    [System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessage("Trimming", "IL2077",
        Justification = "Generated types are created by a compiler at run time. A trimmed publish roots the engine assembly, and an AOT publish installs no backend, so no behavior type is ever registered there.")]
    private ZBehavior? Instantiate(ZSharpBehaviorInfo info, ZEntityRef self)
    {
        try
        {
            // The generated assembly is created at run time, so this call is
            // inherently reflective. A NativeAOT publish has no compiler and
            // therefore no behaviors, so the path does not exist there.
#pragma warning disable IL2026, IL2072, IL2077, IL3050
            object? instance = Activator.CreateInstance(info.BehaviorType, self);
#pragma warning restore IL2026, IL2072, IL2077, IL3050
            return instance as ZBehavior;
        }
        catch (Exception e)
        {
            // One broken class must not spam the log once per spawn.
            if (m_failedTypes.Add(info.BehaviorType))
                Log.Error(e, "ZScript: cannot create a behavior for class '{0}'", info.ClassName);

            return null;
        }
    }

    public void Dispose()
    {
        // None is a shared singleton; disposing it must never disable other users.
        if (m_disposed || m_isNone)
            return;

        m_disposed = true;
        m_behaviors.Clear();
        m_eventHandlers.Clear();
        m_statusBars.Clear();

        AssemblyLoadContext? context = m_context;
        m_context = null;

        if (context == null)
            return;

        try
        {
            context.Unload();
        }
        catch (Exception e)
        {
            Log.Warn(e, "ZScript: the script load context did not unload cleanly");
        }
    }
}

/// <summary>
/// Collectible context for one generated script assembly.
/// </summary>
internal sealed class ZSharpScriptLoadContext(string name) : AssemblyLoadContext(name, isCollectible: true)
{
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Returning null falls back to the default context, which already has the
        // engine assembly and the framework. Script types must be identical to the
        // engine's, so nothing is ever loaded twice.
        return null;
    }
}
