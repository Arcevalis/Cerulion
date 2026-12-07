using System;
using System.Collections.Generic;
using NLog;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The drawing tags the renderer actually implements, as numbers.
/// </summary>
/// <remarks>
/// These are the reference's <c>DrawTextureTags</c> values, copied here so the
/// runtime does not have to depend on the semantic layer to read its own arguments.
/// <c>ZDrawTagTests</c> asserts every one of them against
/// <see cref="Semantic.ZSharpNativeConstants"/>, so the two copies cannot drift.
/// </remarks>
public static class ZSharpTags
{
    public const int TagUser = 1 << 30;
    public const int Base = TagUser + 5000;

    public const int DestWidth = 1073746825;
    public const int DestHeight = 1073746826;
    public const int Alpha = 1073746827;
    public const int FillColor = 1073746828;
    public const int Clean = 1073746831;
    public const int Size320x200 = 1073746832;
    public const int CleanNoMove = 1073746834;
    public const int VirtualWidth = 1073746840;
    public const int VirtualHeight = 1073746841;
    public const int TopOffset = 1073746842;
    public const int LeftOffset = 1073746843;
    public const int CenterOffset = 1073746844;
    public const int KeepRatio = 1073746855;
    public const int DestWidthF = 1073746862;
    public const int DestHeightF = 1073746863;
    public const int TopOffsetF = 1073746864;
    public const int LeftOffsetF = 1073746865;
    public const int VirtualWidthF = 1073746866;
    public const int VirtualHeightF = 1073746867;
    public const int Color = 1073746873;
    public const int SrcX = 1073746875;
    public const int SrcY = 1073746876;
    public const int SrcWidth = 1073746877;
    public const int SrcHeight = 1073746878;
    public const int ScaleX = 1073746885;
    public const int ScaleY = 1073746886;

    /// <summary>
    /// <c>DTA_RenderStyle</c>. Carried so a test can name a tag this engine
    /// deliberately does not implement.
    /// </summary>
    public const int RenderStyle = 1073746856;

    /// <summary><c>DTA_TranslationIndex</c>, for the same reason as <see cref="RenderStyle"/>.</summary>
    public const int TranslationIndex = 1073746829;
}

/// <summary>
/// The <c>DTA_*</c> tag list a <c>Screen</c> drawing call passes after its fixed
/// arguments, read into the values this engine honours.
/// </summary>
/// <remarks>
/// A tag this engine does not implement is skipped, so a mod that passes one draws
/// without that effect instead of drawing nothing. Each unsupported tag is logged
/// once per session under <c>ZS0006</c> rather than once per frame.
/// </remarks>
internal readonly struct ZDrawTags
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();
    private static readonly HashSet<int> s_reported = [];
    private static readonly object s_lock = new();

    public readonly bool HasAlpha;
    public readonly float Alpha;
    public readonly bool HasColor;
    public readonly int Color;
    public readonly float ScaleX;
    public readonly float ScaleY;
    public readonly int DestWidth;
    public readonly int DestHeight;
    public readonly int VirtualWidth;
    public readonly int VirtualHeight;
    public readonly bool Use320x200;
    public readonly bool Clean;
    public readonly bool CleanNoMove;
    public readonly bool KeepRatio;
    public readonly int SrcX;
    public readonly int SrcY;
    public readonly int SrcWidth;
    public readonly int SrcHeight;
    public readonly int LeftOffset;
    public readonly int TopOffset;
    public readonly bool HasLeftOffset;
    public readonly bool HasTopOffset;
    public readonly bool CenterOffset;
    public readonly bool HasSource;

    /// <summary>True when the call asked for a virtual coordinate space.</summary>
    public readonly bool HasVirtual;

    private ZDrawTags(in Parser parser)
    {
        HasAlpha = parser.HasAlpha;
        Alpha = parser.Alpha;
        HasColor = parser.HasColor;
        Color = parser.Color;
        ScaleX = parser.ScaleX;
        ScaleY = parser.ScaleY;
        DestWidth = parser.DestWidth;
        DestHeight = parser.DestHeight;
        VirtualWidth = parser.VirtualWidth;
        VirtualHeight = parser.VirtualHeight;
        Use320x200 = parser.Use320x200;
        Clean = parser.Clean;
        CleanNoMove = parser.CleanNoMove;
        KeepRatio = parser.KeepRatio;
        SrcX = parser.SrcX;
        SrcY = parser.SrcY;
        SrcWidth = parser.SrcWidth;
        SrcHeight = parser.SrcHeight;
        LeftOffset = parser.LeftOffset;
        TopOffset = parser.TopOffset;
        HasLeftOffset = parser.HasLeftOffset;
        HasTopOffset = parser.HasTopOffset;
        CenterOffset = parser.CenterOffset;
        HasSource = parser.HasSource;
        HasVirtual = parser.Use320x200 || (parser.VirtualWidth > 0 && parser.VirtualHeight > 0);
    }

    public static ZDrawTags Parse(ZVarArgs args)
    {
        Parser parser = new();
        int count = args.Count;

        // The list is a flat tag, value, tag, value sequence. A trailing tag with no
        // value is ignored rather than read as zero.
        for (int i = 0; i + 1 < count; i += 2)
        {
            int tag = args.Int32(i);

            switch (tag)
            {
                case ZSharpTags.Alpha:
                    parser.HasAlpha = true;
                    // The reference clamps the requested alpha to 0..1; an unclamped
                    // value reaches the renderer and is undefined there.
                    parser.Alpha = Math.Clamp((float)args.Double(i + 1), 0.0f, 1.0f);
                    break;
                case ZSharpTags.Color:
                case ZSharpTags.FillColor:
                    parser.HasColor = true;
                    parser.Color = args.Int32(i + 1);
                    break;
                case ZSharpTags.ScaleX:
                    parser.ScaleX = (float)args.Double(i + 1);
                    break;
                case ZSharpTags.ScaleY:
                    parser.ScaleY = (float)args.Double(i + 1);
                    break;
                case ZSharpTags.DestWidth:
                case ZSharpTags.DestWidthF:
                    parser.DestWidth = Math.Max(0, args.Int32(i + 1));
                    break;
                case ZSharpTags.DestHeight:
                case ZSharpTags.DestHeightF:
                    parser.DestHeight = Math.Max(0, args.Int32(i + 1));
                    break;
                case ZSharpTags.VirtualWidth:
                case ZSharpTags.VirtualWidthF:
                    parser.VirtualWidth = Math.Max(0, args.Int32(i + 1));
                    break;
                case ZSharpTags.VirtualHeight:
                case ZSharpTags.VirtualHeightF:
                    parser.VirtualHeight = Math.Max(0, args.Int32(i + 1));
                    break;
                case ZSharpTags.Size320x200:
                    parser.Use320x200 = args.Bool(i + 1);
                    break;
                case ZSharpTags.Clean:
                    parser.Clean = args.Bool(i + 1);
                    break;
                case ZSharpTags.CleanNoMove:
                    parser.CleanNoMove = args.Bool(i + 1);
                    break;
                case ZSharpTags.KeepRatio:
                    parser.KeepRatio = args.Bool(i + 1);
                    break;
                case ZSharpTags.SrcX:
                    parser.SrcX = Math.Max(0, args.Int32(i + 1));
                    parser.HasSource = true;
                    break;
                case ZSharpTags.SrcY:
                    parser.SrcY = Math.Max(0, args.Int32(i + 1));
                    parser.HasSource = true;
                    break;
                case ZSharpTags.SrcWidth:
                    parser.SrcWidth = Math.Max(0, args.Int32(i + 1));
                    parser.HasSource = true;
                    break;
                case ZSharpTags.SrcHeight:
                    parser.SrcHeight = Math.Max(0, args.Int32(i + 1));
                    parser.HasSource = true;
                    break;
                case ZSharpTags.LeftOffset:
                case ZSharpTags.LeftOffsetF:
                    parser.LeftOffset = args.Int32(i + 1);
                    parser.HasLeftOffset = true;
                    break;
                case ZSharpTags.TopOffset:
                case ZSharpTags.TopOffsetF:
                    parser.TopOffset = args.Int32(i + 1);
                    parser.HasTopOffset = true;
                    break;
                case ZSharpTags.CenterOffset:
                    parser.CenterOffset = args.Bool(i + 1);
                    break;
                default:
                    ReportUnsupported(tag);
                    break;
            }
        }

        return new ZDrawTags(in parser);
    }

    /// <summary>
    /// Logs an unimplemented tag once. The same tag in a later frame is silent, so a
    /// mod that passes one cannot flood the log at 35 Hz.
    /// </summary>
    private static void ReportUnsupported(int tag)
    {
        lock (s_lock)
        {
            if (!s_reported.Add(tag))
                return;
        }

        // ZS0006 is a warning everywhere else, so a tag a mod asked for and did not get
        // is reported at the same level here; the once-per-tag guard keeps it to one line.
        Log.Warn("{0}: ZScript drawing tag {1} is not supported and was ignored",
            Diagnostics.ZSharpDiagnosticCode.UnsupportedConstruct, tag);
    }

    private struct Parser
    {
        public bool HasAlpha;
        public float Alpha;
        public bool HasColor;
        public int Color;
        public float ScaleX;
        public float ScaleY;
        public int DestWidth;
        public int DestHeight;
        public int VirtualWidth;
        public int VirtualHeight;
        public bool Use320x200;
        public bool Clean;
        public bool CleanNoMove;
        public bool KeepRatio;
        public int SrcX;
        public int SrcY;
        public int SrcWidth;
        public int SrcHeight;
        public int LeftOffset;
        public int TopOffset;
        public bool HasLeftOffset;
        public bool HasTopOffset;
        public bool CenterOffset;
        public bool HasSource;

        public Parser()
        {
            Alpha = 1.0f;
            Color = unchecked((int)0xFFFFFFFF);
            ScaleX = 1.0f;
            ScaleY = 1.0f;
        }
    }
}
