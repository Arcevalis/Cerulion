using System.Collections.Generic;

namespace Cerulion.ZSharp.Diagnostics;

/// <summary>
/// Collects diagnostics for one compilation unit. A unit keeps going after an
/// error; only the construct that failed is dropped so a single typo cannot
/// take down an entire mod stack.
/// </summary>
public sealed class ZSharpDiagnosticBag
{
    /// <summary>
    /// Upper bound on collected diagnostics. Mod content is untrusted, and a
    /// single malformed megabyte can otherwise produce one diagnostic per
    /// character and flood both memory and the log.
    /// </summary>
    private const int MaxDiagnostics = 250;

    private readonly List<ZSharpDiagnostic> m_diagnostics = [];
    private int m_suppressed;

    public IReadOnlyList<ZSharpDiagnostic> Diagnostics => m_diagnostics;
    public int Count => m_diagnostics.Count;

    public int ErrorCount
    {
        get
        {
            int count = 0;
            foreach (var diagnostic in m_diagnostics)
            {
                if (diagnostic.Severity == ZSharpSeverity.Error)
                    count++;
            }

            return count;
        }
    }

    public int WarningCount
    {
        get
        {
            int count = 0;
            foreach (var diagnostic in m_diagnostics)
            {
                if (diagnostic.Severity == ZSharpSeverity.Warning)
                    count++;
            }

            return count;
        }
    }

    public bool HasErrors => ErrorCount > 0;

    /// <summary>
    /// Diagnostics dropped because <see cref="MaxDiagnostics"/> was reached.
    /// </summary>
    public int SuppressedCount => m_suppressed;

    public void Add(ZSharpSeverity severity, string code, string message, ZSharpSpan span)
    {
        if (m_diagnostics.Count >= MaxDiagnostics)
        {
            m_suppressed++;
            return;
        }

        m_diagnostics.Add(new ZSharpDiagnostic(severity, code, message, span));
    }

    public void Error(string code, string message, ZSharpSpan span) =>
        Add(ZSharpSeverity.Error, code, message, span);

    public void Warning(string code, string message, ZSharpSpan span) =>
        Add(ZSharpSeverity.Warning, code, message, span);

    public void Info(string code, string message, ZSharpSpan span) =>
        Add(ZSharpSeverity.Info, code, message, span);

    public IReadOnlyList<ZSharpDiagnostic> WithSeverity(ZSharpSeverity severity)
    {
        List<ZSharpDiagnostic> results = [];
        foreach (var diagnostic in m_diagnostics)
        {
            if (diagnostic.Severity == severity)
                results.Add(diagnostic);
        }

        return results;
    }
}
