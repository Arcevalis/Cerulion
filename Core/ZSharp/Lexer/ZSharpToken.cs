namespace Cerulion.ZSharp.Lexer;

/// <summary>
/// One lexical token. <see cref="Text"/> holds the decoded value for strings
/// and the raw spelling for everything else.
/// </summary>
public readonly struct ZSharpToken(ZSharpTokenKind kind, string text, ZSharpSpan span)
{
    public readonly ZSharpTokenKind Kind = kind;
    public readonly string Text = text;
    public readonly ZSharpSpan Span = span;

    public bool IsEnd => Kind == ZSharpTokenKind.EndOfFile;

    public bool IsSymbol(string symbol) =>
        Kind == ZSharpTokenKind.Symbol && string.Equals(Text, symbol, System.StringComparison.Ordinal);

    public bool IsIdentifier(string identifier) =>
        Kind == ZSharpTokenKind.Identifier && string.Equals(Text, identifier, System.StringComparison.OrdinalIgnoreCase);

    public override string ToString() => $"{Kind} '{Text}' @ {Span}";
}
