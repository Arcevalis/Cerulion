using System;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// The types M1 can execute. Anything outside this set is reported by the
/// binder rather than guessed at, because a wrong type silently changes
/// gameplay.
/// </summary>
public enum ZSharpTypeKind
{
    Error,
    Void,
    Bool,
    Int,
    Uint,
    Float,
    Double,
    String,
    Name,
    Vector3,
    Vector2,

    /// <summary>
    /// A packed <c>0xAARRGGBB</c> color. It is an integer at run time, exactly as
    /// the reference port describes it ("this isn't really a class, and can be
    /// used as an integer"), so no identity and no null.
    /// </summary>
    Color,

    /// <summary>A texture name. The empty string means "no texture".</summary>
    TextureID,

    /// <summary>A font name, as understood by the archive collection.</summary>
    Font,

    Class,
    Null,

    /// <summary>A fixed size array of another type, as declared by <c>T x[] = { ... }</c>.</summary>
    Array,

    /// <summary>
    /// The boxed type of a <c>vararg</c> parameter. It only exists so the binder
    /// can accept any value in the trailing argument positions of a native call
    /// such as <c>Screen.DrawTexture</c> and box it.
    /// </summary>
    Variant
}

/// <summary>
/// A resolved type. Primitive types are shared singletons; class types are one
/// instance per <see cref="ZSharpClassInfo"/> so reference equality is a valid
/// fast path and <see cref="Equals(ZSharpTypeInfo)"/> is consistent with it.
/// </summary>
public sealed class ZSharpTypeInfo : IEquatable<ZSharpTypeInfo>
{
    public static readonly ZSharpTypeInfo Error = new(ZSharpTypeKind.Error, null, "<error>");
    public static readonly ZSharpTypeInfo Void = new(ZSharpTypeKind.Void, null, "void");
    public static readonly ZSharpTypeInfo Bool = new(ZSharpTypeKind.Bool, null, "bool");
    public static readonly ZSharpTypeInfo Int = new(ZSharpTypeKind.Int, null, "int");
    public static readonly ZSharpTypeInfo Uint = new(ZSharpTypeKind.Uint, null, "uint");
    public static readonly ZSharpTypeInfo Float = new(ZSharpTypeKind.Float, null, "float");
    public static readonly ZSharpTypeInfo Double = new(ZSharpTypeKind.Double, null, "double");
    public static readonly ZSharpTypeInfo String = new(ZSharpTypeKind.String, null, "string");
    public static readonly ZSharpTypeInfo Name = new(ZSharpTypeKind.Name, null, "name");
    public static readonly ZSharpTypeInfo Vector3 = new(ZSharpTypeKind.Vector3, null, "Vector3");
    public static readonly ZSharpTypeInfo Vector2 = new(ZSharpTypeKind.Vector2, null, "Vector2");
    public static readonly ZSharpTypeInfo Color = new(ZSharpTypeKind.Color, null, "Color");
    public static readonly ZSharpTypeInfo TextureId = new(ZSharpTypeKind.TextureID, null, "TextureID");
    public static readonly ZSharpTypeInfo Font = new(ZSharpTypeKind.Font, null, "Font");
    public static readonly ZSharpTypeInfo Null = new(ZSharpTypeKind.Null, null, "null");
    public static readonly ZSharpTypeInfo Variant = new(ZSharpTypeKind.Variant, null, "vararg");

    public readonly ZSharpTypeKind Kind;
    public readonly ZSharpClassInfo? Class;
    public readonly string DisplayName;

    /// <summary>The element type for an <see cref="ZSharpTypeKind.Array"/>.</summary>
    public readonly ZSharpTypeInfo? Element;

    private ZSharpTypeInfo(ZSharpTypeKind kind, ZSharpClassInfo? @class, string displayName,
        ZSharpTypeInfo? element = null)
    {
        Kind = kind;
        Class = @class;
        DisplayName = displayName;
        Element = element;
    }

    /// <summary>The array type with <paramref name="element"/> as its element type.</summary>
    public static ZSharpTypeInfo ForArray(ZSharpTypeInfo element) =>
        new(ZSharpTypeKind.Array, null, $"{element.DisplayName}[]", element);

    public static ZSharpTypeInfo ForClass(ZSharpClassInfo @class) =>
        new(ZSharpTypeKind.Class, @class, @class.Name);

    public bool IsError => Kind == ZSharpTypeKind.Error;
    public bool IsVoid => Kind == ZSharpTypeKind.Void;
    public bool IsClass => Kind == ZSharpTypeKind.Class;
    public bool IsNull => Kind == ZSharpTypeKind.Null;
    public bool IsArray => Kind == ZSharpTypeKind.Array;
    public bool IsVector => Kind is ZSharpTypeKind.Vector2 or ZSharpTypeKind.Vector3;

    /// <summary>A string-backed alias such as <c>TextureID</c> or <c>Font</c>.</summary>
    public bool IsTextAlias => Kind is ZSharpTypeKind.TextureID or ZSharpTypeKind.Font;

    public bool IsNumeric => Kind is ZSharpTypeKind.Int or ZSharpTypeKind.Uint or ZSharpTypeKind.Float or
        ZSharpTypeKind.Double;

    public bool IsIntegral => Kind is ZSharpTypeKind.Int or ZSharpTypeKind.Uint;

    /// <summary>Whether the type can be compared with <c>==</c> and <c>!=</c>.</summary>
    public bool IsComparable => IsNumeric || IsVector || IsTextAlias ||
        Kind is ZSharpTypeKind.Bool or ZSharpTypeKind.String or ZSharpTypeKind.Name or ZSharpTypeKind.Color or
            ZSharpTypeKind.Class or ZSharpTypeKind.Null;

    public bool Equals(ZSharpTypeInfo? other)
    {
        if (other is null)
            return false;

        if (ReferenceEquals(this, other))
            return true;

        if (Kind != other.Kind)
            return false;

        if (Kind == ZSharpTypeKind.Array)
            return Element!.Equals(other.Element);

        return Kind != ZSharpTypeKind.Class || ReferenceEquals(Class, other.Class);
    }

    public override bool Equals(object? obj) => Equals(obj as ZSharpTypeInfo);

    public override int GetHashCode() => Kind switch
    {
        ZSharpTypeKind.Class => HashCode.Combine(Kind, Class?.Name, Class?.GetHashCode()),
        ZSharpTypeKind.Array => HashCode.Combine(Kind, Element),
        _ => (int)Kind
    };

    public override string ToString() => DisplayName;
}

/// <summary>
/// Implicit conversion rules. M1 is deliberately strict: widening numbers only,
/// <c>null</c> to class types, and up-casts along the class hierarchy. Anything
/// else needs an explicit cast, so a mod cannot lose precision by accident.
/// </summary>
public static class ZSharpConversions
{
    public static bool CanImplicitlyConvert(ZSharpTypeInfo from, ZSharpTypeInfo to)
    {
        if (ReferenceEquals(from, to) || from.Equals(to))
            return true;

        // A reported error must not cascade into follow up diagnostics.
        if (from.IsError || to.IsError)
            return true;

        if (to.IsNull)
            return false;

        if (from.IsNull)
            return to.IsClass;

        if (from.IsClass && to.IsClass)
            return IsAssignableToClass(from.Class!, to.Class!);

        return from.Kind switch
        {
            ZSharpTypeKind.Int => to.Kind is ZSharpTypeKind.Float or ZSharpTypeKind.Double or ZSharpTypeKind.Color,
            ZSharpTypeKind.Uint => to.Kind is ZSharpTypeKind.Float or ZSharpTypeKind.Double or ZSharpTypeKind.Color,
            ZSharpTypeKind.Float => to.Kind == ZSharpTypeKind.Double,

            // A Color is an integer at run time, so either direction is free and a
            // mod may pass one where the reference declares an int.
            ZSharpTypeKind.Color => to.Kind is ZSharpTypeKind.Int or ZSharpTypeKind.Uint,

            // String literals are names wherever a name is expected, which is how
            // every ZScript mod writes name properties.
            ZSharpTypeKind.String => to.Kind is ZSharpTypeKind.Name or ZSharpTypeKind.TextureID or
                ZSharpTypeKind.Font,

            // A name widens to a string, which is how A_Log(myName) works, and a
            // texture or font is named by a string everywhere.
            ZSharpTypeKind.Name => to.Kind is ZSharpTypeKind.String or ZSharpTypeKind.TextureID or
                ZSharpTypeKind.Font,

            // TextureID and Font are string-backed aliases. The reference declares
            // both as constructible from a Name or a String, and reads one back as a
            // string whenever it prints it.
            ZSharpTypeKind.TextureID => to.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name,
            ZSharpTypeKind.Font => to.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name,
            _ => false
        };
    }

    /// <summary>
    /// True when <paramref name="source"/> is <paramref name="target"/> or one of
    /// its subclasses.
    /// </summary>
    public static bool IsAssignableToClass(ZSharpClassInfo source, ZSharpClassInfo target)
    {
        ZSharpClassInfo? current = source;
        while (current != null)
        {
            if (ReferenceEquals(current, target))
                return true;

            current = current.BaseClass;
        }

        return false;
    }

    /// <summary>
    /// The result type of an arithmetic operator, following the usual promotion
    /// to the widest operand.
    /// </summary>
    public static ZSharpTypeInfo Promote(ZSharpTypeInfo left, ZSharpTypeInfo right)
    {
        if (left.Kind == ZSharpTypeKind.Double || right.Kind == ZSharpTypeKind.Double)
            return ZSharpTypeInfo.Double;

        if (left.Kind == ZSharpTypeKind.Float || right.Kind == ZSharpTypeKind.Float)
            return ZSharpTypeInfo.Float;

        if (left.Kind == ZSharpTypeKind.Uint && right.Kind == ZSharpTypeKind.Uint)
            return ZSharpTypeInfo.Uint;

        return ZSharpTypeInfo.Int;
    }

    /// <summary>
    /// The type a binary operator works on, or null when the pair is invalid.
    /// </summary>
    public static ZSharpTypeInfo? ResolveBinaryOperandType(string op, ZSharpTypeInfo left, ZSharpTypeInfo right)
    {
        if (op is "&&" or "||")
            return left.Kind == ZSharpTypeKind.Bool && right.Kind == ZSharpTypeKind.Bool ? ZSharpTypeInfo.Bool : null;

        if (op == "..")
        {
            bool leftOk = left.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name || left.IsNumeric;
            bool rightOk = right.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name || right.IsNumeric;
            return leftOk && rightOk ? ZSharpTypeInfo.String : null;
        }

        if (!left.IsNumeric || !right.IsNumeric)
        {
            // A vector scales by a scalar and adds to or subtracts from a vector of
            // the same size, which is what every HUD offset calculation needs.
            if (left.IsVector && right.Kind == left.Kind && op is "+" or "-")
                return left;

            if (left.IsVector && right.IsNumeric && op is "*" or "/")
                return left;

            if (right.IsVector && left.IsNumeric && op == "*")
                return right;

            return null;
        }

        if (op is "%" or "<<" or ">>" or "&" or "|" or "^")
            return left.IsIntegral && right.IsIntegral ? Promote(left, right) : null;

        return Promote(left, right);
    }
}
