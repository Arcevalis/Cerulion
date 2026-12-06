using System;
using System.Collections.Generic;
using System.Text;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Lexer;

/// <summary>
/// Hand written scanner for ZScript source. It never throws; problems are
/// reported as diagnostics and scanning continues so that one bad character
/// does not hide the rest of a file.
/// </summary>
public sealed class ZSharpLexer
{
    private static readonly string[] TripleCharacterSymbols =
    [
        "<<=", ">>="
    ];

    private static readonly string[] MultiCharacterSymbols =
    [
        "::", "<<", ">>", "<=", ">=", "==", "!=", "&&", "||", "..",
        "++", "--", "+=", "-=", "*=", "/=", "%=", "|=", "&=", "^="
    ];

    private static readonly char[] SingleCharacterSymbols =
    [
        '{', '}', '(', ')', '[', ']', ':', ';', ',', '.', '+', '-', '*', '/',
        '%', '=', '<', '>', '!', '~', '&', '|', '^', '?', '@', '$'
    ];

    private readonly string m_fileName;
    private readonly string m_text;
    private readonly ZSharpDiagnosticBag m_diagnostics;
    private readonly List<ZSharpToken> m_tokens = [];

    private int m_index;
    private int m_line = 1;
    private int m_column = 1;

    private ZSharpLexer(string fileName, string text, ZSharpDiagnosticBag diagnostics)
    {
        m_fileName = fileName;
        m_diagnostics = diagnostics;

        // Editors on Windows enjoy adding a byte order mark. It is not part of
        // the language, so drop it instead of reporting it as a bad character.
        m_text = text.Length > 0 && text[0] == '\uFEFF' ? text[1..] : text;
    }

    public static List<ZSharpToken> Tokenize(string fileName, string text, ZSharpDiagnosticBag diagnostics)
    {
        ZSharpLexer lexer = new(fileName, text, diagnostics);
        lexer.Run();
        return lexer.m_tokens;
    }

    private bool Done => m_index >= m_text.Length;
    private char Current => m_index < m_text.Length ? m_text[m_index] : '\0';

    private char Peek(int offset)
    {
        int index = m_index + offset;
        return index < m_text.Length && index >= 0 ? m_text[index] : '\0';
    }

    private ZSharpSpan SpanAt(int line, int column) => new(m_fileName, line, column);

    private void Advance(int count = 1)
    {
        for (int i = 0; i < count; i++)
        {
            if (m_index >= m_text.Length)
                return;

            char c = m_text[m_index++];
            if (c == '\n')
            {
                m_line++;
                m_column = 1;
            }
            else if (c == '\r')
            {
                // Treat CRLF as a single line break.
                if (m_index < m_text.Length && m_text[m_index] == '\n')
                    m_index++;
                m_line++;
                m_column = 1;
            }
            else
            {
                m_column++;
            }
        }
    }

    private void Add(ZSharpTokenKind kind, string text, ZSharpSpan span) =>
        m_tokens.Add(new ZSharpToken(kind, text, span));

    private void Run()
    {
        while (!Done)
        {
            char c = Current;

            if (c == ' ' || c == '\t' || c == '\r' || c == '\n' || c == '\f' || c == '\v')
            {
                Advance();
                continue;
            }

            if (c == '/' && Peek(1) == '/')
            {
                SkipLineComment();
                continue;
            }

            if (c == '/' && Peek(1) == '*')
            {
                SkipBlockComment();
                continue;
            }

            if (c == '#')
            {
                ReadDirective();
                continue;
            }

            if (c == '"')
            {
                ReadString();
                continue;
            }

            if (IsIdentifierStart(c))
            {
                ReadIdentifier();
                continue;
            }

            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Peek(1))))
            {
                ReadNumber();
                continue;
            }

            if (TryReadSymbol())
                continue;

            int line = m_line;
            int column = m_column;
            m_diagnostics.Error(ZSharpDiagnosticCode.LexicalError,
                $"Unexpected character '{c}' (0x{(int)c:X2})", SpanAt(line, column));
            Advance();
        }

        Add(ZSharpTokenKind.EndOfFile, string.Empty, SpanAt(m_line, m_column));
    }

    private static bool IsIdentifierStart(char c) => c == '_' || char.IsAsciiLetter(c);

    private static bool IsIdentifierPart(char c) => c == '_' || char.IsAsciiLetterOrDigit(c);

    private void SkipLineComment()
    {
        // Advance treats CRLF as a single line break, so it steps over the '\n'
        // of a Windows line ending. Stopping only on '\n' would make every comment
        // in a CRLF file swallow the rest of the file.
        while (!Done && Current is not ('\n' or '\r'))
            Advance();
    }

    private void SkipBlockComment()
    {
        int line = m_line;
        int column = m_column;
        Advance(2);

        while (!Done)
        {
            if (Current == '*' && Peek(1) == '/')
            {
                Advance(2);
                return;
            }

            Advance();
        }

        m_diagnostics.Error(ZSharpDiagnosticCode.LexicalError, "Unterminated block comment", SpanAt(line, column));
    }

    private void ReadDirective()
    {
        int line = m_line;
        int column = m_column;
        Advance();

        StringBuilder word = new();
        while (!Done && IsIdentifierPart(Current))
        {
            word.Append(Current);
            Advance();
        }

        string directive = word.ToString();
        if (directive.Equals("include", StringComparison.OrdinalIgnoreCase))
        {
            SkipInlineWhitespace();
            if (Current == '"')
            {
                int stringLine = m_line;
                int stringColumn = m_column;
                string path = ReadQuotedText(stringLine, stringColumn);
                Add(ZSharpTokenKind.Include, path, SpanAt(line, column));
                return;
            }

            m_diagnostics.Error(ZSharpDiagnosticCode.LexicalError,
                "#include requires a quoted file name", SpanAt(line, column));
            SkipLineComment();
            return;
        }

        // Unknown or informational directives (#region and friends) are not
        // part of the language. Ignore the rest of the line.
        SkipLineComment();
    }

    private void SkipInlineWhitespace()
    {
        while (!Done && (Current == ' ' || Current == '\t'))
            Advance();
    }

    private void ReadString()
    {
        int line = m_line;
        int column = m_column;
        string value = ReadQuotedText(line, column);
        Add(ZSharpTokenKind.String, value, SpanAt(line, column));
    }

    private string ReadQuotedText(int line, int column)
    {
        StringBuilder builder = new();
        Advance();

        while (!Done)
        {
            char c = Current;
            if (c == '"')
            {
                Advance();
                return builder.ToString();
            }

            if (c == '\n' || c == '\r')
                break;

            if (c == '\\')
            {
                Advance();
                if (Done)
                    break;

                char escaped = Current;
                switch (escaped)
                {
                    case 'n':
                        builder.Append('\n');
                        break;
                    case 't':
                        builder.Append('\t');
                        break;
                    case 'r':
                        builder.Append('\r');
                        break;
                    case '\\':
                        builder.Append('\\');
                        break;
                    case '"':
                        builder.Append('"');
                        break;
                    default:
                        builder.Append('\\');
                        builder.Append(escaped);
                        break;
                }

                Advance();
                continue;
            }

            builder.Append(c);
            Advance();
        }

        m_diagnostics.Error(ZSharpDiagnosticCode.LexicalError, "Unterminated string literal", SpanAt(line, column));
        return builder.ToString();
    }

    private void ReadIdentifier()
    {
        int line = m_line;
        int column = m_column;
        StringBuilder builder = new();

        while (!Done && IsIdentifierPart(Current))
        {
            builder.Append(Current);
            Advance();
        }

        Add(ZSharpTokenKind.Identifier, builder.ToString(), SpanAt(line, column));
    }

    private void ReadNumber()
    {
        int line = m_line;
        int column = m_column;
        StringBuilder builder = new();

        if (Current == '0' && (Peek(1) == 'x' || Peek(1) == 'X'))
        {
            builder.Append(Current);
            Advance();
            builder.Append(Current);
            Advance();

            while (!Done && char.IsAsciiHexDigit(Current))
            {
                builder.Append(Current);
                Advance();
            }

            Add(ZSharpTokenKind.Integer, builder.ToString(), SpanAt(line, column));
            return;
        }

        bool isFloat = false;

        while (!Done && char.IsAsciiDigit(Current))
        {
            builder.Append(Current);
            Advance();
        }

        // A '.' only belongs to the number when it is followed by a digit, so
        // that "1..2" keeps working as an integer followed by the concat
        // operator.
        if (Current == '.' && char.IsAsciiDigit(Peek(1)))
        {
            isFloat = true;
            builder.Append(Current);
            Advance();

            while (!Done && char.IsAsciiDigit(Current))
            {
                builder.Append(Current);
                Advance();
            }
        }

        if (Current == 'e' || Current == 'E')
        {
            char sign = Peek(1);
            bool hasExponent = char.IsAsciiDigit(sign) ||
                ((sign == '+' || sign == '-') && char.IsAsciiDigit(Peek(2)));

            if (hasExponent)
            {
                isFloat = true;
                builder.Append(Current);
                Advance();

                if (Current == '+' || Current == '-')
                {
                    builder.Append(Current);
                    Advance();
                }

                while (!Done && char.IsAsciiDigit(Current))
                {
                    builder.Append(Current);
                    Advance();
                }
            }
        }

        Add(isFloat ? ZSharpTokenKind.Float : ZSharpTokenKind.Integer, builder.ToString(), SpanAt(line, column));
    }

    private bool TryReadSymbol()
    {
        int line = m_line;
        int column = m_column;

        foreach (string symbol in TripleCharacterSymbols)
        {
            if (Peek(0) != symbol[0] || Peek(1) != symbol[1] || Peek(2) != symbol[2])
                continue;

            Advance(3);
            Add(ZSharpTokenKind.Symbol, symbol, SpanAt(line, column));
            return true;
        }

        foreach (string symbol in MultiCharacterSymbols)
        {
            if (Peek(0) != symbol[0] || Peek(1) != symbol[1])
                continue;

            Advance(2);
            Add(ZSharpTokenKind.Symbol, symbol, SpanAt(line, column));
            return true;
        }

        foreach (char symbol in SingleCharacterSymbols)
        {
            if (Current != symbol)
                continue;

            Advance();
            Add(ZSharpTokenKind.Symbol, symbol.ToString(), SpanAt(line, column));
            return true;
        }

        return false;
    }
}
