namespace Cerulion.ZSharp;

/// <summary>
/// A location inside a ZScript source file. Lines and columns are one based
/// so they match what users see in an editor.
/// </summary>
public readonly struct ZSharpSpan(string fileName, int line, int column)
{
    public static readonly ZSharpSpan None = new(string.Empty, 0, 0);

    public readonly string FileName = fileName;
    public readonly int Line = line;
    public readonly int Column = column;

    public readonly bool IsValid => Line > 0;

    public override string ToString() => IsValid ? $"{FileName}({Line},{Column})" : "<unknown>";
}
