using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Binding;

/// <summary>
/// Lowers a parsed ZScript class into DECORATE syntax so the existing actor
/// definition pipeline owns property, flag and state semantics.
/// </summary>
/// <remarks>
/// This bridge exists because ZScript's <c>default</c> block is DECORATE
/// property syntax plus constant expressions, and its <c>states</c> block is
/// DECORATE state syntax plus inline code. Re-serializing the declaration part
/// buys full parity with DECORATE without duplicating its property and flag
/// tables. It is expected to be replaced once ZScript-only properties or non
/// constant default values are needed.
/// </remarks>
public sealed class ZScriptToDecorateEmitter(ZSharpDiagnosticBag diagnostics)
{
    private const string Indent = "    ";
    private const string DoubleIndent = "        ";
    private const string TripleIndent = "            ";

    private readonly ZSharpDiagnosticBag m_diagnostics = diagnostics;
    private readonly StringBuilder m_text = new();
    private readonly List<ZSharpSpan?> m_lineMap = [null];

    public ZSharpEmission Emit(ZSharpClassDecl declaration)
    {
        m_text.Clear();
        m_lineMap.Clear();
        m_lineMap.Add(null);

        WriteLine(declaration.Span, $"// ZScript class {declaration.Name} from {declaration.Span.FileName}:{declaration.Span.Line}");

        StringBuilder header = new();
        header.Append("actor ");
        header.Append(declaration.Name);

        // "actor X : Actor" would make the DECORATE frontend look for a definition
        // named Actor, which does not exist. Actor is the implicit base of every
        // actor, so the parent is simply omitted.
        if (!string.IsNullOrEmpty(declaration.ParentName) &&
            !declaration.ParentName.Equals("Actor", System.StringComparison.OrdinalIgnoreCase))
        {
            header.Append(" : ");
            header.Append(declaration.ParentName);
        }

        if (!string.IsNullOrEmpty(declaration.Replaces))
        {
            header.Append(" replaces ");
            header.Append(declaration.Replaces);
        }

        WriteLine(declaration.Span, header.ToString());
        WriteLine(declaration.Span, "{");

        foreach (var entry in declaration.DefaultEntries)
            EmitDefaultEntry(entry);

        if (declaration.States is { Elements.Count: > 0 })
            EmitStates(declaration.States, declaration.ParentName);

        WriteLine(declaration.Span, "}");

        return new ZSharpEmission(m_text.ToString(), new List<ZSharpSpan?>(m_lineMap));
    }

    private void EmitDefaultEntry(ZSharpDefaultEntry entry)
    {
        if (entry.Kind == ZSharpDefaultEntry.EntryKind.Flag)
        {
            WriteLine(entry.Span, $"{Indent}{(entry.FlagValue ? '+' : '-')}{entry.Name}");
            return;
        }

        StringBuilder builder = new();
        builder.Append(Indent);
        builder.Append(entry.Name);

        if (entry.Arguments.Count == 1)
        {
            builder.Append(' ');
            AppendValue(builder, entry.Arguments[0]);
        }
        else if (entry.Arguments.Count > 1)
        {
            builder.Append(" (");
            for (int i = 0; i < entry.Arguments.Count; i++)
            {
                if (i > 0)
                    builder.Append(", ");

                AppendValue(builder, entry.Arguments[i]);
            }

            builder.Append(')');
        }

        WriteLine(entry.Span, builder.ToString());
    }

    private void EmitStates(ZSharpStatesBlock states, string? parentName)
    {
        WriteLine(states.Span, $"{Indent}States");
        WriteLine(states.Span, $"{Indent}{{");

        foreach (var element in states.Elements)
        {
            switch (element)
            {
                case ZSharpStateLabel label:
                    EmitLabel(label);
                    break;
                case ZSharpStateFrame frame:
                    EmitFrame(frame);
                    break;
                case ZSharpStateBranch branch:
                    WriteLine(branch.Span, $"{DoubleIndent}{BranchText(branch.Type)}");
                    break;
                case ZSharpStateGoto gotoLabel:
                    EmitGoto(gotoLabel, parentName);
                    break;
            }
        }

        WriteLine(states.Span, $"{Indent}}}");
    }

    private static string BranchText(ZSharpStateBranchType type) => type switch
    {
        ZSharpStateBranchType.Loop => "Loop",
        ZSharpStateBranchType.Wait => "Wait",
        ZSharpStateBranchType.Fail => "Fail",
        _ => "Stop"
    };

    private void EmitLabel(ZSharpStateLabel label)
    {
        if (label.Name.Contains('.', System.StringComparison.Ordinal))
        {
            // DECORATE reads a state element as one token followed by a colon,
            // so a dotted label cannot be represented.
            m_diagnostics.Warning(ZSharpDiagnosticCode.UnsupportedConstruct,
                $"State label '{label.Name}' uses a dotted name and is ignored", label.Span);
            return;
        }

        WriteLine(label.Span, $"{DoubleIndent}{FormatToken(label.Name)}:");
    }

    private void EmitFrame(ZSharpStateFrame frame)
    {
        StringBuilder builder = new();
        builder.Append(TripleIndent);
        builder.Append(FormatToken(frame.Sprite));
        builder.Append(' ');
        builder.Append(FormatToken(frame.Frames));
        builder.Append(' ');
        builder.Append(frame.Tics);

        foreach (string property in frame.FrameProperties)
        {
            if (string.IsNullOrEmpty(property))
                continue;

            builder.Append(' ');
            builder.Append(property);
        }

        if (frame.Code != null)
        {
            // Inline code cannot live in DECORATE text. The frame calls back into
            // the generated behavior with the block's ordinal instead.
            builder.Append(' ');
            builder.Append("A_ZSharpStateCode(");
            builder.Append(frame.CodeIndex.ToString(CultureInfo.InvariantCulture));
            builder.Append(')');
        }
        else if (frame.Action != null)
        {
            builder.Append(' ');
            builder.Append(frame.Action.Name);

            if (frame.Action.Arguments.Count > 0)
            {
                builder.Append('(');
                for (int i = 0; i < frame.Action.Arguments.Count; i++)
                {
                    if (i > 0)
                        builder.Append(", ");

                    AppendValue(builder, frame.Action.Arguments[i]);
                }

                builder.Append(')');
            }
        }

        WriteLine(frame.Span, builder.ToString());
    }

    private void EmitGoto(ZSharpStateGoto gotoLabel, string? parentName)
    {
        StringBuilder builder = new();
        builder.Append(DoubleIndent);
        builder.Append("Goto ");

        if (!string.IsNullOrEmpty(gotoLabel.ParentLabel))
        {
            // ZScript writes "Goto Super::Label" for the parent class's chain,
            // while the DECORATE frontend wants the class name itself.
            string parent = string.Equals(gotoLabel.ParentLabel, "Super", System.StringComparison.OrdinalIgnoreCase) &&
                            !string.IsNullOrEmpty(parentName)
                ? parentName!
                : gotoLabel.ParentLabel;

            builder.Append(FormatToken(parent));
            builder.Append("::");
        }

        builder.Append(FormatToken(gotoLabel.Label));

        if (gotoLabel.Offset > 0)
        {
            builder.Append('+');
            builder.Append(gotoLabel.Offset.ToString(CultureInfo.InvariantCulture));
        }

        WriteLine(gotoLabel.Span, builder.ToString());
    }

    private static void AppendValue(StringBuilder builder, ZSharpValue value)
    {
        switch (value.Kind)
        {
            case ZSharpValue.ValueKind.String:
                AppendQuotedString(builder, value.Text);
                break;
            case ZSharpValue.ValueKind.Double:
                builder.Append(value.Real.ToString("0.0##############", CultureInfo.InvariantCulture));
                break;
            case ZSharpValue.ValueKind.Integer:
            case ZSharpValue.ValueKind.Boolean:
                builder.Append(unchecked((int)value.Integer).ToString(CultureInfo.InvariantCulture));
                break;
            default:
                builder.Append(value.Text);
                break;
        }
    }

    /// <summary>
    /// Writes a string literal the DECORATE tokenizer can read back. It only
    /// unescapes <c>\\</c> and <c>\"</c>, so those two characters are the only
    /// ones that need escaping; line breaks become spaces because a literal
    /// newline would end the token.
    /// </summary>
    private static void AppendQuotedString(StringBuilder builder, string text)
    {
        builder.Append('"');

        foreach (char c in text)
        {
            switch (c)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\n':
                case '\r':
                    builder.Append(' ');
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        builder.Append('"');
    }

    /// <summary>
    /// Formats a sprite name, frame letter run or state label for DECORATE.
    /// Names that would not lex as a single bare token are quoted, and purely
    /// numeric text is always quoted so it cannot be mistaken for a duration.
    /// </summary>
    internal static string FormatToken(string text)
    {
        if (text.Length == 0)
            return "\"\"";

        bool allDigits = true;
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                allDigits = false;
                if (!char.IsAsciiLetter(c) && c != '_' && c != '[' && c != ']')
                    return $"\"{text}\"";
            }
        }

        return allDigits ? $"\"{text}\"" : text;
    }

    private void WriteLine(ZSharpSpan span, string text)
    {
        m_text.Append(text);
        m_text.Append('\n');
        m_lineMap.Add(span);
    }
}
