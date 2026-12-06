using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Compilation;

/// <summary>
/// Content addressed cache for compiled script assemblies. The key covers the
/// engine version, the backend name and version, and every source file, so a
/// stale assembly is never loaded after an upgrade or a backend change.
/// </summary>
/// <remarks>
/// Cache problems are never fatal: a read or write failure is recorded in
/// <see cref="LastError"/> and the build continues without the cache.
/// </remarks>
public sealed class ZSharpCompilationCache(string? directory, bool enabled = true)
{
    private const int MaxEntries = 32;

    private readonly string? m_directory = string.IsNullOrWhiteSpace(directory) ? null : directory;

    public bool Enabled { get; } = enabled && !string.IsNullOrWhiteSpace(directory);

    public string? Directory => m_directory;

    /// <summary>The most recent IO problem, or null. Reported as ZS0019 by the caller.</summary>
    public string? LastError { get; private set; }

    public static ZSharpCompilationCache Disabled => new(null, enabled: false);

    /// <summary>
    /// Key for one compilation unit. Lengths are included so two different source
    /// sets cannot hash to the same input by moving characters between files.
    /// </summary>
    public static string ComputeKey(IEnumerable<ZSharpSourceFile> sources, string backendName, string backendVersion,
        string engineVersion)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        Append(hash, engineVersion);
        Append(hash, backendName);
        Append(hash, backendVersion);

        foreach (var source in sources)
        {
            Append(hash, source.Name);
            Append(hash, source.Text);
        }

        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    private static void Append(IncrementalHash hash, string value)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        byte[] length = BitConverter.GetBytes(bytes.Length);
        hash.AppendData(length);
        hash.AppendData(bytes);
    }

    public bool TryRead(string key, out byte[] assemblyBytes, out string? source)
    {
        assemblyBytes = [];
        source = null;

        if (!Enabled || m_directory == null)
            return false;

        try
        {
            string assemblyPath = PathFor(key, "dll");
            if (!File.Exists(assemblyPath))
                return false;

            assemblyBytes = File.ReadAllBytes(assemblyPath);

            string sourcePath = PathFor(key, "cs");
            if (File.Exists(sourcePath))
                source = File.ReadAllText(sourcePath);

            return assemblyBytes.Length > 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = $"cannot read the script cache: {e.Message}";
            return false;
        }
    }

    public void Write(string key, byte[] assemblyBytes, string? source)
    {
        if (!Enabled || m_directory == null || assemblyBytes.Length == 0)
            return;

        try
        {
            string directory = m_directory;
            System.IO.Directory.CreateDirectory(directory);

            WriteAtomically(PathFor(key, "dll"), assemblyBytes);

            if (!string.IsNullOrEmpty(source))
                WriteAtomically(PathFor(key, "cs"), Encoding.UTF8.GetBytes(source));

            Prune(directory);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = $"cannot write the script cache: {e.Message}";
        }
    }

    /// <summary>Removes one entry, used when a cached assembly fails to load.</summary>
    public void Delete(string key)
    {
        if (m_directory == null)
            return;

        try
        {
            File.Delete(PathFor(key, "dll"));
            File.Delete(PathFor(key, "cs"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = $"cannot remove a stale script cache entry: {e.Message}";
        }
    }

    private static void WriteAtomically(string path, byte[] bytes)
    {
        string temporary = path + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        File.Move(temporary, path, overwrite: true);
    }

    private string PathFor(string key, string extension) =>
        Path.Combine(m_directory!, $"{key}.{extension}");

    /// <summary>
    /// Keeps the cache bounded. Best effort: a failure here must not fail the
    /// load, because the entry was already written.
    /// </summary>
    private static void Prune(string directory)
    {
        try
        {
            FileInfo[] files = [.. new DirectoryInfo(directory).GetFiles("*.dll")];
            if (files.Length <= MaxEntries)
                return;

            Array.Sort(files, (a, b) => a.LastWriteTimeUtc.CompareTo(b.LastWriteTimeUtc));

            int remove = files.Length - MaxEntries;
            for (int i = 0; i < remove; i++)
            {
                File.Delete(files[i].FullName);
                File.Delete(Path.ChangeExtension(files[i].FullName, ".cs"));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Ignored on purpose: the cache is an optimization.
        }
    }
}
