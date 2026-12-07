using System;
using System.Collections.Generic;
using Cerulion.Models;
using Cerulion.ZSharp.Runtime;
using Cerulion.World.Entities;

namespace Cerulion.World;

/// <summary>
/// World level script events. A script class that extends <c>EventHandler</c> is
/// instantiated once per world and receives the engine events ZScript exposes,
/// which is how a mod can react to things spawning without an actor of its own.
/// </summary>
public abstract partial class WorldBase
{
    private readonly List<ZEventHandler> m_scriptEventHandlers = [];

    /// <summary>The scripted world event handlers of this world, in declaration order.</summary>
    public IReadOnlyList<ZEventHandler> ScriptEventHandlers => m_scriptEventHandlers;

    /// <summary>
    /// Instantiates every scripted world event handler and tells it the world is
    /// loaded. Called once the entities exist, because a handler may look at them.
    /// A loaded save restores each handler's fields before its first event.
    /// </summary>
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
        foreach (ZEventHandler handler in ArchiveCollection.Definitions.ZScript.Runtime.CreateEventHandlers())
        {
            handler.Initialize();

            if (savedStates != null && savedStates.TryGetValue(handler.ScriptClassName, out byte[]? saved))
                handler.LoadState(saved);

            m_scriptEventHandlers.Add(handler);
        }

        // A world rebuilt from a serialized model (a save game, or a map restart
        // that carries state) is not a fresh map, and the event says so: the usual
        // `if (e.IsSaveGame) return;` guard skips setup the restored world has.
        ZWorldEvent loaded = new() { IsSaveGame = states != null };

        foreach (ZEventHandler handler in m_scriptEventHandlers)
            handler.WorldLoaded(loaded);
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
