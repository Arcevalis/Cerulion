using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// One thing an engine event refers to. A script sees this as
/// <c>WorldEvent</c>; only the members the tier 1 library exposes are modelled.
/// </summary>
public sealed class ZWorldEvent
{
    /// <summary>The entity the event is about, or an invalid handle when it has none.</summary>
    public ZEntityRef Thing;

    /// <summary>
    /// True when the world was rebuilt from a serialized model rather than loaded
    /// fresh, for <c>WorldLoaded</c>. That covers a save game and a state
    /// preserving map restart, which are the two cases a handler wants to skip its
    /// setup for.
    /// </summary>
    public bool IsSaveGame;

    /// <summary>True when a hub level is re-entered. This engine has no hubs, so it is always false.</summary>
    public bool IsReopen;
}

/// <summary>
/// Base class for the generated class of one ZScript <c>EventHandler</c>. Unlike
/// <see cref="ZBehavior"/> it has no entity: one instance exists per world and the
/// engine calls its hooks for world level events.
/// </summary>
public abstract class ZEventHandler : ZWorldScriptObject
{
    public void WorldLoaded(ZWorldEvent e)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldLoaded(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    public void WorldUnloaded(ZWorldEvent e)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldUnloaded(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    public void WorldTick()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldTick();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void WorldThingSpawned(ZWorldEvent e)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldThingSpawned(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    public void WorldThingDestroyed(ZWorldEvent e)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldThingDestroyed(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    public void WorldThingDied(ZWorldEvent e)
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldThingDied(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    /// <summary>
    /// Drawn over the 3D view but under the HUD, at the start of the HUD pass.
    /// </summary>
    public void RenderUnderlay(ZRenderEvent e)
    {
        if (IsFaulted || ZScreen.Current == null)
            return;

        BeginStep();
        try
        {
            OnRenderUnderlay(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    /// <summary>
    /// Drawn over everything, at the end of the HUD pass.
    /// </summary>
    public void RenderOverlay(ZRenderEvent e)
    {
        if (IsFaulted || ZScreen.Current == null)
            return;

        BeginStep();
        try
        {
            OnRenderOverlay(e);
        }
        catch (Exception exception)
        {
            Fault(exception);
        }
    }

    protected virtual void OnWorldLoaded(ZWorldEvent e)
    {
    }

    protected virtual void OnWorldUnloaded(ZWorldEvent e)
    {
    }

    protected virtual void OnWorldTick()
    {
    }

    protected virtual void OnWorldThingSpawned(ZWorldEvent e)
    {
    }

    protected virtual void OnWorldThingDestroyed(ZWorldEvent e)
    {
    }

    protected virtual void OnWorldThingDied(ZWorldEvent e)
    {
    }

    protected virtual void OnRenderUnderlay(ZRenderEvent e)
    {
    }

    protected virtual void OnRenderOverlay(ZRenderEvent e)
    {
    }
}
