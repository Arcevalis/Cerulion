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
/// Base class for the generated class of one ZScript class. The engine calls the
/// sealed entry points; script code overrides the <c>On...</c> methods.
/// </summary>
/// <remarks>
/// Every entry point is wrapped: a script that throws or loops forever faults
/// once, logs <c>ZS0020</c>, and is then inert, so a broken mod cannot crash or
/// hang the simulation thread.
/// </remarks>
public abstract class ZBehavior
{
    /// <summary>
    /// Work units a behavior may use per tick. Real scripts use thousands; this
    /// only has to be low enough that a runaway loop is noticed quickly and high
    /// enough that ordinary code never trips it.
    /// </summary>
    private const long TickBudget = 2_000_000;

    private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();

    /// <summary>
    /// Budget for script functions that have no instance, charged by
    /// <see cref="StepStaticBudget"/>. It is per thread, like the instance budget
    /// is per behavior, because the simulation is single threaded and a static
    /// function can only run inside some behavior's entry point.
    /// </summary>
    [ThreadStatic]
    private static long s_staticBudget;

    private long m_budget;
    private bool m_faulted;

    protected ZBehavior(ZEntityRef self)
    {
        Self = self;
    }

    /// <summary>The script class name, used in logs. Generated classes override it.</summary>
    public abstract string ScriptClassName { get; }

    /// <summary>
    /// The entity this behavior belongs to. A field, not a property: generated
    /// code writes native members through it, and a struct property would be a
    /// temporary (CS1612).
    /// </summary>
    protected ZEntityRef Self;

    public bool IsFaulted => m_faulted;

    public void Initialize()
    {
        if (m_faulted)
            return;

        m_budget = TickBudget;
        s_staticBudget = TickBudget;
        ZEntityRef.ResetLogBudget();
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
        if (m_faulted)
            return;

        m_budget = TickBudget;
        s_staticBudget = TickBudget;
        ZEntityRef.ResetLogBudget();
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
        if (m_faulted)
            return;

        m_budget = TickBudget;
        s_staticBudget = TickBudget;
        ZEntityRef.ResetLogBudget();
        try
        {
            OnTick();
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>Called when the entity is destroyed. The behavior does nothing afterwards.</summary>
    public void Destroy() => m_faulted = true;

    protected virtual void OnInitialize()
    {
    }

    protected virtual void OnPostBeginPlay()
    {
    }

    protected virtual void OnTick()
    {
    }

    /// <summary>
    /// Charges one work unit. Generated code calls this at method entry, at every
    /// loop body and after <c>continue</c>, which covers every back edge, so an
    /// infinite loop or an unbounded recursion is stopped instead of hanging.
    /// </summary>
    protected void StepBudget()
    {
        if (--m_budget > 0)
            return;

        throw new ZSharpBudgetExceededException();
    }

    /// <summary>
    /// Charges one work unit for a static function. Same accounting as
    /// <see cref="StepBudget"/>, but a static function has no instance to charge.
    /// </summary>
    protected static void StepStaticBudget()
    {
        if (--s_staticBudget > 0)
            return;

        throw new ZSharpBudgetExceededException();
    }

    private void Fault(Exception e)
    {
        m_faulted = true;

        if (e is ZSharpBudgetExceededException)
        {
            Logger.Error("{0}: ZScript class '{1}' exceeded its execution budget and was disabled",
                Diagnostics.ZSharpDiagnosticCode.RuntimeFault, ScriptClassName);
            return;
        }

        if (e is ZSharpScriptException)
        {
            Logger.Error("{0}: ZScript class '{1}' failed: {2}",
                Diagnostics.ZSharpDiagnosticCode.RuntimeFault, ScriptClassName, e.Message);
            return;
        }

        Logger.Error(e, "{0}: ZScript class '{1}' failed and was disabled",
            Diagnostics.ZSharpDiagnosticCode.RuntimeFault, ScriptClassName);
    }
}
