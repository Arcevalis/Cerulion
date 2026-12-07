using System;
using Cerulion.Geometry;
using Cerulion.Geometry.Boxes;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Graphics.Geometry;
using Cerulion.Render.Common;
using Cerulion.Render.Common.Enums;
using Cerulion.Render.Common.Renderers;
using Cerulion.Render.Common.Textures;
using Cerulion.Resources;
using Cerulion.ZSharp.Runtime;

namespace Cerulion.Layer.Worlds;

/// <summary>
/// The <see cref="IZScreenTarget"/> a script draws into during a frame hook: a thin
/// adapter over the engine's <see cref="IHudRenderContext"/>, so a scripted status
/// bar and the engine's own HUD share one draw queue and one painter order.
/// </summary>
/// <remarks>
/// The context's coordinate space is the HUD's virtual dimension, which is the
/// framebuffer unless a virtual dimension was pushed. That is also what
/// <see cref="Width"/> and <see cref="Height"/> report, so a script's layout maths
/// and its draw calls always agree.
/// </remarks>
public sealed class HudScreenTarget : IZScreenTarget
{
    private readonly IHudRenderContext m_context;

    /// <summary>
    /// The offsets a script pushed, so a pop can subtract exactly what its push
    /// added. The context itself only keeps one accumulated offset, and a nested
    /// push has to unwind to the enclosing one.
    /// </summary>
    private readonly Vec2I[] m_offsets = new Vec2I[MaxStackDepth];

    private const int MaxStackDepth = 8;

    private int m_clipDepth;
    private int m_offsetDepth;
    private int m_virtualDepth;

    public HudScreenTarget(IHudRenderContext context)
    {
        m_context = context;
    }

    public IHudRenderContext Context => m_context;

    public int Width => m_context.Dimension.Width;
    public int Height => m_context.Dimension.Height;

    public void Image(string texture, int x, int y, int width, int height, int sourceX, int sourceY,
        int sourceWidth, int sourceHeight, int rgba, float alpha)
    {
        if (string.IsNullOrEmpty(texture) || width <= 0 || height <= 0)
            return;

        ImageBox2I? crop = null;
        if (sourceWidth > 0 && sourceHeight > 0 && TryGetTextureSize(texture, out int textureWidth, out int textureHeight))
        {
            // A source rectangle is clamped to the texture, because a mod may ask
            // for more than it has and the partial draw is the useful answer.
            int left = Math.Clamp(sourceX, 0, textureWidth);
            int top = Math.Clamp(sourceY, 0, textureHeight);
            int right = Math.Clamp(sourceX + sourceWidth, left, textureWidth);
            int bottom = Math.Clamp(sourceY + sourceHeight, top, textureHeight);

            if (right <= left || bottom <= top)
                return;

            crop = new ImageBox2I(left, top, right, bottom);
        }

        m_context.Image(texture, new HudBox((x, y), (x + width, y + height)),
            resourceNamespace: ResourceNamespace.Undefined, color: ColorOf(rgba), alpha: alpha, crop: crop);
    }

    public void Text(string text, string font, int x, int y, float scale, int rgba, float alpha)
    {
        if (string.IsNullOrEmpty(text))
            return;

        // The context sizes a font by its pixel height, so a script's scale becomes a
        // larger font size rather than a stretched glyph, which keeps the glyphs
        // sharp.
        int size = (int)MathF.Round(GetFontHeight(font) * (scale <= 0 ? 1.0f : scale));
        m_context.Text(text, font, size, (x, y), TextAlign.Left, color: ColorOf(rgba), alpha: alpha);
    }

    public Dimension MeasureText(string text, string font) =>
        string.IsNullOrEmpty(text) ? (0, 0) : m_context.MeasureText(text, font, GetFontHeight(font));

    public int GetFontHeight(string font) => m_context.GetFontMaxHeight(font, 8);

    /// <summary>
    /// Draws a line by filling one pixel rectangles along it. The HUD context has no
    /// line primitive, and a scripted HUD draws a few dozen short lines at most, so
    /// the rects are cheaper than adding one.
    /// </summary>
    public void Line(int x0, int y0, int x1, int y1, int rgba, float alpha)
    {
        Color color = ColorOf(rgba);
        int dx = Math.Abs(x1 - x0);
        int dy = -Math.Abs(y1 - y0);
        int stepX = x0 < x1 ? 1 : -1;
        int stepY = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        int x = x0;
        int y = y0;

        while (true)
        {
            m_context.FillBox(new HudBox((x, y), (x + 1, y + 1)), color, alpha: alpha);

            if (x == x1 && y == y1)
                return;

            int doubled = 2 * error;
            if (doubled >= dy)
            {
                error += dy;
                x += stepX;
            }

            if (doubled <= dx)
            {
                error += dx;
                y += stepY;
            }
        }
    }

    public void FillRect(int x, int y, int width, int height, int rgba, float alpha)
    {
        if (width <= 0 || height <= 0)
            return;

        m_context.FillBox(new HudBox((x, y), (x + width, y + height)), ColorOf(rgba), alpha: alpha);
    }

    public void SetClipRect(int x, int y, int width, int height)
    {
        m_context.ClipRect(x, y, width, height);
        m_clipDepth++;
    }

    public void ClearClipRect()
    {
        m_context.ClearClipRect();

        if (m_clipDepth > 0)
            m_clipDepth--;
    }

    public void PushOffset(int x, int y)
    {
        m_context.AddOffset(new Vec2I(x, y));

        if (m_offsetDepth < MaxStackDepth)
            m_offsets[m_offsetDepth] = new Vec2I(x, y);

        m_offsetDepth++;
    }

    public void PopOffset()
    {
        // A script that pops without a push must not move the HUD, so the depth is
        // tracked here rather than trusted to be balanced.
        if (m_offsetDepth == 0)
            return;

        m_offsetDepth--;

        if (m_offsetDepth < MaxStackDepth)
        {
            Vec2I pushed = m_offsets[m_offsetDepth];
            m_context.AddOffset(new Vec2I(-pushed.X, -pushed.Y));
            m_offsets[m_offsetDepth] = Vec2I.Zero;
        }
    }

    public void PushVirtualDimension(int width, int height, ResolutionScale scale, float aspectRatio)
    {
        if (width <= 0 || height <= 0)
            return;

        m_context.PushVirtualDimension(new Dimension(width, height), scale, aspectRatio);
        m_virtualDepth++;
    }

    public void PopVirtualDimension()
    {
        if (m_virtualDepth == 0)
            return;

        m_context.PopVirtualDimension();
        m_virtualDepth--;
    }

    public bool TryGetTextureSize(string texture, out int width, out int height)
    {
        width = 0;
        height = 0;

        if (string.IsNullOrEmpty(texture))
            return false;

        if (!m_context.Textures.TryGet(texture, out IRenderableTextureHandle? handle, ResourceNamespace.Undefined))
            return false;

        width = handle.Dimension.Width;
        height = handle.Dimension.Height;
        return true;
    }

    public bool TryGetTextureOffset(string texture, out int left, out int top)
    {
        left = 0;
        top = 0;

        if (string.IsNullOrEmpty(texture))
            return false;

        if (!m_context.Textures.TryGet(texture, out IRenderableTextureHandle? handle, ResourceNamespace.Undefined))
            return false;

        left = handle.Offset.X;
        top = handle.Offset.Y;
        return true;
    }

    /// <summary>Packs a script colour into the engine's colour type.</summary>
    private static Color ColorOf(int rgba) => new(unchecked((uint)rgba));
}
