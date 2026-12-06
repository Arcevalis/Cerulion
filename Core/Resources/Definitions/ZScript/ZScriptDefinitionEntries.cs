using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Cerulion.Resources.Archives;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Archives.Entries;
using Cerulion.Util.Assertion;
using Cerulion.Util.Configs.Components;
using Cerulion.ZSharp;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Binding;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Parser;
using NLog;

namespace Cerulion.Resources.Definitions.ZScript;

/// <summary>
/// Collects <c>ZSCRIPT</c> lumps in archive load order, compiles them as one
/// unit, and adds the resulting classes to the DECORATE definition store before
/// the entity definition composer runs.
/// </summary>
public sealed class ZScriptDefinitionEntries
{
    public const string LumpName = "ZSCRIPT";

    /// <summary>
    /// Hard limit on one lump. Content above it is rejected before it is
    /// decoded, so a malformed archive cannot allocate hundreds of megabytes.
    /// </summary>
    private const int MaxSourceBytes = 16 * 1024 * 1024;

    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly ArchiveCollection m_archiveCollection;
    private readonly List<Entry> m_entries = [];
    private readonly Dictionary<string, Archive> m_sourceArchives = new(StringComparer.OrdinalIgnoreCase);
    private readonly ZSharpDiagnosticBag m_diagnostics = new();

    private bool m_bound;

    public ZScriptDefinitionEntries(ArchiveCollection archiveCollection, ConfigCompat config)
    {
        m_archiveCollection = archiveCollection;
        Enabled = config.EnableZScript.Value;
    }

    /// <summary>
    /// Classes whose parent resolved, so the definition composer can build
    /// them. Classes that failed to lower or whose parent is missing are not
    /// counted.
    /// </summary>
    public int ClassCount { get; private set; }

    public bool Enabled { get; }

    public void Add(Entry entry)
    {
        if (!Enabled)
            return;

        m_entries.Add(entry);
    }

    public void Bind()
    {
        if (m_bound || m_entries.Count == 0)
            return;

        m_bound = true;

        // Mod content is untrusted. Whatever happens while reading, parsing or
        // lowering, a script must never prevent the map from loading.
        try
        {
            BindCore();
        }
        catch (AssertionException)
        {
            throw;
        }
        catch (Exception e)
        {
            Log.Error(e, "ZScript: compilation failed, running without scripts");
        }
    }

    private void BindCore()
    {
        List<ZSharpSourceFile> sources = [];
        foreach (var entry in m_entries)
        {
            string? text = ReadText(entry);
            if (text == null)
                continue;

            m_sourceArchives[entry.Path.FullPath] = entry.Parent;
            sources.Add(new ZSharpSourceFile(entry.Path.FullPath, text));
        }

        if (sources.Count == 0)
            return;

        ZSharpScript script = ZSharpParser.Parse(sources, ResolveInclude, m_diagnostics);

        DecorateDefinitionSink sink = new(m_archiveCollection.Definitions.Decorate);
        int usable = new ZScriptClassBinder(m_diagnostics).TryBindAll(script.Classes, sink);

        ClassCount = usable;
        Report(script, usable);
    }

    private void Report(ZSharpScript script, int usable)
    {
        foreach (var diagnostic in m_diagnostics.Diagnostics)
        {
            if (diagnostic.Severity == ZSharpSeverity.Error)
                Log.Error(diagnostic.ToString());
            else if (diagnostic.Severity == ZSharpSeverity.Warning)
                Log.Warn(diagnostic.ToString());
            else
                Log.Info(diagnostic.ToString());
        }

        if (m_diagnostics.SuppressedCount > 0)
            Log.Error("ZScript: {0} further diagnostic(s) suppressed", m_diagnostics.SuppressedCount);

        Log.Info("ZScript: {0} usable class(es) from {1} source file(s) in {2} lump(s), version {3}, {4} error(s), {5} warning(s)",
            usable, script.Sources.Count, m_entries.Count, script.Version ?? "unspecified",
            m_diagnostics.ErrorCount, m_diagnostics.WarningCount);
    }

    private ZSharpSourceFile? ResolveInclude(string includingFile, string includePath)
    {
        // ZDoom resolves includes through the whole virtual file system, but a
        // mod's own archive is tried first so that a later mod cannot satisfy
        // an earlier mod's include by accident.
        if (m_sourceArchives.TryGetValue(includingFile, out Archive? archive))
        {
            foreach (string candidate in IncludeCandidates(includingFile, includePath))
            {
                Entry? local = FindInArchive(archive, candidate);
                ZSharpSourceFile? source = local != null ? ToSource(local) : null;
                if (source != null)
                    return source;
            }
        }

        foreach (string candidate in IncludeCandidates(includingFile, includePath))
        {
            Entry? entry = m_archiveCollection.FindEntryByPath(candidate);
            ZSharpSourceFile? source = entry != null ? ToSource(entry) : null;
            if (source != null)
                return source;
        }

        return null;
    }

    private ZSharpSourceFile? ToSource(Entry entry)
    {
        string? text = ReadText(entry);
        if (text == null)
            return null;

        m_sourceArchives[entry.Path.FullPath] = entry.Parent;
        return new ZSharpSourceFile(entry.Path.FullPath, text);
    }

    private static Entry? FindInArchive(Archive archive, string path)
    {
        foreach (var entry in archive.Entries)
        {
            if (entry.Path.FullPath.Equals(path, StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        return null;
    }

    private static IEnumerable<string> IncludeCandidates(string includingFile, string includePath)
    {
        string normalized = includePath.Replace('\\', '/').TrimStart('/');
        if (HasParentTraversal(normalized))
            yield break;

        // Relative to the including file first, then relative to the archive
        // root, which is what ZDoom does.
        string directory = Path.GetDirectoryName(includingFile.Replace('\\', '/')) ?? string.Empty;
        if (directory.Length > 0)
            yield return $"{directory}/{normalized}";

        yield return normalized;
    }

    private static bool HasParentTraversal(string path)
    {
        foreach (string segment in path.Split('/'))
        {
            if (segment == "..")
                return true;
        }

        return false;
    }

    private string? ReadText(Entry entry)
    {
        ZSharpSpan span = new(entry.Path.FullPath, 1, 1);

        try
        {
            using Stream stream = entry.GetStream();

            if (stream.CanSeek && stream.Length > MaxSourceBytes)
            {
                ReportTooLarge(entry, stream.Length, span);
                return null;
            }

            using MemoryStream buffer = new();
            byte[] chunk = new byte[81920];
            int total = 0;
            int read;

            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                total += read;
                if (total > MaxSourceBytes)
                {
                    ReportTooLarge(entry, total, span);
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, total);
        }
        catch (Exception e) when (e is not AssertionException)
        {
            Log.Error(e, "ZScript: cannot read '{0}'", entry.Path.FullPath);
            return null;
        }
    }

    private void ReportTooLarge(Entry entry, long size, ZSharpSpan span)
    {
        Log.Error("ZScript: '{0}' is {1} bytes, which exceeds the {2} byte limit; skipped",
            entry.Path.FullPath, size, MaxSourceBytes);
        m_diagnostics.Error(ZSharpDiagnosticCode.SourceTooLarge,
            $"'{entry.Path.FullPath}' is larger than {MaxSourceBytes / (1024 * 1024)} MiB and was skipped", span);
    }
}
