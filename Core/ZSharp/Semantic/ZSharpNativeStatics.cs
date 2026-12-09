using System;
using System.Collections.Generic;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// The native functions a script calls by name, one identifier per function so a
/// renamed ZScript member can never silently reach a different C# method.
/// </summary>
public enum ZSharpNativeFunction
{
    None,

    /// <summary><c>Console.Printf(format, ...)</c>.</summary>
    ConsolePrintf,

    // ── Screen ──────────────────────────────────────────────────────────────

    ScreenGetWidth,
    ScreenGetHeight,
    ScreenGetAspectRatio,
    ScreenGetTextScreenSize,
    ScreenDrawTexture,
    ScreenDrawText,
    ScreenDrawChar,
    ScreenDrawLine,
    ScreenDrawThickLine,
    ScreenDrawLineFrame,
    ScreenClear,
    ScreenSetClipRect,
    ScreenClearClipRect,
    ScreenSetOffset,
    ScreenGetTextureWidth,
    ScreenGetTextureHeight,
    ScreenGetTextureLeftOffset,
    ScreenGetTextureTopOffset,

    // ── Font ────────────────────────────────────────────────────────────────

    FontStringWidth,
    FontGetHeight,
    FontGetCharWidth,
    FontCanPrint,
    FontFindFont,
    FontGetFont,

    // ── TexMan ──────────────────────────────────────────────────────────────

    TexManCheckForTexture,
    TexManGetScaledSize,
    TexManGetName,

    /// <summary><c>TextureID.IsValid()</c>.</summary>
    TextureIdIsValid,

    /// <summary><c>Array&lt;T&gt;.Size()</c>, on a script array and on an engine view.</summary>
    ArraySize,

    // ── Randomness ──────────────────────────────────────────────────────────
    // Intrinsic functions, not natives: the optional `[Name]` suffix picks the
    // stream, which is why each spelling is its own enum member.

    Random,
    FRandom,
    Random2,
    RandomPick,
    FRandomPick,
    SetRandomSeed,
    CRandom,
    CFRandom,
    CRandom2,
    CRandomPick,
    CFRandomPick,
    CSetRandomSeed
}

/// <summary>
/// One native function: where it lives in ZScript, the C# member it maps to and
/// the signature the binder checks.
/// </summary>
/// <remarks>
/// The C# side is described as <see cref="ClrType"/> plus <see cref="ClrMember"/>,
/// and both a static and an instance function are emitted as a static call on that
/// type: a value type such as <c>Font</c> is a bare string at run time, so it has no
/// members to call and its receiver travels as the first argument instead.
/// </remarks>
public sealed class ZSharpNativeFunctionInfo
{
    public readonly ZSharpNativeFunction Function;

    /// <summary>The ZScript host name, used in diagnostics (<c>Screen</c>, <c>Font</c>, …).</summary>
    public readonly string Host;

    public readonly string Member;

    /// <summary>The C# type the function is declared on, such as <c>ZNative</c>.</summary>
    public readonly string ClrType;

    /// <summary>The C# member name to emit.</summary>
    public readonly string ClrMember;

    public readonly ZSharpTypeInfo ReturnType;
    public readonly IReadOnlyList<ZSharpParameterInfo> Parameters;
    public readonly bool IsStatic;

    /// <summary>
    /// True when the call takes a trailing, untyped argument list. The binder boxes
    /// every extra argument and the generated code passes them as one array.
    /// </summary>
    public readonly bool IsVarArg;

    /// <summary>
    /// True when the generated code passes the calling script class's name as the
    /// first argument. The screen natives need it to report a drawing call made
    /// outside a frame hook once per class.
    /// </summary>
    public readonly bool PassesScriptClass;

    /// <summary>
    /// True when the generated code passes the RNG stream name as the first
    /// argument. The stream is written after the call's name (<c>Random[Loot](1, 6)</c>)
    /// and is empty for the default stream, so it never appears in the parameter
    /// list a mod sees.
    /// </summary>
    public readonly bool TakesRngStream;

    /// <summary>
    /// True when the call is written as a method on its receiver
    /// (<c>array.Size()</c>) rather than as a static helper that takes the receiver as
    /// its first argument. An array is an interface type, so it has a real member to
    /// call.
    /// </summary>
    public readonly bool InstanceSyntax;

    public ZSharpNativeFunctionInfo(ZSharpNativeFunction function, string host, string member, string clrType,
        string clrMember, ZSharpTypeInfo returnType, IReadOnlyList<ZSharpParameterInfo> parameters,
        bool isStatic, bool isVarArg = false, bool passesScriptClass = false, bool takesRngStream = false,
        bool instanceSyntax = false)
    {
        Function = function;
        Host = host;
        Member = member;
        ClrType = clrType;
        ClrMember = clrMember;
        ReturnType = returnType;
        Parameters = parameters;
        IsStatic = isStatic;
        IsVarArg = isVarArg;
        PassesScriptClass = passesScriptClass;
        TakesRngStream = takesRngStream;
        InstanceSyntax = instanceSyntax;
    }
}

/// <summary>
/// The registry of native functions. A static call is <c>Host.Member(...)</c> and
/// an instance call is a method on a value type such as <c>Font.StringWidth()</c>,
/// so both forms are looked up here instead of each having a binder special case.
/// </summary>
/// <remarks>
/// Only the members this engine actually implements are registered. A name that is
/// missing is reported as an unknown member by the binder, which is what a mod
/// author needs to see: a silent no-op would draw nothing and explain nothing.
/// </remarks>
public static class ZSharpNativeStatics
{
    /// <summary>Parameter helper: a required argument.</summary>
    private static ZSharpParameterInfo Parameter(string name, ZSharpTypeInfo type) =>
        new(name, type, ZSharpSpan.None);

    /// <summary>Parameter helper: an argument a call may leave out.</summary>
    private static ZSharpParameterInfo Optional(string name, ZSharpTypeInfo type, long defaultValue) =>
        new(name, type, ZSharpSpan.None, Ast.ZSharpConstantValue.FromInteger(defaultValue));

    /// <summary>Parameter helper: a bool that defaults to true or false.</summary>
    private static ZSharpParameterInfo OptionalBool(string name, bool defaultValue) =>
        new(name, ZSharpTypeInfo.Bool, ZSharpSpan.None, Ast.ZSharpConstantValue.FromBoolean(defaultValue));

    private static readonly Dictionary<string, ZSharpNativeFunctionInfo> Static = new(StringComparer.OrdinalIgnoreCase)
    {
        // Console.Printf is the general message sink. It is a vararg call, so the
        // generated code boxes its arguments and ZFormat applies the printf subset.
        ["Console.Printf"] = new(ZSharpNativeFunction.ConsolePrintf, "Console", "Printf", "ZNative", "Printf",
            ZSharpTypeInfo.Void, [Parameter("format", ZSharpTypeInfo.String)], isStatic: true, isVarArg: true),

        // ── Screen ──────────────────────────────────────────────────────────
        // The screen natives take the calling class's name so a draw made from the
        // wrong hook is reported once per class instead of once per frame.
        ["Screen.GetWidth"] = ScreenStatic("GetWidth", ZSharpNativeFunction.ScreenGetWidth, ZSharpTypeInfo.Int),
        ["Screen.GetHeight"] = ScreenStatic("GetHeight", ZSharpNativeFunction.ScreenGetHeight, ZSharpTypeInfo.Int),
        ["Screen.GetAspectRatio"] = ScreenStatic("GetAspectRatio", ZSharpNativeFunction.ScreenGetAspectRatio,
            ZSharpTypeInfo.Double),
        ["Screen.GetTextScreenSize"] = ScreenStatic("GetTextScreenSize",
            ZSharpNativeFunction.ScreenGetTextScreenSize, ZSharpTypeInfo.Vector2),
        ["Screen.ClearClipRect"] = ScreenStatic("ClearClipRect", ZSharpNativeFunction.ScreenClearClipRect,
            ZSharpTypeInfo.Void),
        ["Screen.SetClipRect"] = ScreenStatic("SetClipRect", ZSharpNativeFunction.ScreenSetClipRect,
            ZSharpTypeInfo.Void,
            [Parameter("x", ZSharpTypeInfo.Int), Parameter("y", ZSharpTypeInfo.Int),
             Parameter("width", ZSharpTypeInfo.Int), Parameter("height", ZSharpTypeInfo.Int)]),
        ["Screen.SetOffset"] = ScreenStatic("SetOffset", ZSharpNativeFunction.ScreenSetOffset, ZSharpTypeInfo.Vector2,
            [Parameter("x", ZSharpTypeInfo.Double), Parameter("y", ZSharpTypeInfo.Double)]),
        ["Screen.DrawTexture"] = ScreenStatic("DrawTexture", ZSharpNativeFunction.ScreenDrawTexture,
            ZSharpTypeInfo.Void,
            [Parameter("tex", ZSharpTypeInfo.TextureId), Parameter("animate", ZSharpTypeInfo.Bool),
             Parameter("x", ZSharpTypeInfo.Double), Parameter("y", ZSharpTypeInfo.Double)],
            isVarArg: true),
        ["Screen.DrawText"] = ScreenStatic("DrawText", ZSharpNativeFunction.ScreenDrawText, ZSharpTypeInfo.Void,
            [Parameter("font", ZSharpTypeInfo.Font), Parameter("normalcolor", ZSharpTypeInfo.Int),
             Parameter("x", ZSharpTypeInfo.Double), Parameter("y", ZSharpTypeInfo.Double),
             Parameter("text", ZSharpTypeInfo.String)],
            isVarArg: true),
        ["Screen.DrawChar"] = ScreenStatic("DrawChar", ZSharpNativeFunction.ScreenDrawChar, ZSharpTypeInfo.Void,
            [Parameter("font", ZSharpTypeInfo.Font), Parameter("normalcolor", ZSharpTypeInfo.Int),
             Parameter("x", ZSharpTypeInfo.Double), Parameter("y", ZSharpTypeInfo.Double),
             Parameter("character", ZSharpTypeInfo.Int)],
            isVarArg: true),
        ["Screen.DrawLine"] = ScreenStatic("DrawLine", ZSharpNativeFunction.ScreenDrawLine, ZSharpTypeInfo.Void,
            [Parameter("x0", ZSharpTypeInfo.Double), Parameter("y0", ZSharpTypeInfo.Double),
             Parameter("x1", ZSharpTypeInfo.Double), Parameter("y1", ZSharpTypeInfo.Double),
             Parameter("color", ZSharpTypeInfo.Color), Optional("alpha", ZSharpTypeInfo.Int, 255)]),
        ["Screen.DrawThickLine"] = ScreenStatic("DrawThickLine", ZSharpNativeFunction.ScreenDrawThickLine,
            ZSharpTypeInfo.Void,
            [Parameter("x0", ZSharpTypeInfo.Double), Parameter("y0", ZSharpTypeInfo.Double),
             Parameter("x1", ZSharpTypeInfo.Double), Parameter("y1", ZSharpTypeInfo.Double),
             Parameter("thickness", ZSharpTypeInfo.Double), Parameter("color", ZSharpTypeInfo.Color),
             Optional("alpha", ZSharpTypeInfo.Int, 255)]),
        ["Screen.DrawLineFrame"] = ScreenStatic("DrawLineFrame", ZSharpNativeFunction.ScreenDrawLineFrame,
            ZSharpTypeInfo.Void,
            [Parameter("color", ZSharpTypeInfo.Color), Parameter("x", ZSharpTypeInfo.Int),
             Parameter("y", ZSharpTypeInfo.Int), Parameter("w", ZSharpTypeInfo.Int),
             Parameter("h", ZSharpTypeInfo.Int), Optional("thickness", ZSharpTypeInfo.Int, 1)]),
        ["Screen.Clear"] = ScreenStatic("Clear", ZSharpNativeFunction.ScreenClear, ZSharpTypeInfo.Void,
            [Parameter("left", ZSharpTypeInfo.Int), Parameter("top", ZSharpTypeInfo.Int),
             Parameter("right", ZSharpTypeInfo.Int), Parameter("bottom", ZSharpTypeInfo.Int),
             Parameter("color", ZSharpTypeInfo.Color), Optional("palcolor", ZSharpTypeInfo.Int, -1)]),

        // The texture measurements read the archive collection, so they do not need
        // a screen and work from Init as well as from Draw.
        ["Screen.GetTextureWidth"] = TextureQuery("GetTextureWidth",
            ZSharpNativeFunction.ScreenGetTextureWidth),
        ["Screen.GetTextureHeight"] = TextureQuery("GetTextureHeight",
            ZSharpNativeFunction.ScreenGetTextureHeight),
        ["Screen.GetTextureLeftOffset"] = TextureQuery("GetTextureLeftOffset",
            ZSharpNativeFunction.ScreenGetTextureLeftOffset),
        ["Screen.GetTextureTopOffset"] = TextureQuery("GetTextureTopOffset",
            ZSharpNativeFunction.ScreenGetTextureTopOffset),

        // ── Font ────────────────────────────────────────────────────────────
        ["Font.FindFont"] = new(ZSharpNativeFunction.FontFindFont, "Font", "FindFont", "ZFontNatives", "FindFont",
            ZSharpTypeInfo.Font, [Parameter("fontname", ZSharpTypeInfo.Name)], isStatic: true),
        ["Font.GetFont"] = new(ZSharpNativeFunction.FontGetFont, "Font", "GetFont", "ZFontNatives", "GetFont",
            ZSharpTypeInfo.Font, [Parameter("fontname", ZSharpTypeInfo.Name)], isStatic: true),

        // ── TexMan ──────────────────────────────────────────────────────────
        ["TexMan.CheckForTexture"] = new(ZSharpNativeFunction.TexManCheckForTexture, "TexMan", "CheckForTexture",
            "ZTexManNatives", "CheckForTexture", ZSharpTypeInfo.TextureId,
            [Parameter("name", ZSharpTypeInfo.String), Optional("usetype", ZSharpTypeInfo.Int, 0),
             Optional("flags", ZSharpTypeInfo.Int, 1)],
            isStatic: true),
        ["TexMan.GetScaledSize"] = new(ZSharpNativeFunction.TexManGetScaledSize, "TexMan", "GetScaledSize",
            "ZTexManNatives", "GetScaledSize", ZSharpTypeInfo.Vector2,
            [Parameter("tex", ZSharpTypeInfo.TextureId)], isStatic: true),
        ["TexMan.GetName"] = new(ZSharpNativeFunction.TexManGetName, "TexMan", "GetName", "ZTexManNatives",
            "GetName", ZSharpTypeInfo.String, [Parameter("tex", ZSharpTypeInfo.TextureId)], isStatic: true)
    };

    private static ZSharpNativeFunctionInfo ScreenStatic(string member, ZSharpNativeFunction function,
        ZSharpTypeInfo returnType, IReadOnlyList<ZSharpParameterInfo>? parameters = null, bool isVarArg = false) =>
        new(function, "Screen", member, "ZScreenNatives", member, returnType, parameters ?? [], isStatic: true,
            isVarArg: isVarArg, passesScriptClass: true);

    private static ZSharpNativeFunctionInfo TextureQuery(string member, ZSharpNativeFunction function) =>
        new(function, "Screen", member, "ZScreenNatives", member, ZSharpTypeInfo.Double,
            [Parameter("texture", ZSharpTypeInfo.TextureId), OptionalBool("animated", false)],
            isStatic: true);

    /// <summary>
    /// Instance functions on a value type, keyed by the type kind and the member
    /// name. A value type has no class to search, so its methods live here.
    /// </summary>
    /// <summary>
    /// ZScript member names are case insensitive, so <c>size()</c> and <c>Size()</c> are the
    /// same call. The tuple key's default comparer is not, which is why this exists.
    /// </summary>
    private sealed class InstanceKeyComparer : IEqualityComparer<(ZSharpTypeKind Kind, string Member)>
    {
        public static readonly InstanceKeyComparer Instance = new();

        public bool Equals((ZSharpTypeKind Kind, string Member) x, (ZSharpTypeKind Kind, string Member) y) =>
            x.Kind == y.Kind && string.Equals(x.Member, y.Member, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((ZSharpTypeKind Kind, string Member) key) =>
            HashCode.Combine(key.Kind, StringComparer.OrdinalIgnoreCase.GetHashCode(key.Member));
    }

    private static readonly Dictionary<(ZSharpTypeKind Kind, string Member), ZSharpNativeFunctionInfo> Instance =
        new(InstanceKeyComparer.Instance)
        {
            // Font measurement reads the font's glyphs, so it works outside a frame
            // hook and a status bar can lay itself out in Init.
            [(ZSharpTypeKind.Font, "StringWidth")] = new(ZSharpNativeFunction.FontStringWidth, "Font",
                "StringWidth", "ZFontNatives", "StringWidth", ZSharpTypeInfo.Int,
                [Parameter("code", ZSharpTypeInfo.String), OptionalBool("localize", true)],
                isStatic: false),
            [(ZSharpTypeKind.Font, "GetHeight")] = new(ZSharpNativeFunction.FontGetHeight, "Font", "GetHeight",
                "ZFontNatives", "GetHeight", ZSharpTypeInfo.Int, [], isStatic: false),
            [(ZSharpTypeKind.Font, "GetCharWidth")] = new(ZSharpNativeFunction.FontGetCharWidth, "Font",
                "GetCharWidth", "ZFontNatives", "GetCharWidth", ZSharpTypeInfo.Int,
                [Parameter("code", ZSharpTypeInfo.Int)], isStatic: false),
            [(ZSharpTypeKind.Font, "CanPrint")] = new(ZSharpNativeFunction.FontCanPrint, "Font", "CanPrint",
                "ZFontNatives", "CanPrint", ZSharpTypeInfo.Bool,
                [Parameter("code", ZSharpTypeInfo.String), OptionalBool("localize", true)],
                isStatic: false),

            // A TextureID is a name, so its validity is whether a texture resolved.
            // The receiver is the value itself and is not declared as a parameter.
            [(ZSharpTypeKind.TextureID, "IsValid")] = new(ZSharpNativeFunction.TextureIdIsValid, "TextureID",
                "IsValid", "ZTexManNatives", "IsValid", ZSharpTypeInfo.Bool, [], isStatic: false),

            // Every array type, a script-made one and an engine view alike, implements
            // IZScriptArray<T>, so the call is a real member on the receiver.
            [(ZSharpTypeKind.Array, "Size")] = new(ZSharpNativeFunction.ArraySize, "Array", "Size",
                "IZScriptArray", "Size", ZSharpTypeInfo.Int, [], isStatic: false, instanceSyntax: true)
        };

    /// <summary>
    /// The intrinsic functions a script calls by bare name, such as
    /// <c>Random(1, 6)</c>. A script function or a class member of the same name is
    /// asked for first, so these are a fallback rather than a declaration, and they
    /// carry an optional <c>[Name]</c> stream suffix that <see cref="FindGlobal"/>
    /// does not see.
    /// </summary>
    /// <remarks>
    /// The parameter lists here exclude the stream: the binder supplies it from the
    /// suffix and the emitter writes it as one extra leading argument, so a mod
    /// writes the reference's signature and not this engine's.
    /// </remarks>
    private static readonly Dictionary<string, ZSharpNativeFunctionInfo> Global = new(StringComparer.OrdinalIgnoreCase)
    {
        ["random"] = Intrinsic(ZSharpNativeFunction.Random, "Random", ZSharpTypeInfo.Int,
            [Optional("min", ZSharpTypeInfo.Int, 0), Optional("max", ZSharpTypeInfo.Int, 255)]),
        ["FRandom"] = Intrinsic(ZSharpNativeFunction.FRandom, "FRandom", ZSharpTypeInfo.Double,
            [Parameter("min", ZSharpTypeInfo.Double), Parameter("max", ZSharpTypeInfo.Double)]),
        ["Random2"] = Intrinsic(ZSharpNativeFunction.Random2, "Random2", ZSharpTypeInfo.Int,
            [Optional("mask", ZSharpTypeInfo.Int, 255)]),
        ["RandomPick"] = Intrinsic(ZSharpNativeFunction.RandomPick, "RandomPick", ZSharpTypeInfo.Int, [],
            isVarArg: true),
        ["FRandomPick"] = Intrinsic(ZSharpNativeFunction.FRandomPick, "FRandomPick", ZSharpTypeInfo.Double, [],
            isVarArg: true),
        ["SetRandomSeed"] = Intrinsic(ZSharpNativeFunction.SetRandomSeed, "SetRandomSeed", ZSharpTypeInfo.Void,
            [Parameter("seed", ZSharpTypeInfo.Int)]),

        ["CRandom"] = Intrinsic(ZSharpNativeFunction.CRandom, "CRandom", ZSharpTypeInfo.Int,
            [Optional("min", ZSharpTypeInfo.Int, 0), Optional("max", ZSharpTypeInfo.Int, 255)]),
        ["CFRandom"] = Intrinsic(ZSharpNativeFunction.CFRandom, "CFRandom", ZSharpTypeInfo.Double,
            [Parameter("min", ZSharpTypeInfo.Double), Parameter("max", ZSharpTypeInfo.Double)]),
        ["CRandom2"] = Intrinsic(ZSharpNativeFunction.CRandom2, "CRandom2", ZSharpTypeInfo.Int,
            [Optional("mask", ZSharpTypeInfo.Int, 255)]),
        ["CRandomPick"] = Intrinsic(ZSharpNativeFunction.CRandomPick, "CRandomPick", ZSharpTypeInfo.Int, [],
            isVarArg: true),
        ["CFRandomPick"] = Intrinsic(ZSharpNativeFunction.CFRandomPick, "CFRandomPick", ZSharpTypeInfo.Double, [],
            isVarArg: true),
        ["CSetRandomSeed"] = Intrinsic(ZSharpNativeFunction.CSetRandomSeed, "CSetRandomSeed", ZSharpTypeInfo.Void,
            [Parameter("seed", ZSharpTypeInfo.Int)])
    };

    private static ZSharpNativeFunctionInfo Intrinsic(ZSharpNativeFunction function, string member,
        ZSharpTypeInfo returnType, IReadOnlyList<ZSharpParameterInfo> parameters, bool isVarArg = false) =>
        new(function, string.Empty, member, "ZRandom", member, returnType, parameters, isStatic: true,
            isVarArg: isVarArg, takesRngStream: true);

    /// <summary>
    /// The intrinsic function called <paramref name="name"/>, or null when the name
    /// is not one. A script function of the same name takes precedence, which the
    /// caller enforces by asking for its own members first.
    /// </summary>
    public static ZSharpNativeFunctionInfo? FindGlobal(string name) =>
        Global.TryGetValue(name, out ZSharpNativeFunctionInfo? info) ? info : null;

    /// <summary>True for the functions whose arguments are the picked values.</summary>
    public static bool IsRandomPick(ZSharpNativeFunction function) =>
        function is ZSharpNativeFunction.RandomPick or ZSharpNativeFunction.FRandomPick or
            ZSharpNativeFunction.CRandomPick or ZSharpNativeFunction.CFRandomPick;

    /// <summary>
    /// The static function <c>host.member</c>, or null when the host has no such
    /// function. Null here means "not a native static call", never "unknown": the
    /// caller falls through to the ordinary member lookup so a script class method
    /// of the same name still binds.
    /// </summary>
    public static ZSharpNativeFunctionInfo? FindStatic(string host, string member) =>
        Static.TryGetValue($"{host}.{member}", out ZSharpNativeFunctionInfo? info) ? info : null;

    /// <summary>A function on a value type, or null when there is none.</summary>
    public static ZSharpNativeFunctionInfo? FindInstance(ZSharpTypeInfo type, string member) =>
        Instance.TryGetValue((type.Kind, member), out ZSharpNativeFunctionInfo? info) ? info : null;

    /// <summary>
    /// True when <paramref name="host"/> is a name that only carries static
    /// functions and constants, so it is never a value.
    /// </summary>
    public static bool IsStaticHost(string host) =>
        host.Equals("Console", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("Screen", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("TexMan", StringComparison.OrdinalIgnoreCase) ||
        host.Equals("Font", StringComparison.OrdinalIgnoreCase);
}
