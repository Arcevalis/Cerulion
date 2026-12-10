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

    /// <summary>
    /// A member of a function body or field did not type check. The class keeps
    /// its actor definition but does not execute.
    /// </summary>
    public const string SemanticError = "ZS0016";

    /// <summary>Code generation or C# compilation failed for the whole unit.</summary>
    public const string CodeGenerationFailed = "ZS0017";

    /// <summary>
    /// Script execution is not available in this build (for example a NativeAOT
    /// publish). Declarations still load.
    /// </summary>
    public const string ExecutionUnavailable = "ZS0018";

    /// <summary>The script compilation cache could not be read or written; the build ran without it.</summary>
    public const string CacheFailure = "ZS0019";

    /// <summary>
    /// A script method threw or exceeded its execution budget at run time and
    /// the behavior was disabled.
    /// </summary>
    public const string RuntimeFault = "ZS0020";

    /// <summary>
    /// A drawing call was made while no frame hook was running, so there was
    /// nothing to draw into. The draw is dropped and reported once per class; the
    /// class keeps running, because a HUD that draws from the wrong hook is a
    /// layout bug, not a broken script.
    /// </summary>
    public const string ScreenOutsideFrameHook = "ZS0021";

    /// <summary>
    /// A saved script state was written by an older state format or by a different
    /// version of the class that loads it. Its fields are reset to their
    /// initializers and the class keeps running; the save itself still loads.
    /// Reported once per class.
    /// </summary>
    public const string ScriptStateReset = "ZS0022";
}
