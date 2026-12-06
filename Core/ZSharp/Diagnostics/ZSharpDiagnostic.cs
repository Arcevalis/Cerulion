using Cerulion.ZSharp;

namespace Cerulion.ZSharp.Diagnostics;

/// <summary>
/// A single problem found while reading ZScript source.
/// </summary>
public sealed class ZSharpDiagnostic
{
    public readonly ZSharpSeverity Severity;
    public readonly string Code;
    public readonly string Message;
    public readonly ZSharpSpan Span;

    public ZSharpDiagnostic(ZSharpSeverity severity, string code, string message, ZSharpSpan span)
    {
        Severity = severity;
        Code = code;
        Message = message;
        Span = span;
    }

    public override string ToString()
    {
        string severity = Severity switch
        {
            ZSharpSeverity.Error => "error",
            ZSharpSeverity.Warning => "warning",
            _ => "info"
        };

        return Span.IsValid
            ? $"{Span.FileName}({Span.Line},{Span.Column}): {severity} {Code}: {Message}"
            : $"{severity} {Code}: {Message}";
    }
}
