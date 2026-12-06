namespace Cerulion.ZSharp.Parser;

/// <summary>
/// A parse failure with the location that should be reported. Produced instead
/// of being reported immediately so speculative reads (property values that may
/// be plain text) can decide whether the failure is worth a diagnostic.
/// </summary>
public readonly struct ZSharpParseError(string message, ZSharpSpan span)
{
    public readonly string Message = message;
    public readonly ZSharpSpan Span = span;

    public bool IsValid => !string.IsNullOrEmpty(Message);
}
