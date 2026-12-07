using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

/// <summary>
/// A <c>default</c> block entry. Flags carry no value; properties carry one or
/// more arguments exactly as written (after constant folding).
/// </summary>
public sealed class ZSharpDefaultEntry
{
    public enum EntryKind
    {
        Flag,
        Property
    }

    public readonly EntryKind Kind;
    public readonly string Name;
    public readonly bool FlagValue;
    public readonly List<ZSharpValue> Arguments;
    public readonly ZSharpSpan Span;

    private ZSharpDefaultEntry(EntryKind kind, string name, bool flagValue, List<ZSharpValue> arguments, ZSharpSpan span)
    {
        Kind = kind;
        Name = name;
        FlagValue = flagValue;
        Arguments = arguments;
        Span = span;
    }

    public static ZSharpDefaultEntry CreateFlag(string name, bool value, ZSharpSpan span) =>
        new(EntryKind.Flag, name, value, [], span);

    public static ZSharpDefaultEntry CreateProperty(string name, List<ZSharpValue> arguments, ZSharpSpan span) =>
        new(EntryKind.Property, name, false, arguments, span);
}

/// <summary>
/// An unsupported construct that was parsed (so the rest of the class still
/// loads) but deliberately ignored.
/// </summary>
public sealed class ZSharpUnsupportedConstruct
{
    public readonly string Keyword;
    public readonly ZSharpSpan Span;

    public ZSharpUnsupportedConstruct(string keyword, ZSharpSpan span)
    {
        Keyword = keyword;
        Span = span;
    }
}

public sealed class ZSharpClassDecl
{
    public readonly string Name;
    public string? ParentName;
    public string? Replaces;
    public bool IsAbstract;
    public bool IsFinal;
    public bool IsNative;
    public bool HasErrors;

    /// <summary>
    /// How many inline state code blocks the class contains. The id each frame
    /// carries is unique to the whole compilation unit (see
    /// <see cref="Parser.ZSharpParseContext.StateCodeCount"/>), so this is a count
    /// for tooling and tests, not an ordinal.
    /// </summary>
    public int StateCodeCount;

    /// <summary>
    /// Set when the class contains a member that the parser could read but the
    /// build cannot execute, such as an array field or a <c>foreach</c>. The
    /// actor definition still loads, but the class gets no script behavior,
    /// because a half applied class looks like an engine bug.
    /// </summary>
    public bool HasUncompilableMembers;

    public readonly List<ZSharpDefaultEntry> DefaultEntries = [];
    public readonly List<ZSharpFieldDecl> Fields = [];
    public readonly List<ZSharpMethodDecl> Methods = [];
    public ZSharpStatesBlock? States;
    public readonly List<ZSharpUnsupportedConstruct> Unsupported = [];
    public readonly ZSharpSpan Span;

    public ZSharpClassDecl(string name, ZSharpSpan span)
    {
        Name = name;
        Span = span;
    }
}
