namespace Cerulion.ZSharp.Diagnostics;

/// <summary>
/// Stable diagnostic identifiers. Mod authors can search for these in
/// ZSHARP.md and in the log, so they must never be reused for a different
/// meaning.
/// </summary>
public static class ZSharpDiagnosticCode
{
    public const string LexicalError = "ZS0001";
    public const string UnexpectedToken = "ZS0002";
    public const string RedefinedConstant = "ZS0003";
    public const string IncludeNotFound = "ZS0004";
    public const string InlineStateCode = "ZS0005";
    public const string UnsupportedConstruct = "ZS0006";
    public const string DuplicateClass = "ZS0007";
    public const string UnknownParent = "ZS0008";
    public const string UnsupportedVersion = "ZS0009";
    public const string NonConstantExpression = "ZS0010";
    public const string InvalidClassBody = "ZS0011";
    public const string DefinitionExpansionFailed = "ZS0012";
    public const string IncludeDepthExceeded = "ZS0013";
    public const string SourceTooLarge = "ZS0014";

    /// <summary>
    /// A member inside a class could not be read and was skipped. This is a
    /// warning: the class still binds.
    /// </summary>
    public const string RecoveredMember = "ZS0015";
}
