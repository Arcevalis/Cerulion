using System;
using System.Collections.Generic;
using Cerulion.ZSharp.Ast;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// The engine constants a script may read by name without declaring anything.
/// Every value is copied verbatim from the reference port's declarations
/// (<c>wadsrc/static/zscript/engine/base.zs</c> and
/// <c>wadsrc/static/zscript/actors/player/player.zs</c>), so a mod that uses one
/// gets the number the reference would give it.
/// </summary>
/// <remarks>
/// A script declaration wins over a name here: the binder consults its own
/// constant table and the class members first, so a mod can shadow
/// <c>DTA_Alpha</c> or <c>CR_RED</c> if it really wants to. Nothing in this file
/// is a variable, so nothing here can be assigned to.
/// </remarks>
public static class ZSharpNativeConstants
{
    /// <summary><c>TAG_USER</c>, the base every user tag is counted from.</summary>
    public const int TagUser = 1 << 30;

    private static readonly Dictionary<string, ZSharpConstantValue> Unqualified = new(StringComparer.OrdinalIgnoreCase)
    {
        // ── DrawTextureTags (engine/base.zs) ────────────────────────────────
        // DTA_Base = TAG_USER + 5000 and the rest follow without gaps. Only the
        // tags this engine honours are documented in ZSHARP.md; an unknown tag is
        // still a valid number here, so a mod that passes one is diagnosed at the
        // draw call rather than at the constant.
        ["TAG_USER"] = Integer(TagUser),
        ["DTA_Base"] = Integer(1073746824),
        ["DTA_DestWidth"] = Integer(1073746825),
        ["DTA_DestHeight"] = Integer(1073746826),
        ["DTA_Alpha"] = Integer(1073746827),
        ["DTA_FillColor"] = Integer(1073746828),
        ["DTA_TranslationIndex"] = Integer(1073746829),
        ["DTA_AlphaChannel"] = Integer(1073746830),
        ["DTA_Clean"] = Integer(1073746831),
        ["DTA_320x200"] = Integer(1073746832),
        ["DTA_Bottom320x200"] = Integer(1073746833),
        ["DTA_CleanNoMove"] = Integer(1073746834),
        ["DTA_CleanNoMove_1"] = Integer(1073746835),
        ["DTA_FlipX"] = Integer(1073746836),
        ["DTA_ShadowColor"] = Integer(1073746837),
        ["DTA_ShadowAlpha"] = Integer(1073746838),
        ["DTA_Shadow"] = Integer(1073746839),
        ["DTA_VirtualWidth"] = Integer(1073746840),
        ["DTA_VirtualHeight"] = Integer(1073746841),
        ["DTA_TopOffset"] = Integer(1073746842),
        ["DTA_LeftOffset"] = Integer(1073746843),
        ["DTA_CenterOffset"] = Integer(1073746844),
        ["DTA_CenterBottomOffset"] = Integer(1073746845),
        ["DTA_WindowLeft"] = Integer(1073746846),
        ["DTA_WindowRight"] = Integer(1073746847),
        ["DTA_ClipTop"] = Integer(1073746848),
        ["DTA_ClipBottom"] = Integer(1073746849),
        ["DTA_ClipLeft"] = Integer(1073746850),
        ["DTA_ClipRight"] = Integer(1073746851),
        ["DTA_Masked"] = Integer(1073746852),
        ["DTA_HUDRules"] = Integer(1073746853),
        ["DTA_HUDRulesC"] = Integer(1073746854),
        ["DTA_KeepRatio"] = Integer(1073746855),
        ["DTA_RenderStyle"] = Integer(1073746856),
        ["DTA_ColorOverlay"] = Integer(1073746857),
        ["DTA_Internal1"] = Integer(1073746858),
        ["DTA_Internal2"] = Integer(1073746859),
        ["DTA_Desaturate"] = Integer(1073746860),
        ["DTA_Fullscreen"] = Integer(1073746861),
        ["DTA_DestWidthF"] = Integer(1073746862),
        ["DTA_DestHeightF"] = Integer(1073746863),
        ["DTA_TopOffsetF"] = Integer(1073746864),
        ["DTA_LeftOffsetF"] = Integer(1073746865),
        ["DTA_VirtualWidthF"] = Integer(1073746866),
        ["DTA_VirtualHeightF"] = Integer(1073746867),
        ["DTA_WindowLeftF"] = Integer(1073746868),
        ["DTA_WindowRightF"] = Integer(1073746869),
        ["DTA_TextLen"] = Integer(1073746870),
        ["DTA_CellX"] = Integer(1073746871),
        ["DTA_CellY"] = Integer(1073746872),
        ["DTA_Color"] = Integer(1073746873),
        ["DTA_FlipY"] = Integer(1073746874),
        ["DTA_SrcX"] = Integer(1073746875),
        ["DTA_SrcY"] = Integer(1073746876),
        ["DTA_SrcWidth"] = Integer(1073746877),
        ["DTA_SrcHeight"] = Integer(1073746878),
        ["DTA_LegacyRenderStyle"] = Integer(1073746879),
        ["DTA_Internal3"] = Integer(1073746880),
        ["DTA_Spacing"] = Integer(1073746881),
        ["DTA_Monospace"] = Integer(1073746882),
        ["DTA_FullscreenEx"] = Integer(1073746883),
        ["DTA_FullscreenScale"] = Integer(1073746884),
        ["DTA_ScaleX"] = Integer(1073746885),
        ["DTA_ScaleY"] = Integer(1073746886),
        ["DTA_ViewportX"] = Integer(1073746887),
        ["DTA_ViewportY"] = Integer(1073746888),
        ["DTA_ViewportWidth"] = Integer(1073746889),
        ["DTA_ViewportHeight"] = Integer(1073746890),
        ["DTA_CenterOffsetRel"] = Integer(1073746891),
        ["DTA_TopLeft"] = Integer(1073746892),
        ["DTA_Pin"] = Integer(1073746893),
        ["DTA_Rotate"] = Integer(1073746894),
        ["DTA_FlipOffsets"] = Integer(1073746895),
        ["DTA_Indexed"] = Integer(1073746896),
        ["DTA_CleanTop"] = Integer(1073746897),
        ["DTA_NoOffset"] = Integer(1073746898),
        ["DTA_Localize"] = Integer(1073746899),

        // ── EScaleMode (engine/base.zs) ─────────────────────────────────────
        ["FSMode_None"] = Integer(0),
        ["FSMode_ScaleToFit"] = Integer(1),
        ["FSMode_ScaleToFill"] = Integer(2),
        ["FSMode_ScaleToFit43"] = Integer(3),
        ["FSMode_ScaleToScreen"] = Integer(4),
        ["FSMode_ScaleToFit43Top"] = Integer(5),
        ["FSMode_ScaleToFit43Bottom"] = Integer(6),
        ["FSMode_ScaleToHeight"] = Integer(7),
        ["FSMode_Max"] = Integer(8),
        ["FSMode_Predefined"] = Integer(1000),
        ["FSMode_Fit320x200"] = Integer(1000),
        ["FSMode_Fit320x240"] = Integer(1001),
        ["FSMode_Fit640x400"] = Integer(1002),
        ["FSMode_Fit640x480"] = Integer(1003),
        ["FSMode_Fit320x200Top"] = Integer(1004),
        ["FSMode_Predefined_Max"] = Integer(1005),

        // ── ERenderStyle (engine/base.zs) ───────────────────────────────────
        // Only carried so a mod that mentions one parses; DTA_RenderStyle and
        // A_OverlayRenderStyle are not implemented.
        ["STYLE_None"] = Integer(0),
        ["STYLE_Normal"] = Integer(1),
        ["STYLE_Fuzzy"] = Integer(2),
        ["STYLE_SoulTrans"] = Integer(3),
        ["STYLE_OptFuzzy"] = Integer(4),
        ["STYLE_Stencil"] = Integer(5),
        ["STYLE_Translucent"] = Integer(6),
        ["STYLE_Add"] = Integer(7),
        ["STYLE_Shaded"] = Integer(8),
        ["STYLE_TranslucentStencil"] = Integer(9),
        ["STYLE_Shadow"] = Integer(10),
        ["STYLE_Subtract"] = Integer(11),
        ["STYLE_AddStencil"] = Integer(12),
        ["STYLE_AddShaded"] = Integer(13),
        ["STYLE_Multiply"] = Integer(14),
        ["STYLE_InverseMultiply"] = Integer(15),
        ["STYLE_ColorBlend"] = Integer(16),
        ["STYLE_Source"] = Integer(17),
        ["STYLE_ColorAdd"] = Integer(18),

        // ── Font text colours (engine/base.zs) ──────────────────────────────
        // Two characters each: the colour escape (octal 034, U+001C) and a letter.
        // Every one of these is also readable as Font.TEXTCOLOR_*.
        ["TEXTCOLOR_BRICK"] = Text("\u001CA"),
        ["TEXTCOLOR_TAN"] = Text("\u001CB"),
        ["TEXTCOLOR_GRAY"] = Text("\u001CC"),
        ["TEXTCOLOR_GREY"] = Text("\u001CC"),
        ["TEXTCOLOR_GREEN"] = Text("\u001CD"),
        ["TEXTCOLOR_BROWN"] = Text("\u001CE"),
        ["TEXTCOLOR_GOLD"] = Text("\u001CF"),
        ["TEXTCOLOR_RED"] = Text("\u001CG"),
        ["TEXTCOLOR_BLUE"] = Text("\u001CH"),
        ["TEXTCOLOR_ORANGE"] = Text("\u001CI"),
        ["TEXTCOLOR_WHITE"] = Text("\u001CJ"),
        ["TEXTCOLOR_YELLOW"] = Text("\u001CK"),
        ["TEXTCOLOR_UNTRANSLATED"] = Text("\u001CL"),
        ["TEXTCOLOR_BLACK"] = Text("\u001CM"),
        ["TEXTCOLOR_LIGHTBLUE"] = Text("\u001CN"),
        ["TEXTCOLOR_CREAM"] = Text("\u001CO"),
        ["TEXTCOLOR_OLIVE"] = Text("\u001CP"),
        ["TEXTCOLOR_DARKGREEN"] = Text("\u001CQ"),
        ["TEXTCOLOR_DARKRED"] = Text("\u001CR"),
        ["TEXTCOLOR_DARKBROWN"] = Text("\u001CS"),
        ["TEXTCOLOR_PURPLE"] = Text("\u001CT"),
        ["TEXTCOLOR_DARKGRAY"] = Text("\u001CU"),
        ["TEXTCOLOR_CYAN"] = Text("\u001CV"),
        ["TEXTCOLOR_ICE"] = Text("\u001CW"),
        ["TEXTCOLOR_FIRE"] = Text("\u001CX"),
        ["TEXTCOLOR_SAPPHIRE"] = Text("\u001CY"),
        ["TEXTCOLOR_TEAL"] = Text("\u001CZ"),
        ["TEXTCOLOR_NORMAL"] = Text("\u001C-"),
        ["TEXTCOLOR_BOLD"] = Text("\u001C+"),
        ["TEXTCOLOR_CHAT"] = Text("\u001C*"),
        ["TEXTCOLOR_TEAMCHAT"] = Text("\u001C!"),

        // ── EPSPLayers / psprites (constants.zs) ────────────────────────────
        // Layer 0 is not a layer: the reference reads it as "the layer the running
        // frame belongs to", and this engine reads it as the weapon layer.
        ["PSP_STRIFEHANDS"] = Integer(-1),
        ["PSP_WEAPON"] = Integer(1),
        ["PSP_FLASH"] = Integer(1000),
        ["PSP_TARGETCENTER"] = Integer(2147483645),
        ["PSP_TARGETLEFT"] = Integer(2147483646),
        ["PSP_TARGETRIGHT"] = Integer(2147483647),

        // ── A_OverlayOffset / A_OverlayScale flags ──────────────────────────
        ["WOF_KEEPX"] = Integer(1),
        ["WOF_KEEPY"] = Integer(2),
        ["WOF_ADD"] = Integer(4),
        ["WOF_INTERPOLATE"] = Integer(8),
        ["WOF_RELATIVE"] = Integer(16),
        ["WOF_ZEROY"] = Integer(32),

        // ── PSprite flags ───────────────────────────────────────────────────
        ["PSPF_ADDWEAPON"] = Integer(1),
        ["PSPF_ADDBOB"] = Integer(2),
        ["PSPF_POWDOUBLE"] = Integer(4),
        ["PSPF_CVARFAST"] = Integer(8),
        ["PSPF_ALPHA"] = Integer(16),
        ["PSPF_RENDERSTYLE"] = Integer(32),
        ["PSPF_FLIP"] = Integer(64),
        ["PSPF_FORCEALPHA"] = Integer(128),
        ["PSPF_FORCESTYLE"] = Integer(256),
        ["PSPF_MIRROR"] = Integer(512),
        ["PSPF_PLAYERTRANSLATED"] = Integer(1024),
        ["PSPF_PIVOTPERCENT"] = Integer(2048),
        ["PSPF_INTERPOLATE"] = Integer(4096),

        // ── EPSpriteAlign ───────────────────────────────────────────────────
        ["PSPA_TOP"] = Integer(0),
        ["PSPA_CENTER"] = Integer(1),
        ["PSPA_BOTTOM"] = Integer(2),
        ["PSPA_LEFT"] = Integer(0),
        ["PSPA_RIGHT"] = Integer(2)
    };

    /// <summary>
    /// Constants that only exist inside a native type, so they must be written
    /// qualified: <c>Font.CR_RED</c>, <c>TexMan.Type_MiscPatch</c>,
    /// <c>PSprite.WEAPON</c>.
    /// </summary>
    private static readonly Dictionary<string, ZSharpConstantValue> Qualified = new(StringComparer.OrdinalIgnoreCase)
    {
        // ── Font.EColorRange (engine/base.zs) ───────────────────────────────
        ["Font.CR_UNDEFINED"] = Integer(-1),
        ["Font.CR_NATIVEPAL"] = Integer(-1),
        ["Font.CR_BRICK"] = Integer(0),
        ["Font.CR_TAN"] = Integer(1),
        ["Font.CR_GRAY"] = Integer(2),
        ["Font.CR_GREY"] = Integer(2),
        ["Font.CR_GREEN"] = Integer(3),
        ["Font.CR_BROWN"] = Integer(4),
        ["Font.CR_GOLD"] = Integer(5),
        ["Font.CR_RED"] = Integer(6),
        ["Font.CR_BLUE"] = Integer(7),
        ["Font.CR_ORANGE"] = Integer(8),
        ["Font.CR_WHITE"] = Integer(9),
        ["Font.CR_YELLOW"] = Integer(10),
        ["Font.CR_UNTRANSLATED"] = Integer(11),
        ["Font.CR_BLACK"] = Integer(12),
        ["Font.CR_LIGHTBLUE"] = Integer(13),
        ["Font.CR_CREAM"] = Integer(14),
        ["Font.CR_OLIVE"] = Integer(15),
        ["Font.CR_DARKGREEN"] = Integer(16),
        ["Font.CR_DARKRED"] = Integer(17),
        ["Font.CR_DARKBROWN"] = Integer(18),
        ["Font.CR_PURPLE"] = Integer(19),
        ["Font.CR_DARKGRAY"] = Integer(20),
        ["Font.CR_CYAN"] = Integer(21),
        ["Font.CR_ICE"] = Integer(22),
        ["Font.CR_FIRE"] = Integer(23),
        ["Font.CR_SAPPHIRE"] = Integer(24),
        ["Font.CR_TEAL"] = Integer(25),
        ["Font.NUM_TEXT_COLORS"] = Integer(26),

        // ── TexMan.EUseTypes (engine/base.zs) ───────────────────────────────
        // The reference spells these Type_*; the TYPE_* spelling some documentation
        // uses is accepted as well so either form binds.
        ["TexMan.Type_Any"] = Integer(0),
        ["TexMan.Type_Wall"] = Integer(1),
        ["TexMan.Type_Flat"] = Integer(2),
        ["TexMan.Type_Sprite"] = Integer(3),
        ["TexMan.Type_WallPatch"] = Integer(4),
        ["TexMan.Type_Build"] = Integer(5),
        ["TexMan.Type_SkinSprite"] = Integer(6),
        ["TexMan.Type_Decal"] = Integer(7),
        ["TexMan.Type_MiscPatch"] = Integer(8),
        ["TexMan.Type_FontChar"] = Integer(9),
        ["TexMan.Type_Override"] = Integer(10),
        ["TexMan.Type_Autopage"] = Integer(11),
        ["TexMan.Type_SkinGraphic"] = Integer(12),
        ["TexMan.Type_Null"] = Integer(13),
        ["TexMan.Type_FirstDefined"] = Integer(14),
        ["TexMan.TYPE_Any"] = Integer(0),
        ["TexMan.TYPE_Wall"] = Integer(1),
        ["TexMan.TYPE_Flat"] = Integer(2),
        ["TexMan.TYPE_Sprite"] = Integer(3),
        ["TexMan.TYPE_WallPatch"] = Integer(4),
        ["TexMan.TYPE_Build"] = Integer(5),
        ["TexMan.TYPE_SkinSprite"] = Integer(6),
        ["TexMan.TYPE_Decal"] = Integer(7),
        ["TexMan.TYPE_MiscPatch"] = Integer(8),
        ["TexMan.TYPE_FontChar"] = Integer(9),
        ["TexMan.TYPE_Override"] = Integer(10),
        ["TexMan.TYPE_Autopage"] = Integer(11),
        ["TexMan.TYPE_SkinGraphic"] = Integer(12),
        ["TexMan.TYPE_Null"] = Integer(13),
        ["TexMan.TYPE_FirstDefined"] = Integer(14),

        // ── TexMan.EFlags (engine/base.zs) ──────────────────────────────────
        ["TexMan.TryAny"] = Integer(1),
        ["TexMan.Overridable"] = Integer(2),
        ["TexMan.ReturnFirst"] = Integer(4),
        ["TexMan.AllowSkins"] = Integer(8),
        ["TexMan.ShortNameOnly"] = Integer(16),
        ["TexMan.DontCreate"] = Integer(32),
        ["TexMan.Localize"] = Integer(64),
        ["TexMan.ForceLookup"] = Integer(128),
        ["TexMan.NoAlias"] = Integer(256),

        // ── PSprite.PSPLayers (actors/player/player.zs) ─────────────────────
        // Layer 0 is deliberately unused; WEAPON is 1 and FLASH is 1000.
        ["PSprite.STRIFEHANDS"] = Integer(-1),
        ["PSprite.WEAPON"] = Integer(1),
        ["PSprite.FLASH"] = Integer(1000),
        ["PSprite.TARGETCENTER"] = Integer(2147483645),
        ["PSprite.TARGETLEFT"] = Integer(2147483646),
        ["PSprite.TARGETRIGHT"] = Integer(2147483647),

        // ── Sector.EPlane (mapdata.zs) ─────────────────────────────────────
        // A plane's position in the sector methods, where floor and ceiling pick the
        // plane and the rest pick a colour slot.
        ["Sector.floor"] = Integer(0),
        ["Sector.ceiling"] = Integer(1),
        ["Sector.walltop"] = Integer(2),
        ["Sector.wallbottom"] = Integer(3),
        ["Sector.sprites"] = Integer(4),

        // ── Sector.EMoveResult (mapdata.zs) ────────────────────────────────
        // What MoveFloor and MoveCeiling report: still travelling, stopped before the
        // destination (crushed or blocked), or reached it.
        ["Sector.MOVE_OK"] = Integer(0),
        ["Sector.MOVE_CRUSHED"] = Integer(1),
        ["Sector.MOVE_PASTDEST"] = Integer(2),

        // ── SPAC activation mask (doomdata.h, and constants.zs in the reference's ZScript) ──
        // The activation types a line can be fired with, which is the `type` argument of
        // Line.Activate.
        ["SPAC_Cross"] = Integer(1),
        ["SPAC_Use"] = Integer(2),
        ["SPAC_MCross"] = Integer(4),
        ["SPAC_Impact"] = Integer(8),
        ["SPAC_Push"] = Integer(16),
        ["SPAC_PCross"] = Integer(32),
        ["SPAC_UseThrough"] = Integer(64),
        ["SPAC_AnyCross"] = Integer(128),
        ["SPAC_MUse"] = Integer(256),
        ["SPAC_MPush"] = Integer(512),
        ["SPAC_UseBack"] = Integer(1024),
        ["SPAC_Damage"] = Integer(2048),
        ["SPAC_Death"] = Integer(4096),
        ["SPAC_Walking"] = Integer(8192),
        ["SPAC_PlayerActivate"] = Integer(1243),

        // ── Side.ETexpart (mapdata.zs) ─────────────────────────────────────
        ["Side.top"] = Integer(0),
        ["Side.mid"] = Integer(1),
        ["Side.bottom"] = Integer(2),

        // ── ELineTraceFlags (constants.zs), the `flags` argument of LineTrace ──
        ["TRF_ABSPOSITION"] = Integer(1),
        ["TRF_ABSOFFSET"] = Integer(2),
        ["TRF_THRUSPECIES"] = Integer(4),
        ["TRF_THRUACTORS"] = Integer(8),
        ["TRF_THRUBLOCK"] = Integer(16),
        ["TRF_THRUHITSCAN"] = Integer(32),
        ["TRF_NOSKY"] = Integer(64),
        ["TRF_ALLACTORS"] = Integer(128),
        ["TRF_SOLIDACTORS"] = Integer(256),
        ["TRF_BLOCKUSE"] = Integer(512),
        ["TRF_BLOCKSELF"] = Integer(1024),

        // ── ETraceResult (doombase.zs), what FLineTraceData.HitType reports ──
        ["TRACE_HitNone"] = Integer(0),
        ["TRACE_HitFloor"] = Integer(1),
        ["TRACE_HitCeiling"] = Integer(2),
        ["TRACE_HitWall"] = Integer(3),
        ["TRACE_HitActor"] = Integer(4),
        ["TRACE_CrossingPortal"] = Integer(5),
        ["TRACE_HasHitSky"] = Integer(6)
    };

    private static ZSharpConstantValue Integer(long value) => ZSharpConstantValue.FromInteger(value);

    private static ZSharpConstantValue Text(string value) => ZSharpConstantValue.FromString(value);

    /// <summary>
    /// True when <paramref name="name"/> is an engine constant. The name may be
    /// qualified, as in <c>Font.CR_RED</c>.
    /// </summary>
    public static bool IsConstant(string name) =>
        Unqualified.ContainsKey(name) || Qualified.ContainsKey(name);

    /// <summary>
    /// Resolves an engine constant, or null when the name is not one. The caller
    /// checks its own declarations first, so a mod may shadow a name.
    /// </summary>
    public static ZSharpConstantValue? Resolve(string name)
    {
        if (Unqualified.TryGetValue(name, out ZSharpConstantValue? value))
            return value;

        return Qualified.TryGetValue(name, out value) ? value : null;
    }

    /// <summary>
    /// True when <paramref name="owner"/> is a native type that carries constants,
    /// so the binder can report a missing qualified name as "this type has no
    /// member" rather than "unknown name".
    /// </summary>
    public static bool HasConstants(string owner) =>
        owner.Equals("Font", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("TexMan", StringComparison.OrdinalIgnoreCase) ||
        owner.Equals("PSprite", StringComparison.OrdinalIgnoreCase);
}
