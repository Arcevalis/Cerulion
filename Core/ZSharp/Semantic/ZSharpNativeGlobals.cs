using System;
using System.Collections.Generic;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// The engine globals a script may read without declaring them, and the
/// <see cref="Runtime.ZGlobals"/> member each one names.
/// </summary>
/// <remarks>
/// Globals resolve after script declarations and class members, so a mod that
/// declares a field called <c>gametic</c> keeps it. They are read only: the
/// generated code reads a property, and the binder never hands out an assignable
/// expression for one.
/// </remarks>
public static class ZSharpNativeGlobals
{
    private readonly record struct Global(string Property, ZSharpTypeInfo Type);

    private static readonly Dictionary<string, Global> Globals = new(StringComparer.OrdinalIgnoreCase)
    {
        // The level object. It is a wrapper class, not a value: every member reads the
        // world the script is running in, so the global is one stateless instance.
        ["Level"] = new("Level", ZSharpNativeClasses.LevelLocals.Type),

        // The local player's index. This engine is single player, so it is 0.
        ["consoleplayer"] = new("ConsolePlayer", ZSharpTypeInfo.Int),

        // The two clocks. ZScript's gametic counts from engine start and
        // leveltime from the level, both in tics (35 per second).
        ["gametic"] = new("Gametic", ZSharpTypeInfo.Int),
        ["leveltime"] = new("LevelTime", ZSharpTypeInfo.Int),

        // The standard fonts, as names. smallfont and SmallFont are the same font
        // in the reference, which is why both spellings are here.
        ["smallfont"] = new("SmallFont", ZSharpTypeInfo.Font),
        ["SmallFont"] = new("SmallFont", ZSharpTypeInfo.Font),
        ["bigfont"] = new("BigFont", ZSharpTypeInfo.Font),
        ["BigFont"] = new("BigFont", ZSharpTypeInfo.Font),
        ["ConFont"] = new("ConsoleFont", ZSharpTypeInfo.Font),

        ["multiplayer"] = new("Multiplayer", ZSharpTypeInfo.Bool),
        ["netgame"] = new("Netgame", ZSharpTypeInfo.Bool),
        ["viewactive"] = new("ViewActive", ZSharpTypeInfo.Bool),
        ["automapactive"] = new("AutomapActive", ZSharpTypeInfo.Bool),

        // The 320x200 HUD grid factors, which a status bar uses to size an element
        // for the real screen. They read 1 outside a frame hook.
        ["CleanXFac"] = new("CleanXFac", ZSharpTypeInfo.Int),
        ["CleanYFac"] = new("CleanYFac", ZSharpTypeInfo.Int),
        ["CleanWidth"] = new("CleanWidth", ZSharpTypeInfo.Int),
        ["CleanHeight"] = new("CleanHeight", ZSharpTypeInfo.Int)
    };

    /// <summary>True when <paramref name="name"/> is an engine global.</summary>
    public static bool IsGlobal(string name) => Globals.ContainsKey(name);

    /// <summary>
    /// Resolves an engine global to the property and type it has, or null when the
    /// name is not a global. The binder checks its own declarations first.
    /// </summary>
    public static bool TryResolve(string name, out string property, out ZSharpTypeInfo type)
    {
        if (Globals.TryGetValue(name, out Global global))
        {
            property = global.Property;
            type = global.Type;
            return true;
        }

        property = string.Empty;
        type = ZSharpTypeInfo.Error;
        return false;
    }
}
