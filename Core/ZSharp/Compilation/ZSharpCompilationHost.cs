using System;

namespace Cerulion.ZSharp.Compilation;

/// <summary>
/// Process wide compiler configuration. The composition root (Client, or the test
/// host) installs a backend once at startup; everything downstream only asks
/// whether one is available.
/// </summary>
/// <remarks>
/// A publish that cannot generate code (NativeAOT) simply never installs a
/// backend, which is how script execution is compiled out without a single
/// conditional compilation directive in Core.
/// </remarks>
public static class ZSharpCompilationHost
{
    private static readonly object Sync = new();
    private static IZSharpCompilerBackend? s_backend;
    private static string? s_cacheDirectory;

    public static IZSharpCompilerBackend? Backend
    {
        get
        {
            lock (Sync)
                return s_backend;
        }
    }

    public static string? CacheDirectory
    {
        get
        {
            lock (Sync)
                return s_cacheDirectory;
        }
    }

    public static bool IsExecutionAvailable => Backend != null;

    /// <summary>
    /// Installs the backend and, optionally, the cache directory. Calling it
    /// twice replaces the previous backend, which tests use to simulate a build
    /// without script execution.
    /// </summary>
    public static void Install(IZSharpCompilerBackend backend, string? cacheDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(backend);

        lock (Sync)
        {
            s_backend = backend;
            s_cacheDirectory = cacheDirectory;
        }
    }

    /// <summary>Changes only the cache location, leaving the backend in place.</summary>
    public static void ConfigureCache(string? cacheDirectory)
    {
        lock (Sync)
            s_cacheDirectory = cacheDirectory;
    }

    /// <summary>Removes the backend and the cache configuration. Used by tests.</summary>
    public static void Reset()
    {
        lock (Sync)
        {
            s_backend = null;
            s_cacheDirectory = null;
        }
    }
}
