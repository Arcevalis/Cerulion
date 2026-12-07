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
using Cerulion.ZSharp.Compilation;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Parser;
using Cerulion.ZSharp.Runtime;
using Cerulion.ZSharp.Semantic;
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
    private readonly ConfigCompat m_config;
    private readonly List<Entry> m_entries = [];
    private readonly Dictionary<string, Archive> m_sourceArchives = new(StringComparer.OrdinalIgnoreCase);
    private readonly ZSharpDiagnosticBag m_diagnostics = new();

    /// <summary>
    /// Every source that was actually read, roots first and then each expanded
    /// include. The compilation cache hashes exactly this list, so editing an
    /// included file invalidates the cached assembly.
    /// </summary>
    private readonly List<ZSharpSourceFile> m_sources = [];
    private readonly HashSet<string> m_sourceKeys = new(StringComparer.Ordinal);

    private bool m_bound;
    private double m_compileMilliseconds;

    public ZScriptDefinitionEntries(ArchiveCollection archiveCollection, ConfigCompat config)
    {
        m_archiveCollection = archiveCollection;
        m_config = config;
        Enabled = config.EnableZScript.Value;
    }

    /// <summary>
    /// Classes whose parent resolved, so the definition composer can build
    /// them. Classes that failed to lower or whose parent is missing are not
    /// counted.
    /// </summary>
    public int ClassCount { get; private set; }

    /// <summary>
    /// The compiled script unit. <see cref="ZSharpRuntime.None"/> when the mod has
    /// no executable code, when execution is unavailable in this build, or when
    /// the unit failed to compile; declarations load either way.
    /// </summary>
    public ZSharpRuntime Runtime { get; private set; } = ZSharpRuntime.None;

    /// <summary>
    /// Script classes that run: actors with a behavior plus world event handlers,
    /// which have no entity but do execute.
    /// </summary>
    public int ExecutableClassCount { get; private set; }

    /// <summary>
    /// Files that make up the compilation unit: the root lumps plus every file an
    /// <c>#include</c> expanded. The compilation cache is keyed by exactly these.
    /// </summary>
    public int SourceCount => m_sources.Count;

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

            // Diagnostics are the mod author's only clue about what went wrong, so
            // they are reported on the failure path too.
            ReportDiagnostics();
        }
    }

    private void BindCore()
    {
        foreach (var entry in m_entries)
        {
            string? text = ReadText(entry);
            if (text == null)
                continue;

            AddSource(entry, text);
        }

        if (m_sources.Count == 0)
            return;

        // The resolver appends to m_sources while parsing, so the roots are copied
        // out first: iterating the same list that includes grow would read the
        // includes twice.
        ZSharpSourceFile[] roots = [.. m_sources];
        ZSharpScript script = ZSharpParser.Parse(roots, ResolveInclude, m_diagnostics);

        DecorateDefinitionSink sink = new(m_archiveCollection.Definitions.Decorate);
        int usable = new ZScriptClassBinder(m_diagnostics).TryBindAll(script.Classes, sink);

        ClassCount = usable;

        // Declarations are already in the definition store at this point, so a
        // failure below removes script execution and nothing else.
        try
        {
            ZSharpBoundTree tree = new ZSharpSemanticBinder(m_diagnostics, sink,
                m_archiveCollection.Definitions.CVarInfo.ByName).Bind(script, m_sources);

            System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
            Runtime = Compile(tree);
            stopwatch.Stop();
            m_compileMilliseconds = stopwatch.Elapsed.TotalMilliseconds;
            ExecutableClassCount = Runtime.Behaviors.Count + Runtime.EventHandlers.Count;
        }
        finally
        {
            Report(script, usable);
        }
    }

    private ZSharpRuntime Compile(ZSharpBoundTree tree)
    {
        ZSharpCompilationCache cache = new(ZSharpCompilationHost.CacheDirectory, m_config.EnableZScriptCache.Value);

        return new ZSharpCompiler(ZSharpCompilationHost.Backend, cache).Compile(tree, m_diagnostics);
    }

    private void Report(ZSharpScript script, int usable)
    {
        ReportDiagnostics();

        Log.Info("ZScript: {0} usable class(es), {1} executable class(es) from {2} source file(s) in {3} lump(s), version {4}, {5} error(s), {6} warning(s), {7:0.0} ms",
            usable, ExecutableClassCount, script.Sources.Count, m_entries.Count, script.Version ?? "unspecified",
            m_diagnostics.ErrorCount, m_diagnostics.WarningCount, m_compileMilliseconds);
    }

    private void ReportDiagnostics()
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
    }

    /// <summary>
    /// Records a source in read order. The key is the name plus the text, because
    /// two archives can legitimately hold different files at the same path.
    /// </summary>
    private void AddSource(Entry entry, string text)
    {
        m_sourceArchives[entry.Path.FullPath] = entry.Parent;

        if (m_sourceKeys.Add($"{entry.Path.FullPath}\0{text}"))
            m_sources.Add(new ZSharpSourceFile(entry.Path.FullPath, text));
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

        // An included file is part of the compilation unit, so it has to be
        // recorded as a source for the cache key to cover it.
        AddSource(entry, text);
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
