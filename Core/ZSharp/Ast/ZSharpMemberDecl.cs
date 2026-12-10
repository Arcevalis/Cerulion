using System;
using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

/// <summary>
/// Modifiers written before a class member. They are parsed generically: the
/// semantic layer decides which combinations are valid, so an unsupported
/// combination is reported with a source location instead of being a parse
/// error.
/// </summary>
[Flags]
public enum ZSharpMemberModifier
{
    None = 0,
    Static = 1 << 0,
    Const = 1 << 1,
    ReadOnly = 1 << 2,
    Private = 1 << 3,
    Protected = 1 << 4,
    Public = 1 << 5,
    Virtual = 1 << 6,
    Override = 1 << 7,
    Final = 1 << 8,
    Abstract = 1 << 9,
    Native = 1 << 10,
    Action = 1 << 11,
    Ui = 1 << 12,
    Play = 1 << 13
}

/// <summary>
/// A type as written, for example <c>int</c>, <c>name</c>, <c>Vector3</c> or a
/// class name. Types are resolved case insensitively in the semantic layer,
/// which is also where unknown type names are reported.
/// </summary>
public sealed class ZSharpTypeName
{
    public readonly string Name;
    public readonly ZSharpSpan Span;

    public ZSharpTypeName(string name, ZSharpSpan span)
    {
        Name = name;
        Span = span;
    }

    public override string ToString() => Name;
}

/// <summary>A parameter with an optional default value.</summary>
public sealed class ZSharpParameterDecl
{
    public readonly ZSharpTypeName Type;
    public readonly string Name;
    public readonly ZSharpExpression? DefaultValue;
    public readonly ZSharpSpan Span;

    /// <summary>
    /// True when the parameter is declared <c>out</c> or <c>inout</c>. The callee may write
    /// through such a parameter and the caller sees it, which this engine implements by
    /// sharing the object rather than by passing its storage.
    /// </summary>
    public readonly bool IsOut;

    public ZSharpParameterDecl(ZSharpTypeName type, string name, ZSharpExpression? defaultValue, ZSharpSpan span,
        bool isOut = false)
    {
        Type = type;
        Name = name;
        DefaultValue = defaultValue;
        Span = span;
        IsOut = isOut;
    }
}

/// <summary>A <c>var</c>-less field declaration such as <c>int counter;</c>.</summary>
public sealed class ZSharpFieldDecl
{
    public readonly string Name;
    public readonly ZSharpTypeName Type;
    public readonly ZSharpMemberModifier Modifiers;
    public readonly ZSharpExpression? Initializer;
    public readonly ZSharpSpan Span;

    public ZSharpFieldDecl(string name, ZSharpTypeName type, ZSharpMemberModifier modifiers, ZSharpExpression? initializer,
        ZSharpSpan span)
    {
        Name = name;
        Type = type;
        Modifiers = modifiers;
        Initializer = initializer;
        Span = span;
    }

    public bool IsStatic => (Modifiers & ZSharpMemberModifier.Static) != 0;
}

/// <summary>
/// A method declaration. <see cref="Body"/> is null for <c>native</c> and
/// <c>abstract</c> methods, which M1 does not execute.
/// </summary>
public sealed class ZSharpMethodDecl
{
    public readonly string Name;
    public readonly ZSharpTypeName ReturnType;
    public readonly ZSharpMemberModifier Modifiers;
    public readonly List<ZSharpParameterDecl> Parameters;
    public readonly ZSharpBlockStatement? Body;
    public readonly ZSharpSpan Span;

    public ZSharpMethodDecl(string name, ZSharpTypeName returnType, ZSharpMemberModifier modifiers,
        List<ZSharpParameterDecl> parameters, ZSharpBlockStatement? body, ZSharpSpan span)
    {
        Name = name;
        ReturnType = returnType;
        Modifiers = modifiers;
        Parameters = parameters;
        Body = body;
        Span = span;
    }

    public bool IsStatic => (Modifiers & ZSharpMemberModifier.Static) != 0;
    public bool IsVirtual => (Modifiers & ZSharpMemberModifier.Virtual) != 0;
    public bool IsOverride => (Modifiers & ZSharpMemberModifier.Override) != 0;
    public bool IsNative => (Modifiers & ZSharpMemberModifier.Native) != 0;
    public bool IsAbstract => (Modifiers & ZSharpMemberModifier.Abstract) != 0;
}
