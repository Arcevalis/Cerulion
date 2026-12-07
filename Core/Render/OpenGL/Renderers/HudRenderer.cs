using System;
using Cerulion.Geometry;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Graphics.Geometry;
using Cerulion.Render.OpenGL.Renderers.Legacy.World;
using Cerulion.Render.OpenGL.Texture.Fonts;
using Cerulion.Resources;
using Cerulion.Resources.Definitions.Zdoom;

namespace Cerulion.Render.OpenGL.Renderers;

public abstract class HudRenderer : IDisposable
{
    public abstract void Clear();
    public abstract void Dispose();
    public abstract void DrawImage(string textureName, ResourceNamespace ns, Vec2I topLeft, Color multiplyColor, float alpha, bool drawInvul, bool drawFuzz, bool drawColorMap, int colorMapIndex, BrightmapDefinition? brightmap = null, ImageBox2I? crop = null);
    public abstract void DrawImage(string textureName, ResourceNamespace ns, ImageBox2I drawArea, Color multiplyColor, float alpha, bool drawInvul, bool drawFuzz, bool drawColorMap, int colorMapIndex, BrightmapDefinition? brightmap = null, ImageBox2I? crop = null);
    public abstract void DrawShape(ImageBox2I area, Color color, float alpha);
    public abstract void DrawText(RenderableString text, ImageBox2I drawArea, float alpha, bool drawColorMap);

    /// <summary>
    /// Restricts everything queued from now on to <paramref name="clip"/>, in the
    /// same HUD space the draws use, or removes the restriction when null.
    /// </summary>
    /// <remarks>
    /// Clipping is done on the quads rather than with the GL scissor, because the
    /// HUD draws in a virtual coordinate space that is projected onto the viewport:
    /// a scissor would have to reproduce that projection, while a quad already
    /// carries the source texture coordinates a clamp needs to stay aligned.
    /// </remarks>
    public abstract void SetClip(ImageBox2I? clip);
    public abstract void Render(Rectangle viewport, Dimension mainDimension, Dimension virtualDimension, ShaderUniforms uniforms);
}
