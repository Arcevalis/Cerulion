using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cerulion.Geometry.Vectors;
using NLog;

namespace Cerulion.Resources.Definitions.ModelDef;

/// <summary>One <c>Model &lt;index&gt; "file"</c> declaration inside a class block.</summary>
public sealed class ModelFile
{
    public readonly int Index;
    public readonly string FileName;

    public ModelFile(int index, string fileName)
    {
        Index = index;
        FileName = fileName;
    }
}

/// <summary>
/// One <c>FrameIndex</c>: which model and which model frame a sprite frame uses.
/// </summary>
public sealed class ModelFrameMapping
{
    public readonly string Sprite;
    public readonly int Frame;
    public readonly int ModelIndex;
    public readonly int ModelFrame;

    /// <summary>The second frame for interpolation, or -1 when there is none.</summary>
    public readonly int ModelFrame2;

    public ModelFrameMapping(string sprite, int frame, int modelIndex, int modelFrame, int modelFrame2)
    {
        Sprite = sprite;
        Frame = frame;
        ModelIndex = modelIndex;
        ModelFrame = modelFrame;
        ModelFrame2 = modelFrame2;
    }
}

/// <summary>
/// A <c>MODELDEF</c> class block. Only the keys the model renderer understands
/// are kept; the rest are skipped with a warning so an unfamiliar block cannot
/// stop the whole lump.
/// </summary>
public sealed class ModelDefinition
{
    public readonly string ClassName;
    public string Path = string.Empty;
    public readonly List<ModelFile> Models = [];
    public Vec3D Scale = new(1, 1, 1);
    public double ZOffset;
    public double AngleOffset;
    public readonly List<ModelFrameMapping> Frames = [];

    public ModelDefinition(string className)
    {
        ClassName = className;
    }

    public bool TryGetFrame(string sprite, int frame, out ModelFrameMapping mapping)
    {
        for (int i = 0; i < Frames.Count; i++)
        {
            ModelFrameMapping candidate = Frames[i];
            if (candidate.Frame == frame &&
                candidate.Sprite.Equals(sprite, StringComparison.OrdinalIgnoreCase))
            {
                mapping = candidate;
                return true;
            }
        }

        mapping = null!;
        return false;
    }

    /// <summary>The archive path of a model file, combining <see cref="Path"/> and the file name.</summary>
    public string GetModelPath(ModelFile file)
    {
        if (string.IsNullOrEmpty(Path))
            return file.FileName;

        string path = Path.Replace('\\', '/').TrimEnd('/');
        return $"{path}/{file.FileName.Replace('\\', '/')}";
    }

    public ModelFile? GetModel(int index)
    {
        for (int i = 0; i < Models.Count; i++)
        {
            if (Models[i].Index == index)
                return Models[i];
        }

        return null;
    }
}

/// <summary>
/// Every <c>MODELDEF</c> lump in the mod stack, keyed by actor class name.
/// </summary>
public sealed class ModelDefinitionCollection
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    private readonly Dictionary<string, ModelDefinition> m_byClass = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyDictionary<string, ModelDefinition> ByClass => m_byClass;
    public int Count => m_byClass.Count;

    public bool TryGet(string className, out ModelDefinition definition) =>
        m_byClass.TryGetValue(className, out definition!);

    /// <summary>
    /// Finds the model for a class, falling back to its ancestors. ZDoom allows a
    /// model to be declared for a base class, so a DECORATE child inherits it.
    /// </summary>
    public ModelDefinition? Find(string className, IList<string> parentClassNames)
    {
        if (m_byClass.TryGetValue(className, out ModelDefinition? definition))
            return definition;

        for (int i = 0; i < parentClassNames.Count; i++)
        {
            if (m_byClass.TryGetValue(parentClassNames[i], out definition))
                return definition;
        }

        return null;
    }

    public void Clear() => m_byClass.Clear();

    /// <summary>Parses one MODELDEF lump, which may declare several classes.</summary>
    public void Parse(string text, string sourceName)
    {
        List<ModelToken> tokens = ModelTokenizer.Tokenize(text);
        int index = 0;

        while (index < tokens.Count)
        {
            ModelToken token = tokens[index];
            if (token.IsSymbol("}"))
            {
                index++;
                continue;
            }

            if (!token.IsIdentifier("Model"))
            {
                Log.Warn("MODELDEF in {0} (line {1}): expected 'Model', found '{2}'", sourceName, token.Line,
                    token.Text);
                index++;
                continue;
            }

            index++;
            string? className = ReadName(tokens, ref index);
            if (className == null)
            {
                Log.Warn("MODELDEF in {0}: 'Model' is missing a class name", sourceName);
                continue;
            }

            if (!TryReadSymbol(tokens, ref index, "{"))
            {
                // A one line Model with no block has nothing to attach.
                Log.Warn("MODELDEF in {0}: class '{1}' has no block", sourceName, className);
                continue;
            }

            ModelDefinition definition = new(className);
            ParseBlock(tokens, ref index, definition, sourceName);
            m_byClass[className] = definition;
        }
    }

    private static void ParseBlock(List<ModelToken> tokens, ref int index, ModelDefinition definition,
        string sourceName)
    {
        while (index < tokens.Count && !tokens[index].IsSymbol("}"))
        {
            ModelToken key = tokens[index];
            index++;

            switch (key.Text.ToUpperInvariant())
            {
                case "PATH":
                    definition.Path = ReadString(tokens, ref index) ?? string.Empty;
                    break;
                case "MODEL":
                {
                    int modelIndex = ReadInt(tokens, ref index);
                    string? fileName = ReadString(tokens, ref index);
                    if (fileName == null)
                    {
                        Log.Warn("MODELDEF in {0}: 'Model {1}' has no file name", sourceName, modelIndex);
                        break;
                    }

                    definition.Models.Add(new ModelFile(modelIndex, fileName));
                    break;
                }
                case "SKIN":
                {
                    // Skins replace a surface texture. The loader uses the MD3
                    // shader path for now, so the declaration is recorded by being
                    // skipped consistently rather than half applied.
                    ReadInt(tokens, ref index);
                    ReadString(tokens, ref index);
                    break;
                }
                case "SCALE":
                    definition.Scale = new Vec3D(ReadDouble(tokens, ref index), ReadDouble(tokens, ref index),
                        ReadDouble(tokens, ref index));
                    break;
                case "ZOFFSET":
                    definition.ZOffset = ReadDouble(tokens, ref index);
                    break;
                case "ANGLEOFFSET":
                    definition.AngleOffset = ReadDouble(tokens, ref index);
                    break;
                case "FRAMEINDEX":
                {
                    string? sprite = ReadName(tokens, ref index);
                    int frame = ReadFrame(tokens, ref index);
                    int modelIndex = ReadInt(tokens, ref index);
                    int modelFrame = ReadInt(tokens, ref index);
                    int modelFrame2 = index < tokens.Count && tokens[index].Kind == ModelTokenKind.Number
                        ? ReadInt(tokens, ref index)
                        : -1;

                    if (sprite == null)
                    {
                        Log.Warn("MODELDEF in {0}: 'FrameIndex' is missing a sprite name", sourceName);
                        break;
                    }

                    definition.Frames.Add(new ModelFrameMapping(sprite, frame, modelIndex, modelFrame, modelFrame2));
                    break;
                }
                default:
                    Log.Warn("MODELDEF in {0}: class '{1}' uses unsupported key '{2}'", sourceName, definition.ClassName,
                        key.Text);
                    SkipLine(tokens, ref index, key.Line);
                    break;
            }
        }

        if (index < tokens.Count)
            index++;
    }

    private static void SkipLine(List<ModelToken> tokens, ref int index, int line)
    {
        while (index < tokens.Count && tokens[index].Line == line && !tokens[index].IsSymbol("}"))
            index++;
    }

    private static string? ReadName(List<ModelToken> tokens, ref int index)
    {
        if (index >= tokens.Count)
            return null;

        ModelToken token = tokens[index];
        // A sprite name can be numeric ("0000" and others used by invisible
        // frames), so a number is a valid name here.
        if (token.Kind is ModelTokenKind.Identifier or ModelTokenKind.String or ModelTokenKind.Number)
        {
            index++;
            return token.Text;
        }

        return null;
    }

    private static string? ReadString(List<ModelToken> tokens, ref int index) => ReadName(tokens, ref index);

    private static int ReadInt(List<ModelToken> tokens, ref int index)
    {
        if (index < tokens.Count && tokens[index].Kind == ModelTokenKind.Number)
        {
            string text = tokens[index].Text;
            index++;
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value) ? value : 0;
        }

        return 0;
    }

    private static double ReadDouble(List<ModelToken> tokens, ref int index)
    {
        if (index < tokens.Count && tokens[index].Kind == ModelTokenKind.Number)
        {
            string text = tokens[index].Text;
            index++;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : 0;
        }

        return 0;
    }

    /// <summary>Reads a frame letter (<c>A</c> is 0) or a plain frame number.</summary>
    private static int ReadFrame(List<ModelToken> tokens, ref int index)
    {
        if (index >= tokens.Count)
            return 0;

        ModelToken token = tokens[index];
        if (token.Kind == ModelTokenKind.Number)
            return ReadInt(tokens, ref index);

        index++;
        string text = token.Text;
        if (text.Length == 0)
            return 0;

        char c = char.ToUpperInvariant(text[0]);
        return c is >= 'A' and <= 'Z' ? c - 'A' : 0;
    }

    private static bool TryReadSymbol(List<ModelToken> tokens, ref int index, string symbol)
    {
        if (index < tokens.Count && tokens[index].IsSymbol(symbol))
        {
            index++;
            return true;
        }

        return false;
    }
}

internal enum ModelTokenKind
{
    Identifier,
    Number,
    String,
    Symbol
}

internal readonly struct ModelToken
{
    public readonly string Text;
    public readonly ModelTokenKind Kind;
    public readonly int Line;

    public ModelToken(string text, ModelTokenKind kind, int line)
    {
        Text = text;
        Kind = kind;
        Line = line;
    }

    public bool IsSymbol(string symbol) => Kind == ModelTokenKind.Symbol && Text == symbol;

    public bool IsIdentifier(string text) =>
        Kind == ModelTokenKind.Identifier && Text.Equals(text, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// A whitespace separated tokenizer for MODELDEF. It keeps line numbers so an
/// unknown key can be skipped without guessing where it ends.
/// </summary>
internal static class ModelTokenizer
{
    public static List<ModelToken> Tokenize(string text)
    {
        List<ModelToken> tokens = [];
        int index = 0;
        int line = 1;

        while (index < text.Length)
        {
            char c = text[index];
            if (c == '\n')
            {
                line++;
                index++;
                continue;
            }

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
                {
                    if (text[index] == '\n')
                        line++;
                    index++;
                }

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
                tokens.Add(new ModelToken(builder.ToString(), ModelTokenKind.String, line));
                continue;
            }

            if (char.IsLetter(c) || c == '_')
            {
                int start = index;
                while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_'))
                    index++;
                tokens.Add(new ModelToken(text[start..index], ModelTokenKind.Identifier, line));
                continue;
            }

            if (char.IsDigit(c) || (c == '-' && index + 1 < text.Length && char.IsDigit(text[index + 1])) ||
                (c == '.' && index + 1 < text.Length && char.IsDigit(text[index + 1])))
            {
                int start = index;
                index++;
                while (index < text.Length && (char.IsDigit(text[index]) || text[index] == '.' ||
                                               text[index] == 'e' || text[index] == 'E' ||
                                               ((text[index] == '-' || text[index] == '+') &&
                                                (text[index - 1] == 'e' || text[index - 1] == 'E'))))
                {
                    index++;
                }

                tokens.Add(new ModelToken(text[start..index], ModelTokenKind.Number, line));
                continue;
            }

            tokens.Add(new ModelToken(c.ToString(), ModelTokenKind.Symbol, line));
            index++;
        }

        return tokens;
    }
}
