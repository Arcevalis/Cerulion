using Cerulion.Geometry;
using Cerulion.Render.Common.Enums;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// What a script's 2D drawing calls draw into. One is created per frame by the
/// world layer and captured by <see cref="ZScreen"/> for the duration of a frame
/// hook; a script never holds one.
/// </summary>
/// <remarks>
/// Coordinates are pixels in the surface's own coordinate space with the origin at
/// the top left and y growing down, which is what ZScript's <c>Screen</c> uses.
/// Colours are <c>0xAARRGGBB</c> integers, the representation a script's
/// <c>Color</c> has at run time.
/// </remarks>
public interface IZScreenTarget
{
    /// <summary>The width of the coordinate space currently in effect.</summary>
    int Width { get; }

    /// <summary>The height of the coordinate space currently in effect.</summary>
    int Height { get; }

    /// <summary>
    /// Draws a texture, scaled into the destination rectangle. A source rectangle
    /// with a non-positive size means "the whole texture".
    /// </summary>
    void Image(string texture, int x, int y, int width, int height, int sourceX, int sourceY, int sourceWidth,
        int sourceHeight, int rgba, float alpha);

    /// <summary>Draws text with a font at its natural size, times <paramref name="scale"/>.</summary>
    void Text(string text, string font, int x, int y, float scale, int rgba, float alpha);

    /// <summary>The size the text occupies at that font's natural size.</summary>
    Dimension MeasureText(string text, string font);

    /// <summary>Draws a one pixel line between two points.</summary>
    void Line(int x0, int y0, int x1, int y1, int rgba, float alpha);

    /// <summary>Fills a rectangle.</summary>
    void FillRect(int x, int y, int width, int height, int rgba, float alpha);

    /// <summary>Restricts every later draw to a rectangle. Cleared by <see cref="ClearClipRect"/>.</summary>
    void SetClipRect(int x, int y, int width, int height);

    void ClearClipRect();

    /// <summary>Adds a drawing offset that lasts until the matching pop.</summary>
    void PushOffset(int x, int y);

    void PopOffset();

    /// <summary>
    /// Draws in a virtual coordinate space of the given size until the matching pop.
    /// </summary>
    /// <param name="scale">How to map the virtual space onto the surface.</param>
    /// <param name="aspectRatio">The virtual space's aspect ratio.</param>
    void PushVirtualDimension(int width, int height, ResolutionScale scale, float aspectRatio);

    void PopVirtualDimension();

    /// <summary>The height of a font's glyphs, or a small default when it is missing.</summary>
    int GetFontHeight(string font);

    /// <summary>The natural size of a texture, or false when it is not loaded.</summary>
    bool TryGetTextureSize(string texture, out int width, out int height);

    /// <summary>A texture's own top left offset, which a HUD graphic uses to centre itself.</summary>
    bool TryGetTextureOffset(string texture, out int left, out int top);
}
