namespace Cerulion.ZSharp;

/// <summary>
/// One ZScript source file: a lump such as <c>ZSCRIPT</c> or a file pulled in
/// through <c>#include</c>.
/// </summary>
public sealed class ZSharpSourceFile
{
    public readonly string Name;
    public readonly string Text;

    public ZSharpSourceFile(string name, string text)
    {
        Name = name;
        Text = text;
    }

    public override string ToString() => Name;
}

/// <summary>
/// Resolves an include directive. The resolver receives the file the directive
/// was found in and the requested path, and returns the loaded source or null
/// when it does not exist.
/// </summary>
public delegate ZSharpSourceFile? ZSharpIncludeResolver(string includingFile, string includePath);
