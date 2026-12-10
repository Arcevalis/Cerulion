using System.Collections.Generic;

namespace Cerulion.ZSharp.Semantic;

public sealed class ZSharpBoundField
{
    public readonly ZSharpFieldInfo Field;
    public readonly ZSharpBoundExpression? Initializer;

    public ZSharpBoundField(ZSharpFieldInfo field, ZSharpBoundExpression? initializer)
    {
        Field = field;
        Initializer = initializer;
    }
}

public sealed class ZSharpBoundMethod
{
    public readonly ZSharpMethodInfo Method;
    public readonly ZSharpBoundBlock Body;

    public ZSharpBoundMethod(ZSharpMethodInfo method, ZSharpBoundBlock body)
    {
        Method = method;
        Body = body;
    }
}

/// <summary>
/// One inline state code block. The ordinal is what the frame's generated action
/// passes back, so it has to match the parser's numbering.
/// </summary>
public sealed class ZSharpBoundStateCode
{
    public readonly int Index;
    public readonly ZSharpSpan Span;
    public readonly ZSharpBoundBlock Body;

    public ZSharpBoundStateCode(int index, ZSharpSpan span, ZSharpBoundBlock body)
    {
        Index = index;
        Span = span;
        Body = body;
    }
}

/// <summary>
/// One script class, ready for code generation. <see cref="Slot"/> is the index
/// of its generated class, or -1 when the class needs no class of its own.
/// </summary>
public sealed class ZSharpBoundClass
{
    public readonly string Name;
    public readonly ZSharpClassInfo Info;
    public readonly List<ZSharpBoundField> Fields = [];
    public readonly List<ZSharpBoundMethod> Methods = [];
    public readonly List<ZSharpBoundStateCode> StateCodes = [];

    public int Slot = -1;

    /// <summary>The generated class this one derives from, or null for ZBehavior.</summary>
    public ZSharpBoundClass? BehaviorBase;

    /// <summary>The class whose generated type this class uses, or null for none.</summary>
    public ZSharpBoundClass? BehaviorOwner;

    /// <summary>
    /// The signature of the save layout this class's generated code publishes, or 0 when
    /// it saves no field at all. It is hashed from the saved field names and declared
    /// types of this class and its generated bases, so a save can tell whether the class
    /// that wrote it still has the same fields; see
    /// <see cref="ZSharpSaveLayout.SignatureOf"/>.
    /// </summary>
    public ulong SaveLayoutSignature;

    public ZSharpBoundClass(string name, ZSharpClassInfo info)
    {
        Name = name;
        Info = info;
    }

    public bool HasOwnBehavior => Slot >= 0;
    public bool HasBehavior => BehaviorOwner != null;
}

/// <summary>
/// The typed program: everything a backend needs, and nothing that depends on a
/// particular backend.
/// </summary>
public sealed class ZSharpBoundTree
{
    public static readonly ZSharpBoundTree Empty = new([], []);

    public readonly IReadOnlyList<ZSharpBoundClass> Classes;
    public readonly IReadOnlyList<ZSharpSourceFile> Sources;

    public ZSharpBoundTree(IReadOnlyList<ZSharpBoundClass> classes, IReadOnlyList<ZSharpSourceFile> sources)
    {
        Classes = classes;
        Sources = sources;
    }

    public bool HasExecutableCode
    {
        get
        {
            foreach (var boundClass in Classes)
            {
                if (boundClass.HasOwnBehavior)
                    return true;
            }

            return false;
        }
    }

    public int BehaviorClassCount
    {
        get
        {
            int count = 0;
            foreach (var boundClass in Classes)
            {
                if (boundClass.HasOwnBehavior)
                    count++;
            }

            return count;
        }
    }
}
