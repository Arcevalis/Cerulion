using Cerulion.Geometry;
using Cerulion.Graphics;
using System.Collections.Generic;

namespace Cerulion.Graphics.Fonts;

/// <summary>
/// A font made from a single picture: the whole image is the glyph <c>A</c>, which is what the
/// reference does when a font name resolves to a texture rather than to a font definition.
/// </summary>
/// <remarks>
/// This is the <c>SetFont("E1M1LS")</c> plus <c>HudMessage(s:"A")</c> idiom: a mod ships a full
/// screen PNG and asks for it to be drawn as a HUD message. The reference's
/// <c>CreateSinglePicFont</c> reports <c>FirstChar == LastChar == 'A'</c>, so only that character
/// draws and anything else falls back to the same glyph. Keep the image as the font's atlas: the
/// HUD's text renderer crops its glyphs out of it like any other bitmap font.
/// </remarks>
public static class SinglePictureFont
{
    public static Font From(string name, Image image)
    {
        var area = new Dimension(image.Width, image.Height);
        var glyph = new Glyph('A', (0, 0), area, area);
        var glyphs = new Dictionary<char, Glyph> { ['A'] = glyph };
        return new Font(name, glyphs, image, defaultChar: 'A');
    }
}
