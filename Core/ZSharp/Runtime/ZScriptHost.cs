using System;
using System.Collections.Generic;
using System.IO;
using Cerulion.ZSharp.Diagnostics;
using NLog;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// Shared execution guard for generated script classes. Every entry point the
/// engine calls resets a work budget, runs the script hook inside a catch, and
/// disables the host if it throws or runs away.
/// </summary>
/// <remarks>
/// Both an actor behavior and a world event handler use this: they differ in the
/// hooks they expose, not in how they are protected from a broken mod.
/// </remarks>
public abstract class ZScriptHost
{
    /// <summary>
    /// Work units a host may use per tick. Real scripts use thousands; this only
    /// has to be low enough that a runaway loop is noticed quickly and high enough
    /// that ordinary code never trips it.
    /// </summary>
    private const long TickBudget = 2_000_000;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>
    /// Budget for script functions that have no instance, charged by
    /// <see cref="StepStaticBudget"/>. It is per thread, like the instance budget
    /// is per host, because the simulation is single threaded.
    /// </summary>
    [ThreadStatic]
    private static long s_staticBudget;

    private long m_budget;
    private bool m_faulted;

    /// <summary>The script class name, used in logs. Generated classes override it.</summary>
    public abstract string ScriptClassName { get; }

    public bool IsFaulted => m_faulted;

    /// <summary>
    /// Starts one engine called entry point: a fresh instance and static budget,
    /// and a fresh log allowance.
    /// </summary>
    protected void BeginStep()
    {
        m_budget = TickBudget;
        s_staticBudget = TickBudget;
        ZEntityRef.ResetLogBudget();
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

    /// <summary>Makes the host inert without running any further hook.</summary>
    protected void MarkInert() => m_faulted = true;

    /// <summary>
    /// Version of the state blob envelope. It changes when the envelope does, so
    /// an older save resets the fields instead of being read as fields.
    /// </summary>
    private const int StateFormatVersion = 2;

    /// <summary>
    /// The layout of the fields this host saves, generated from the class's saved
    /// field names and their declared types. A save records it, and a load compares
    /// it: a blob written by a different version of the class cannot be read
    /// positionally, so its fields are reset instead.
    /// </summary>
    /// <remarks>
    /// Zero means "this class saves nothing", which is every host whose generated
    /// class does not override it.
    /// </remarks>
    public virtual ulong StateLayoutSignature => 0;

    /// <summary>Class names whose incompatible save has already been reported.</summary>
    private static readonly HashSet<string> s_reportedResets = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object s_resetLock = new();

    /// <summary>
    /// Serializes the fields this host owns so a save keeps them. The format
    /// belongs to the generated class; only the same class layout can read it back.
    /// </summary>
    public byte[] SaveState()
    {
        if (m_faulted)
            return [];

        using MemoryStream stream = new();
        using BinaryWriter writer = new(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(StateFormatVersion);
        writer.Write(StateLayoutSignature);
        SaveScriptState(writer);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>
    /// Restores the fields a save carried. A blob this class cannot read resets the
    /// fields instead of throwing into the save loader: an envelope it does not know
    /// means the save predates a change to the class (or to the state format), so the
    /// initializers are the only values that describe the class as it is now. A body
    /// that cannot be read after a valid envelope still faults the host, because that
    /// is a broken save rather than a changed class.
    /// </summary>
    public void LoadState(byte[] state)
    {
        if (m_faulted || state.Length == 0)
            return;

        try
        {
            using MemoryStream stream = new(state, writable: false);
            using BinaryReader reader = new(stream);

            if (reader.ReadInt32() != StateFormatVersion)
            {
                ReportReset("an incompatible script state format");
                return;
            }

            if (reader.ReadUInt64() != StateLayoutSignature)
            {
                ReportReset("a different version of this class");
                return;
            }

            LoadScriptState(reader);
        }
        catch (Exception e)
        {
            Fault(e);
        }
    }

    /// <summary>
    /// Logs that a saved state was dropped, once per class rather than once per entity,
    /// so a save with many instances of a changed class writes one line.
    /// </summary>
    private void ReportReset(string reason)
    {
        lock (s_resetLock)
        {
            if (!s_reportedResets.Add(ScriptClassName))
                return;
        }

        Logger.Warn("{0}: ZScript class '{1}' was saved by {2}; its fields were reset to their initializers",
            ZSharpDiagnosticCode.ScriptStateReset, ScriptClassName, reason);
    }

    /// <summary>Generated classes append their own instance fields after <c>base</c>.</summary>
    protected virtual void SaveScriptState(BinaryWriter writer)
    {
    }

    /// <summary>Generated classes read their own instance fields in the same order.</summary>
    protected virtual void LoadScriptState(BinaryReader reader)
    {
    }

    /// <summary>Logs one fault and disables the host. The first fault is the only one logged.</summary>
    protected void Fault(Exception e)
    {
        m_faulted = true;

        if (e is ZSharpBudgetExceededException)
        {
            Logger.Error("{0}: ZScript class '{1}' exceeded its execution budget and was disabled",
                ZSharpDiagnosticCode.RuntimeFault, ScriptClassName);
            return;
        }

        if (e is ZSharpScriptException)
        {
            Logger.Error("{0}: ZScript class '{1}' failed: {2}",
                ZSharpDiagnosticCode.RuntimeFault, ScriptClassName, e.Message);
            return;
        }

        Logger.Error(e, "{0}: ZScript class '{1}' failed and was disabled",
            ZSharpDiagnosticCode.RuntimeFault, ScriptClassName);
    }
}
