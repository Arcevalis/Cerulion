namespace Cerulion.ZSharp.Lexer;

public enum ZSharpTokenKind
{
    EndOfFile,
    Identifier,
    Integer,
    Float,
    String,
    Symbol,

    /// <summary>
    /// A <c>#include "path"</c> directive. The token text is the include path.
    /// </summary>
    Include
}
