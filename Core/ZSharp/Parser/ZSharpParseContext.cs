using System.Collections.Generic;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// State shared by every file in one compilation unit, so constants and enums
/// declared in an include are visible to the file that included it.
/// </summary>
public sealed class ZSharpParseContext(ZSharpDiagnosticBag diagnostics, ZSharpIncludeResolver includeResolver)
{
    public readonly ZSharpDiagnosticBag Diagnostics = diagnostics;
    public readonly ZSharpIncludeResolver IncludeResolver = includeResolver;
    public readonly ZSharpScript Script = new();
    public readonly List<string> IncludeStack = [];

    public int TotalCharacters;

    /// <summary>
    /// The next inline state code id. It counts across the whole compilation unit, not
    /// per class, so a frame can never dispatch into another class's block just
    /// because both blocks are the first in their class. A behavior's switch contains
    /// only the ids of its own blocks and ignores the rest.
    /// </summary>
    public int StateCodeCount;

    public ZSharpConstantValue? LookupConstant(string name) =>
        Script.ConstantLookup.TryGetValue(name, out ZSharpConstantValue? value) ? value : null;

    public ZSharpClassDecl? LookupClass(string name) =>
        Script.ClassLookup.TryGetValue(name, out ZSharpClassDecl? value) ? value : null;
}
