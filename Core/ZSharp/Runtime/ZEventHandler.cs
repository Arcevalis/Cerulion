using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// One thing an engine event refers to. A script sees this as
/// <c>WorldEvent</c>; only the members the tier 1 library exposes are modelled.
/// </summary>
public sealed class ZWorldEvent
{
    /// <summary>The entity the event is about.</summary>
    public ZEntityRef Thing;
}

/// <summary>
/// Base class for the generated class of one ZScript <c>EventHandler</c>. Unlike
/// <see cref="ZBehavior"/> it has no entity: one instance exists per world and the
/// engine calls its hooks for world level events.
/// </summary>
public abstract class ZEventHandler : ZScriptHost
{
    public void Initialize()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnInitialize();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void WorldLoaded()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldLoaded();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void WorldUnloading()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnWorldUnloading();
        }
        catch (Exception e)
        {
            Fault(e);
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

    protected virtual void OnInitialize()
    {
    }

    protected virtual void OnWorldLoaded()
    {
    }

    protected virtual void OnWorldUnloading()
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
}
