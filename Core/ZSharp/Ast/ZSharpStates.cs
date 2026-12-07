using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

public enum ZSharpStateBranchType
{
    Stop,
    Loop,
    Wait,
    Fail
}

public abstract class ZSharpStateElement
{
    public readonly ZSharpSpan Span;

    protected ZSharpStateElement(ZSharpSpan span)
    {
        Span = span;
    }
}

public sealed class ZSharpStateLabel : ZSharpStateElement
{
    public readonly string Name;

    public ZSharpStateLabel(string name, ZSharpSpan span) : base(span)
    {
        Name = name;
    }
}

public sealed class ZSharpStateBranch : ZSharpStateElement
{
    public readonly ZSharpStateBranchType Type;

    public ZSharpStateBranch(ZSharpStateBranchType type, ZSharpSpan span) : base(span)
    {
        Type = type;
    }
}

public sealed class ZSharpStateGoto : ZSharpStateElement
{
    public readonly string Label;
    public readonly string? ParentLabel;
    public readonly int Offset;

    public ZSharpStateGoto(string label, string? parentLabel, int offset, ZSharpSpan span) : base(span)
    {
        Label = label;
        ParentLabel = parentLabel;
        Offset = offset;
    }
}

public sealed class ZSharpActionCall
{
    public readonly string Name;
    public readonly List<ZSharpValue> Arguments;
    public readonly ZSharpSpan Span;

    public ZSharpActionCall(string name, List<ZSharpValue> arguments, ZSharpSpan span)
    {
        Name = name;
        Arguments = arguments;
        Span = span;
    }
}

public sealed class ZSharpStateFrame : ZSharpStateElement
{
    /// <summary>Sprite name as written, without quotes.</summary>
    public readonly string Sprite;

    /// <summary>Frame letters as written, for example "A" or "AB".</summary>
    public readonly string Frames;

    /// <summary>Duration as written, for example "4", "-1" or "random(2,8)".</summary>
    public readonly string Tics;

    public readonly List<string> FrameProperties = [];
    public ZSharpActionCall? Action;

    /// <summary>
    /// The code block attached to this frame, run when the frame is entered.
    /// <see cref="CodeIndex"/> is assigned by the parser and is the ordinal the
    /// generated behavior dispatches on.
    /// </summary>
    public ZSharpBlockStatement? Code;
    public int CodeIndex = -1;

    public ZSharpStateFrame(string sprite, string frames, string tics, ZSharpActionCall? action, ZSharpSpan span) : base(span)
    {
        Sprite = sprite;
        Frames = frames;
        Tics = tics;
        Action = action;
    }
}

public sealed class ZSharpStatesBlock
{
    public readonly List<ZSharpStateElement> Elements = [];
    public readonly ZSharpSpan Span;

    public ZSharpStatesBlock(ZSharpSpan span)
    {
        Span = span;
    }
}
