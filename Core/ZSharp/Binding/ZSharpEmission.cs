using System.Collections.Generic;

namespace Cerulion.ZSharp.Binding;

/// <summary>
/// DECORATE source produced for one ZScript class together with a map from
/// generated lines back to the ZScript source that produced them, so errors
/// from the DECORATE frontend can be reported at the right place.
/// </summary>
public sealed class ZSharpEmission
{
    public readonly string Text;

    /// <summary>
    /// One based line map. Index zero is unused and null.
    /// </summary>
    public readonly List<ZSharpSpan?> LineMap;

    public ZSharpEmission(string text, List<ZSharpSpan?> lineMap)
    {
        Text = text;
        LineMap = lineMap;
    }

    public ZSharpSpan? SpanForLine(int line)
    {
        if (line <= 0 || line >= LineMap.Count)
            return null;

        return LineMap[line];
    }
}
