using System;

namespace Cerulion.ZSharp.Compilation;

/// <summary>
/// The naming contract between the frontend and whatever backend generates code.
/// Core resolves generated types by these names, so a backend that does not follow
/// them cannot be loaded.
/// </summary>
public static class ZSharpGeneratedContract
{
    public const string Namespace = "Cerulion.ZSharp.Generated";

    /// <summary>The generated class for one behavior slot.</summary>
    public static string ClassName(int slot) =>
        $"ZsClass{slot.ToString(System.Globalization.CultureInfo.InvariantCulture)}";

    /// <summary>The full type name of a generated class.</summary>
    public static string TypeName(int slot) => $"{Namespace}.{ClassName(slot)}";

    /// <summary>The base class name of the generated type itself.</summary>
    public const string RuntimeBaseType = "ZBehavior";

    public static string Describe(Type behaviorType) => behaviorType.FullName ?? behaviorType.Name;
}
