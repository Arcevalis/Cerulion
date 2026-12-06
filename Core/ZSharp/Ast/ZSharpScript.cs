using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

/// <summary>
/// The declarations collected from one or more ZScript source files. Include
/// directives are expanded in place, so the order of
/// <see cref="Classes"/> matches the order a ZDoom style frontend would see.
/// </summary>
public sealed class ZSharpScript
{
    public string? Version;
    public readonly List<ZSharpClassDecl> Classes = [];
    public readonly List<ZSharpEnumDecl> Enums = [];
    public readonly List<ZSharpConstDecl> Constants = [];
    public readonly Dictionary<string, ZSharpConstantValue> ConstantLookup = new(System.StringComparer.OrdinalIgnoreCase);
    public readonly Dictionary<string, ZSharpClassDecl> ClassLookup = new(System.StringComparer.OrdinalIgnoreCase);
    public readonly List<string> Sources = [];
}
