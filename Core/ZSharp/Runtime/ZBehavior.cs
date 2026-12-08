using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>Thrown when a script method runs out of execution budget.</summary>
public sealed class ZSharpBudgetExceededException : Exception
{
    public ZSharpBudgetExceededException() : base("Script execution budget exceeded")
    {
    }
}

/// <summary>Thrown by script code that fails at run time.</summary>
public sealed class ZSharpScriptException(string message) : Exception(message);

/// <summary>
/// Base class for the generated class of one ZScript actor class. The engine calls
/// the sealed entry points; script code overrides the <c>On...</c> methods.
/// </summary>
/// <remarks>
/// Every entry point is wrapped by <see cref="ZScriptHost"/>: a script that throws
/// or loops forever faults once, logs <c>ZS0020</c>, and is then inert, so a broken
/// mod cannot crash or hang the simulation thread.
/// </remarks>
public abstract class ZBehavior : ZScriptHost
{
    protected ZBehavior(ZEntityRef self)
    {
        Self = self;
    }

    /// <summary>
    /// The entity this behavior belongs to. A field, not a property: generated
    /// code writes native members through it, and a struct property would be a
    /// temporary (CS1612). <see cref="RunStateCode(int, ZEntityRef, ZEntityRef)"/>
    /// swaps it for the duration of one block, because a weapon sprite frame runs
    /// with the player pawn as <c>self</c> while the fields stay here.
    /// </summary>
    protected ZEntityRef Self;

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

    public void PostBeginPlay()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnPostBeginPlay();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    public void Tick()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnTick();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>
    /// Runs the scripted item effect for one tic. Only a hidden inventory effect
    /// entity calls this; the script sees it as <c>DoEffect</c>.
    /// </summary>
    public void DoEffect()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnDoEffect();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>
    /// Runs one inline state code block, dispatched by the ordinal the frame
    /// action carries. An actor frame is its own invoker, which is what the block
    /// sees when it reads <c>invoker</c>.
    /// </summary>
    public bool RunStateCode(int ordinal) => RunStateCode(ordinal, Self, Self);

    /// <summary>
    /// Runs one inline state code block with an explicit invoker. The block gets a
    /// fresh budget because it can loop.
    /// </summary>
    public bool RunStateCode(int ordinal, ZEntityRef invoker) => RunStateCode(ordinal, Self, invoker);

    /// <summary>
    /// Runs one inline state code block with an explicit <c>self</c> and
    /// <c>invoker</c>. A weapon sprite frame passes the player pawn as
    /// <paramref name="self"/> and the weapon as <paramref name="invoker"/>: that is
    /// the pair the reference's <c>CallAction</c> gives a psprite state, while the
    /// fields the block reads stay on this behavior. A player's own frame passes the
    /// player for both, which is the same handle the behavior already holds.
    /// </summary>
    public bool RunStateCode(int ordinal, ZEntityRef self, ZEntityRef invoker)
    {
        if (IsFaulted)
            return true;

        // Generated code reads `self` through the Self field, so the frame's own
        // self is swapped in for the duration of the block.
        ZEntityRef previousSelf = Self;
        Self = self;

        BeginStep();
        try
        {
            return OnStateCode(ordinal, invoker);
        }
        catch (Exception e)
        {
            Fault(e);
            return true;
        }
        finally
        {
            Self = previousSelf;
        }
    }

    /// <summary>
    /// Runs the script's <c>OnDestroy</c> hook once and makes the behavior inert.
    /// The engine calls it before the entity handle is invalidated so the script
    /// can still reach the entity it belongs to.
    /// </summary>
    public void NotifyDestroyed()
    {
        if (IsFaulted)
            return;

        BeginStep();
        try
        {
            OnDestroyed();
        }
        catch (Exception e)
        {
            Fault(e);
        }

        MarkInert();
    }

    /// <summary>Called when the entity is destroyed. The behavior does nothing afterwards.</summary>
    public void Destroy() => MarkInert();

    protected virtual void OnInitialize()
    {
    }

    protected virtual void OnPostBeginPlay()
    {
    }

    protected virtual void OnTick()
    {
    }

    protected virtual void OnDoEffect()
    {
    }

    /// <summary>
    /// Runs one inline state code block. Generated classes override this with a
    /// switch over their block ordinals; the default does nothing.
    /// </summary>
    protected virtual bool OnStateCode(int ordinal, ZEntityRef invoker) => true;

    protected virtual void OnDestroyed()
    {
    }
}
