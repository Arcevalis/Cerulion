using System.Collections.Generic;
using Cerulion.ZSharp.Lexer;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// A small cursor over a token list that supports saving and restoring the
/// position, which constant expression parsing uses for speculative reads.
/// </summary>
public sealed class ZSharpTokenReader(IReadOnlyList<ZSharpToken> tokens)
{
    private readonly IReadOnlyList<ZSharpToken> m_tokens = tokens;

    public int Index;

    public ZSharpToken Current => Index < m_tokens.Count ? m_tokens[Index] : m_tokens[^1];

    public ZSharpToken Peek(int offset)
    {
        int index = Index + offset;
        return index >= 0 && index < m_tokens.Count ? m_tokens[index] : m_tokens[^1];
    }

    public bool Done => Current.Kind == ZSharpTokenKind.EndOfFile;

    public int Save() => Index;

    public void Restore(int index) => Index = index;

    public ZSharpToken Advance()
    {
        ZSharpToken token = Current;
        if (Index < m_tokens.Count - 1)
            Index++;
        return token;
    }

    public bool TryConsumeSymbol(string symbol)
    {
        if (!Current.IsSymbol(symbol))
            return false;

        Advance();
        return true;
    }

    public bool TryConsumeKeyword(string keyword)
    {
        if (!Current.IsIdentifier(keyword))
            return false;

        Advance();
        return true;
    }
}
