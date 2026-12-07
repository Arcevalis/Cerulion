using System;
using Cerulion.Graphics.Fonts;
using Cerulion.Util;
using Cerulion.World;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The script facing <c>Font</c> functions. A <c>Font</c> is a font name at run
/// time, so these resolve it through the world's archive collection and measure the
/// glyphs the HUD will draw.
/// </summary>
/// <remarks>
/// Measuring does not need a screen target, which matters because a status bar lays
/// its text out in <c>Init</c> and only draws it in <c>Draw</c>.
/// </remarks>
public static class ZFontNatives
{
    public static int StringWidth(string fontName, string text, bool localize) =>
        Measure(fontName, text);

    /// <summary>The font's line height, which is what a bar adds per row of text.</summary>
    public static int GetHeight(string fontName) => Resolve(fontName)?.MaxHeight ?? 0;

    public static int GetCharWidth(string fontName, int code)
    {
        Font? font = Resolve(fontName);
        if (font == null || code < 0 || code > char.MaxValue)
            return 0;

        return WidthOf(font, (char)code);
    }

    /// <summary>
    /// A font name to use, or the empty string when the font is missing. The
    /// reference returns a "not found" font; a name is enough here because the
    /// drawing code falls back to the small font.
    /// </summary>
    public static string FindFont(string fontName) => Resolve(fontName) != null ? fontName : string.Empty;

    /// <summary>The font to use, falling back to the small font when it is missing.</summary>
    public static string GetFont(string fontName) =>
        Resolve(fontName) != null ? fontName : Constants.Fonts.Small;

    /// <summary>True when the font exists and has a glyph for every character.</summary>
    public static bool CanPrint(string fontName, string text, bool localize)
    {
        Font? font = Resolve(fontName);
        if (font == null)
            return false;

        if (string.IsNullOrEmpty(text))
            return true;

        for (int i = 0; i < text.Length; i++)
        {
            // A colour escape is the escape byte plus one character and is not a
            // glyph, so it must not be tested against the font: otherwise any string
            // with a TEXTCOLOR prefix reports that it cannot be printed.
            if (text[i] == '\u001C')
            {
                i++;
                continue;
            }

            if (!font.TryGet(text[i], out _))
                return false;
        }

        return true;
    }

    /// <summary>
    /// The width the text occupies at the font's natural size. Colour escape
    /// sequences are skipped, which is what the renderer does, so a string that
    /// carries <c>\034A</c> does not measure as if those bytes were glyphs.
    /// </summary>
    private static int Measure(string fontName, string text)
    {
        Font? font = Resolve(fontName);
        if (font == null || string.IsNullOrEmpty(text))
            return 0;

        int width = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];

            // A colour escape is the escape byte followed by one character.
            if (c == '\u001C')
            {
                i++;
                continue;
            }

            width += WidthOf(font, c);
        }

        return width;
    }

    private static int WidthOf(Font font, char c)
    {
        if (font.FixedWidth is { } fixedWidth)
            return fixedWidth;

        Glyph glyph = font.Get(c);
        int width = glyph.Area.Width;

        // The font may be stored at a larger scale than it is drawn at.
        if (font.UpscalingFactor > 1)
            width /= font.UpscalingFactor;

        return width;
    }

    private static Font? Resolve(string fontName)
    {
        if (string.IsNullOrEmpty(fontName) || WorldStatic.World is not { ArchiveCollection: not null })
            return null;

        return WorldStatic.World.ArchiveCollection.GetFont(fontName);
    }
}

/// <summary>
/// The script facing <c>TexMan</c> functions. A <c>TextureID</c> is a texture name,
/// so a lookup answers with the name the texture manager resolved, or the empty
/// string when there is no such texture.
/// </summary>
public static class ZTexManNatives
{
    /// <summary>
    /// Resolves a texture name in a use type namespace. This engine has one flat
    /// texture namespace, so the use type is accepted but does not change the
    /// answer; the flags are accepted for the same reason.
    /// </summary>
    public static string CheckForTexture(string name, int useType, int flags) =>
        ZTextures.TryGetSize(name, out _) ? name : string.Empty;

    /// <summary>The size a texture is drawn at, which is its own size here.</summary>
    public static ZVec2 GetScaledSize(string texture) =>
        ZTextures.TryGetSize(texture, out Geometry.Dimension size)
            ? new ZVec2(size.Width, size.Height)
            : ZVec2.Zero;

    /// <summary>The name a texture handle stands for, which is the handle itself.</summary>
    public static string GetName(string texture) => texture;

    /// <summary>
    /// True when the texture resolved to something. A <c>TextureID</c> is a name, and
    /// the empty one means "no texture", which is what the reference's invalid handle
    /// is for.
    /// </summary>
    public static bool IsValid(string texture) => ZTextures.TryGetSize(texture, out _);
}
