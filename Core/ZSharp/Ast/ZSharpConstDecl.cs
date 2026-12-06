using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

public sealed class ZSharpConstDecl
{
    public readonly string Name;
    public readonly string? TypeName;
    public readonly ZSharpConstantValue Value;
    public readonly ZSharpSpan Span;

    public ZSharpConstDecl(string name, string? typeName, ZSharpConstantValue value, ZSharpSpan span)
    {
        Name = name;
        TypeName = typeName;
        Value = value;
        Span = span;
    }
}

public sealed class ZSharpEnumMember
{
    public readonly string Name;
    public readonly long Value;
    public readonly ZSharpSpan Span;

    public ZSharpEnumMember(string name, long value, ZSharpSpan span)
    {
        Name = name;
        Value = value;
        Span = span;
    }
}

public sealed class ZSharpEnumDecl
{
    public readonly string Name;
    public readonly string? TypeName;
    public readonly List<ZSharpEnumMember> Members = [];
    public readonly ZSharpSpan Span;

    public ZSharpEnumDecl(string name, string? typeName, ZSharpSpan span)
    {
        Name = name;
        TypeName = typeName;
        Span = span;
    }

    public ZSharpEnumMember? FindMember(string name)
    {
        foreach (var member in Members)
        {
            if (string.Equals(member.Name, name, System.StringComparison.OrdinalIgnoreCase))
                return member;
        }

        return null;
    }
}
