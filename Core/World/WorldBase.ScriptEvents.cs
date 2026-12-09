using System;
using System.Collections.Generic;
using Cerulion.Models;
using Cerulion.ZSharp.Runtime;
using Cerulion.World.Entities;
using NLog;

namespace Cerulion.World;

/// <summary>
/// World level script events. A script class that extends <c>EventHandler</c> is
/// instantiated once per world and receives the engine events ZScript exposes,
/// which is how a mod can react to things spawning without an actor of its own.
/// </summary>
public abstract partial class WorldBase
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly List<ZEventHandler> m_scriptEventHandlers = [];

    /// <summary>The scripted world event handlers of this world, in declaration order.</summary>
    public IReadOnlyList<ZEventHandler> ScriptEventHandlers => m_scriptEventHandlers;

    /// <summary>
    /// Instantiates the scripted world event handlers this map runs and tells them
    /// the world is loaded. Called once the entities exist, because a handler may
    /// look at them. A loaded save restores each handler's fields before its first
    /// event.
    /// </summary>
    /// <remarks>
    /// Only a handler a mod lists runs: the gameinfo block's <c>AddEventHandlers</c>
    /// and <c>EventHandlers</c>, then the map's own <c>EventHandlers</c>. That is
    /// the reference's rule, so a declared but unlisted class stays dormant instead
    /// of reacting to a map that never asked for it.
    /// </remarks>
    internal void RegisterScriptEventHandlers(IList<ScriptHandlerStateModel>? states = null)
    {
        m_scriptEventHandlers.Clear();

        Dictionary<string, byte[]>? savedStates = null;
        if (states != null && states.Count > 0)
        {
            savedStates = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            foreach (ScriptHandlerStateModel state in states)
                savedStates[state.ClassName] = state.State;
        }

        // The runtime is empty when a mod has no handlers, so the world pays one
        // dictionary lookup here and nothing per tic.
        ZSharpRuntime runtime = ArchiveCollection.Definitions.ZScript.Runtime;

        // One instance per generated type: two listed names can share a type when a
        // subclass declares nothing of its own.
        HashSet<string> created = new(StringComparer.OrdinalIgnoreCase);

        foreach ((string name, string source) in GetListedHandlerNames())
        {
            if (!runtime.TryGetEventHandler(name, out ZSharpEventHandlerInfo info))
            {
                Log.Warn(
                    $"ZScript: {source} lists '{name}' as an event handler, but no such EventHandler class was compiled");
                continue;
            }

            if (!created.Add(info.ClassName))
                continue;

            if (runtime.CreateEventHandler(info) is not { } handler)
                continue;

            handler.Initialize();

            if (savedStates != null && savedStates.TryGetValue(handler.ScriptClassName, out byte[]? saved))
                handler.LoadState(saved);

            m_scriptEventHandlers.Add(handler);
        }

        LogHandlerMismatches(runtime, created, savedStates);

        // A world rebuilt from a serialized model (a save game, or a map restart
        // that carries state) is not a fresh map, and the event says so: the usual
        // `if (e.IsSaveGame) return;` guard skips setup the restored world has.
        ZWorldEvent loaded = new() { IsSaveGame = states != null };

        foreach (ZEventHandler handler in m_scriptEventHandlers)
            handler.WorldLoaded(loaded);
    }

    /// <summary>
    /// The handler classes this map runs, in the reference's order: the gameinfo
    /// block first, then the map, each with the source a warning names.
    /// </summary>
    private List<(string Name, string Source)> GetListedHandlerNames()
    {
        List<(string Name, string Source)> names = [];
        HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);

        Add(GameInfo.EventHandlers, "MAPINFO gameinfo EventHandlers");
        Add(MapInfo.EventHandlers, "ZMAPINFO EventHandlers");
        return names;

        void Add(List<string> listed, string source)
        {
            foreach (string name in listed)
            {
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                    names.Add((name, source));
            }
        }
    }

    /// <summary>
    /// Reports the two ways a mod and its map can disagree: a class the unit
    /// compiled that nothing lists (it does not run), and a saved state whose class
    /// is no longer listed (it is dropped).
    /// </summary>
    private static void LogHandlerMismatches(ZSharpRuntime runtime, HashSet<string> created,
        Dictionary<string, byte[]>? savedStates)
    {
        List<string>? unlisted = null;
        foreach (string name in runtime.EventHandlers.Keys)
        {
            if (!created.Contains(name))
                (unlisted ??= []).Add(name);
        }

        if (unlisted != null)
        {
            Log.Info(
                $"ZScript: {unlisted.Count} EventHandler class(es) are not listed by GameInfo or ZMAPINFO and do not run: {string.Join(", ", unlisted)}");
        }

        if (savedStates == null)
            return;

        foreach (string name in savedStates.Keys)
        {
            if (!created.Contains(name))
                Log.Info($"ZScript: the saved state of handler '{name}' was dropped because it is no longer listed");
        }
    }

    /// <summary>The handler fields a save carries. Empty when the mod has no handlers.</summary>
    internal List<ScriptHandlerStateModel> GetEventHandlerStates()
    {
        List<ScriptHandlerStateModel> states = [];
        foreach (ZEventHandler handler in m_scriptEventHandlers)
            states.Add(new ScriptHandlerStateModel { ClassName = handler.ScriptClassName, State = handler.SaveState() });

        return states;
    }

    internal void UnregisterScriptEventHandlers()
    {
        if (m_scriptEventHandlers.Count == 0)
            return;

        foreach (ZEventHandler handler in m_scriptEventHandlers)
            handler.WorldUnloaded(new ZWorldEvent());

        m_scriptEventHandlers.Clear();
    }

    private void TickScriptEventHandlers()
    {
        if (m_scriptEventHandlers.Count == 0)
            return;

        // Handler ticks are script work too, shown next to the entity script cost.
        Cerulion.Util.Profiling.ProfilerStopwatch scriptTime = Profiler.World.TickScriptEvent;
        scriptTime.Start();

        try
        {
            // Handlers are appended during world load, so a loop is safe and cheap.
            for (int i = 0; i < m_scriptEventHandlers.Count; i++)
                m_scriptEventHandlers[i].WorldTick();
        }
        finally
        {
            scriptTime.Stop();
        }
    }

    internal void NotifyScriptThingSpawned(Entity entity)
    {
        if (m_scriptEventHandlers.Count == 0)
            return;

        ZWorldEvent worldEvent = new() { Thing = ZEntityRef.From(entity) };

        for (int i = 0; i < m_scriptEventHandlers.Count; i++)
            m_scriptEventHandlers[i].WorldThingSpawned(worldEvent);
    }

    internal void NotifyScriptThingDestroyed(Entity entity)
    {
        if (m_scriptEventHandlers.Count == 0 || entity.IsDisposed)
            return;

        ZWorldEvent worldEvent = new() { Thing = ZEntityRef.From(entity) };

        for (int i = 0; i < m_scriptEventHandlers.Count; i++)
            m_scriptEventHandlers[i].WorldThingDestroyed(worldEvent);
    }

    internal void NotifyScriptThingDied(Entity entity)
    {
        if (m_scriptEventHandlers.Count == 0 || entity.IsDisposed)
            return;

        ZWorldEvent worldEvent = new() { Thing = ZEntityRef.From(entity) };

        for (int i = 0; i < m_scriptEventHandlers.Count; i++)
            m_scriptEventHandlers[i].WorldThingDied(worldEvent);
    }
}
