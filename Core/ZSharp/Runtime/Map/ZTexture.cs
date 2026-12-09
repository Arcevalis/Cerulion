using System;
using System.Collections.Generic;
using Cerulion.Resources;
using Cerulion.Util;
using Cerulion.World;
using Cerulion.ZSharp.Diagnostics;
using NLog;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// Resolves the texture and flat names a script writes into engine texture handles.
/// </summary>
/// <remarks>
/// A script's <c>TextureID</c> is a string here, so a write has to be looked up in the
/// namespace the matching read reports: a sector plane reads and writes
/// <see cref="ResourceNamespace.Flats"/>, a side's wall reads and writes
/// <see cref="ResourceNamespace.Textures"/>. A name the mapset does not define is a
/// warning rather than a silent clear, because leaving the surface as it was is the
/// least surprising result when the author mistyped a name. The reference has no
/// equivalent: it is handed a handle the mod already resolved, so an unknown name
/// cannot reach it.
/// </remarks>
internal static class ZTexture
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private static readonly HashSet<string> s_reported = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Resolves <paramref name="name"/>, or false when the name is not defined.</summary>
    public static bool TryResolve(string? name, ResourceNamespace resourceNamespace, out int handle)
    {
        handle = Constants.NoTextureIndex;

        // An empty string is what an unassigned TextureID holds, so it is "no name" rather
        // than a name the mapset lacks: there is nothing to warn about.
        if (string.IsNullOrEmpty(name))
            return false;

        Texture texture = WorldStatic.World.TextureManager.GetTexture(name, resourceNamespace);

        // The lookup falls back to the "no texture" one. An explicit "-" is a real write
        // (it clears the surface), so only an unresolved name is refused.
        if (texture.Index == Constants.NoTextureIndex &&
            !name.Equals(Constants.NoTexture, StringComparison.OrdinalIgnoreCase))
        {
            Report(name, resourceNamespace);
            return false;
        }

        handle = texture.Index;
        return true;
    }

    /// <summary>Warns once per name, so a per tic write cannot flood the log.</summary>
    private static void Report(string name, ResourceNamespace resourceNamespace)
    {
        lock (s_reported)
        {
            if (!s_reported.Add(name))
                return;
        }

        Log.Warn("{0}: ZScript wrote the {1} name '{2}', which is not defined; the write was ignored",
            ZSharpDiagnosticCode.UnsupportedConstruct,
            resourceNamespace == ResourceNamespace.Flats ? "flat" : "wall texture", name);
    }
}
