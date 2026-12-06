using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Render.OpenGL.Buffer.Array.Vertex;
using Cerulion.Render.OpenGL.Shader;
using Cerulion.Render.OpenGL.Shared;
using Cerulion.Render.OpenGL.Texture.Legacy;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Definitions;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Sky.Sphere;

public class SkySphereComponent : ISkyComponent
{
    private readonly VertexPipeline<SkyGeometryVertex> m_pipeline;
    private readonly RenderProgramHandle<SkySphereGeometryShader> m_geometryProgram;
    private readonly SkySphereRenderer m_skySphereRenderer;
    private readonly SkyOptions m_options;
    private readonly Vec2F m_offset;

    public bool HasGeometry => !m_pipeline.Empty;
    public VertexBufferObject<SkyGeometryVertex> Vbo => m_pipeline.Vbo;

    public readonly string Name;

    public SkySphereComponent(ArchiveCollection archiveCollection, WorldRenderPrograms programs, LegacyGLTextureManager textureManager, int textureHandle,
        SkyOptions options, Vec2F offset)
    {
        Name = textureManager.GetTexture(textureHandle).Name;
        m_skySphereRenderer = new(archiveCollection, textureManager, programs, textureHandle);
        m_geometryProgram = programs.SkyGeometryProgram;
        m_pipeline = new(m_geometryProgram, new StreamVertexBuffer<SkyGeometryVertex>("Sky geometry"), "Sky geometry");
        m_options = options;
        m_offset = offset;
    }

    ~SkySphereComponent()
    {
        ReleaseUnmanagedResources();
    }

    public void Clear()
    {
        m_pipeline.Clear();
    }

    public void Add(SkyGeometryVertex[] vertices, int length)
    {
        m_pipeline.Vbo.AddMemoryCopy(vertices.AsSpan(0, length));
    }

    public void RenderWorldGeometry(RenderInfo renderInfo)
    {
        var program = m_geometryProgram.Program;
        program.Bind();

        program.Mvp(renderInfo.Uniforms.Mvp);
        program.TimeFrac(renderInfo.TickFraction);

        m_pipeline.Vbo.UploadIfNeeded();

        m_pipeline.Bind();
        m_pipeline.DrawArrays();
        m_pipeline.Unbind();

        program.Unbind();
    }

    public void RenderSky(RenderInfo renderInfo)
    {
        m_skySphereRenderer.Render(renderInfo, m_options, m_offset);
    }

    public void Dispose()
    {
        ReleaseUnmanagedResources();
        GC.SuppressFinalize(this);
    }

    private void ReleaseUnmanagedResources()
    {
        m_pipeline.Dispose();
        m_skySphereRenderer.Dispose();
    }

    public override string ToString() => Name;
}
