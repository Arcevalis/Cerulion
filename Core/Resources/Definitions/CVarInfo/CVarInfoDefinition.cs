using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NLog;

namespace Cerulion.Resources.Definitions.CVarInfo;

/// <summary>The value type of a CVARINFO declaration.</summary>
public enum CVarValueType
{
    Int,
    Float,
    Bool,
    String
}

/// <summary>
/// One console variable declared by a mod. The flags are recorded because they
/// are part of the mod's contract, even when this engine treats most of them the
/// same for now.
/// </summary>
public sealed class CVarInfo
{
    public readonly string Name;
    public readonly CVarValueType Type;
    public readonly int DefaultInt;
    public readonly double DefaultDouble;
    public readonly bool DefaultBool;
    public readonly string DefaultString;
    public readonly bool IsUser;
    public readonly bool IsNoSave;
    public readonly bool IsCheat;
    public readonly bool IsLatch;

    public CVarInfo(string name, CVarValueType type, int defaultInt, double defaultDouble, bool defaultBool,
        string defaultString, bool isUser, bool isNoSave, bool isCheat, bool isLatch)
    {
        Name = name;
        Type = type;
        DefaultInt = defaultInt;
        DefaultDouble = defaultDouble;
        DefaultBool = defaultBool;
        DefaultString = defaultString;
        IsUser = isUser;
        IsNoSave = isNoSave;
        IsCheat = isCheat;
        IsLatch = isLatch;
    }
}

/// <summary>
/// The <c>CVARINFO</c> lump: <c>server int radiusdebugmode = 0;</c>. Values are
/// usable from the console and from ZScript as globals.
/// </summary>
public sealed class CVarInfoDefinition
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly Dictionary<string, CVarInfo> m_byName = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, CVarInfo> ByName => m_byName;
    public int Count => m_byName.Count;

    public bool TryGet(string name, out CVarInfo info) => m_byName.TryGetValue(name, out info!);

    /// <summary>
    /// Declares a cvar the engine itself provides, such as
    /// <c>compat_nopassover</c>. It is part of the declaration set scripts see, so
    /// a script can read it without the mod having to declare it, but a mod
    /// declaration of the same name still wins because it is parsed afterwards.
    /// </summary>
    public void RegisterBuiltin(CVarInfo info) => m_byName[info.Name] = info;

    public void Parse(string text, string sourceName)
    {
        List<CVarToken> tokens = CVarInfoTokenizer.Tokenize(text);
        int index = 0;

        while (index < tokens.Count)
        {
            CVarToken token = tokens[index];
            if (token.Kind == CVarTokenKind.Symbol && token.Text == ";")
            {
                index++;
                continue;
            }

            bool isUser = false;
            bool isNoSave = false;
            bool isCheat = false;
            bool isLatch = false;

            while (index < tokens.Count && TryReadFlag(tokens[index], out CVarFlag flag))
            {
                switch (flag)
                {
                    case CVarFlag.User:
                        isUser = true;
                        break;
                    case CVarFlag.NoSave:
                        isNoSave = true;
                        break;
                    case CVarFlag.Cheat:
                        isCheat = true;
                        break;
                    case CVarFlag.Latch:
                        isLatch = true;
                        break;
                }

                index++;
            }

            if (index >= tokens.Count)
                break;

            if (!TryReadType(tokens[index], out CVarValueType type))
            {
                Log.Warn("CVARINFO in {0}: expected a value type, found '{1}'", sourceName, tokens[index].Text);
                index = SkipDeclaration(tokens, index);
                continue;
            }

            index++;

            if (index >= tokens.Count || tokens[index].Kind != CVarTokenKind.Identifier)
            {
                Log.Warn("CVARINFO in {0}: expected a variable name", sourceName);
                index = SkipDeclaration(tokens, index);
                continue;
            }

            string name = tokens[index].Text;
            index++;

            CVarToken? defaultValue = null;
            if (index < tokens.Count && tokens[index].IsSymbol("="))
            {
                index++;
                defaultValue = ReadDefaultValue(tokens, ref index, sourceName);
            }

            if (index < tokens.Count && tokens[index].IsSymbol(";"))
                index++;

            CVarInfo info = Build(name, type, defaultValue, isUser, isNoSave, isCheat, isLatch, sourceName);
            if (m_byName.ContainsKey(name))
                Log.Warn("CVARINFO in {0}: '{1}' is declared more than once, the last declaration wins", sourceName, name);

            m_byName[name] = info;
        }
    }

    private static CVarInfo Build(string name, CVarValueType type, CVarToken? defaultValue, bool isUser, bool isNoSave,
        bool isCheat, bool isLatch, string sourceName)
    {
        int defaultInt = 0;
        double defaultDouble = 0;
        bool defaultBool = false;
        string defaultString = string.Empty;

        string text = defaultValue?.Text ?? string.Empty;
        switch (type)
        {
            case CVarValueType.Int:
                if (!TryParseInt(text, out defaultInt) && defaultValue != null)
                    Log.Warn("CVARINFO in {0}: '{1}' has a bad int default '{2}', using 0", sourceName, name, text);
                break;
            case CVarValueType.Float:
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out defaultDouble) &&
                    defaultValue != null)
                {
                    Log.Warn("CVARINFO in {0}: '{1}' has a bad float default '{2}', using 0", sourceName, name, text);
                }

                break;
            case CVarValueType.Bool:
                if (!TryParseBool(text, out defaultBool) && defaultValue != null)
                    Log.Warn("CVARINFO in {0}: '{1}' has a bad bool default '{2}', using false", sourceName, name, text);
                break;
            case CVarValueType.String:
                defaultString = text;
                break;
        }

        return new CVarInfo(name, type, defaultInt, defaultDouble, defaultBool, defaultString, isUser, isNoSave, isCheat,
            isLatch);
    }

    private static CVarToken? ReadDefaultValue(List<CVarToken> tokens, ref int index, string sourceName)
    {
        if (index >= tokens.Count)
            return null;

        CVarToken token = tokens[index];
        if (token.IsSymbol("-") || token.IsSymbol("+"))
        {
            index++;
            if (index < tokens.Count)
            {
                CVarToken number = tokens[index];
                index++;
                return new CVarToken(token.Text + number.Text, number.Kind);
            }

            return null;
        }

        if (token.IsSymbol(";"))
            return null;

        index++;
        return token;
    }

    private static bool TryParseInt(string text, out int value)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hex))
            {
                value = unchecked((int)hex);
                return true;
            }
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseBool(string text, out bool value)
    {
        if (text.Equals("true", StringComparison.OrdinalIgnoreCase) || text == "1")
        {
            value = true;
            return true;
        }

        if (text.Equals("false", StringComparison.OrdinalIgnoreCase) || text == "0")
        {
            value = false;
            return true;
        }

        value = false;
        return false;
    }

    private static int SkipDeclaration(List<CVarToken> tokens, int index)
    {
        while (index < tokens.Count)
        {
            if (tokens[index].IsSymbol(";"))
                return index + 1;

            index++;
        }

        return index;
    }

    private static bool TryReadFlag(CVarToken token, out CVarFlag flag)
    {
        flag = default;
        if (token.Kind != CVarTokenKind.Identifier)
            return false;

        if (token.Text.Equals("user", StringComparison.OrdinalIgnoreCase))
        {
            flag = CVarFlag.User;
            return true;
        }

        if (token.Text.Equals("nosave", StringComparison.OrdinalIgnoreCase))
        {
            flag = CVarFlag.NoSave;
            return true;
        }

        if (token.Text.Equals("cheat", StringComparison.OrdinalIgnoreCase))
        {
            flag = CVarFlag.Cheat;
            return true;
        }

        if (token.Text.Equals("latch", StringComparison.OrdinalIgnoreCase))
        {
            flag = CVarFlag.Latch;
            return true;
        }

        // "server" and "network" describe where a value lives, which this engine
        // currently treats as a session value either way.
        if (token.Text.Equals("server", StringComparison.OrdinalIgnoreCase) ||
            token.Text.Equals("network", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    private static bool TryReadType(CVarToken token, out CVarValueType type)
    {
        type = CVarValueType.Int;
        if (token.Kind != CVarTokenKind.Identifier)
            return false;

        switch (token.Text.ToLowerInvariant())
        {
            case "int":
                type = CVarValueType.Int;
                return true;
            case "float":
            case "double":
                type = CVarValueType.Float;
                return true;
            case "bool":
                type = CVarValueType.Bool;
                return true;
            case "string":
                type = CVarValueType.String;
                return true;
            default:
                return false;
        }
    }

    private enum CVarFlag
    {
        User,
        NoSave,
        Cheat,
        Latch
    }
}

internal enum CVarTokenKind
{
    Identifier,
    Number,
    String,
    Symbol
}

internal readonly struct CVarToken
{
    public readonly string Text;
    public readonly CVarTokenKind Kind;

    public CVarToken(string text, CVarTokenKind kind)
    {
        Text = text;
        Kind = kind;
    }

    public bool IsSymbol(string text) => Kind == CVarTokenKind.Symbol && Text == text;
}

/// <summary>
/// A small tokenizer for CVARINFO. It understands comments and string literals,
/// which is all the lump needs.
/// </summary>
internal static class CVarInfoTokenizer
{
    public static List<CVarToken> Tokenize(string text)
    {
        List<CVarToken> tokens = [];
        int index = 0;

        while (index < text.Length)
        {
            char c = text[index];
            if (char.IsWhiteSpace(c))
            {
                index++;
                continue;
            }

            if (c == '/' && index + 1 < text.Length && text[index + 1] == '/')
            {
                while (index < text.Length && text[index] != '\n')
                    index++;
                continue;
            }

            if (c == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                index += 2;
                while (index + 1 < text.Length && !(text[index] == '*' && text[index + 1] == '/'))
                    index++;
                index = Math.Min(index + 2, text.Length);
                continue;
            }

            if (c == '"')
            {
                index++;
                StringBuilder builder = new();
                while (index < text.Length && text[index] != '"')
                {
                    builder.Append(text[index]);
                    index++;
                }

                index = Math.Min(index + 1, text.Length);
                tokens.Add(new CVarToken(builder.ToString(), CVarTokenKind.String));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = index;
                while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_'))
                    index++;
                tokens.Add(new CVarToken(text[start..index], CVarTokenKind.Identifier));
                continue;
            }

            if (char.IsDigit(c) || (c == '.' && index + 1 < text.Length && char.IsDigit(text[index + 1])))
            {
                int start = index;
                while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '.'))
                    index++;
                tokens.Add(new CVarToken(text[start..index], CVarTokenKind.Number));
                continue;
            }

            tokens.Add(new CVarToken(c.ToString(), CVarTokenKind.Symbol));
            index++;
        }

        return tokens;
    }
}
