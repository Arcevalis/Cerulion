using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Render.OpenGL.Buffer.Array.Vertex;
using Cerulion.Render.OpenGL.Renderers.Legacy.World.Entities;
using Cerulion.Render.OpenGL.Shader;
using Cerulion.Render.OpenGL.Shared;
using Cerulion.Render.OpenGL.Texture.Legacy;
using Cerulion.Render.OpenGL.Vertex;
using Cerulion.Resources;
using Cerulion.Resources.Archives.Collection;
using Cerulion.Resources.Definitions.Decorate.Properties.Enums;
using Cerulion.Resources.Definitions.ModelDef;
using Cerulion.Resources.Models;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition.States;
using Cerulion.World.Geometry.Sectors;
using GlmSharp;
using OpenTK.Graphics.OpenGL;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Models;

/// <summary>One vertex of a model draw.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ModelVertex
{
    [VertexAttribute] public Vec3F Pos;

    [VertexAttribute] public Vec3F Normal;

    [VertexAttribute] public Vec2F Uv;
}

/// <summary>
/// Draws MODELDEF models for actors. The queue is filled while visible entities
/// are traversed and flushed inside the entity pass, so the depth buffer and the
/// framebuffer are the ones the sprites use.
/// </summary>
public sealed class ModelRenderer : IDisposable
{
    private readonly ArchiveCollection m_archiveCollection;
    private readonly LegacyGLTextureManager m_textureManager;
    private readonly RenderProgramHandle<ModelShader> m_program;
    private readonly Dictionary<string, ModelAsset?> m_modelCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ModelDraw> m_opaque = [];
    private readonly List<ModelDraw> m_translucent = [];
    private bool m_disposed;

    public ModelRenderer(ArchiveCollection archiveCollection, LegacyGLTextureManager textureManager,
        WorldRenderPrograms programs)
    {
        m_archiveCollection = archiveCollection;
        m_textureManager = textureManager;
        m_program = programs.ModelProgram;
    }

    ~ModelRenderer()
    {
        Dispose(false);
    }

    /// <summary>
    /// Queues a model when the actor's current frame maps to one. Returns false
    /// when the sprite should be drawn instead.
    /// </summary>
    public bool Add(Entity entity)
    {
        ModelDefinition? definition = entity.Definition.Model;
        if (definition == null)
            return false;

        EntityFrame frame = entity.FrameState.Frame;
        if (!definition.TryGetFrame(frame.Sprite, frame.Frame, out ModelFrameMapping mapping))
            return false;

        RenderStyle style = entity.RenderStyle;
        bool translucent = style is RenderStyle.Translucent or RenderStyle.Add or RenderStyle.ColorAdd
            or RenderStyle.Fuzzy;
        float alpha = translucent ? Math.Clamp(entity.Alpha, 0f, 1f) : 1f;

        ModelDraw draw = new(entity, definition, mapping, alpha);
        if (translucent)
            m_translucent.Add(draw);
        else
            m_opaque.Add(draw);

        return true;
    }

    /// <summary>Draws everything queued since the last flush.</summary>
    public void RenderOpaque(RenderInfo renderInfo)
    {
        if (m_opaque.Count == 0 && m_translucent.Count == 0)
            return;

        ModelShader shader = m_program.Program;
        shader.Bind();
        shader.Texture(TextureUnit.Texture0);

        GL.Enable(EnableCap.DepthTest);
        GL.DepthMask(true);
        GL.DepthFunc(DepthFunction.Lequal);
        GL.Disable(EnableCap.Blend);
        GL.Disable(EnableCap.CullFace);
        GL.ActiveTexture(TextureUnit.Texture0);

        mat4 baseMvp = renderInfo.Uniforms.Mvp;
        float tickFraction = renderInfo.TickFraction;

        foreach (ModelDraw draw in m_opaque)
            Draw(draw, baseMvp, tickFraction);

        if (m_translucent.Count > 0)
        {
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
            GL.DepthMask(false);

            foreach (ModelDraw draw in m_translucent)
                Draw(draw, baseMvp, tickFraction);
        }

        GL.DepthMask(true);
        GL.Disable(EnableCap.Blend);
        GL.DepthFunc(DepthFunction.Less);

        shader.Unbind();
        m_opaque.Clear();
        m_translucent.Clear();
    }

    public void Clear()
    {
        m_opaque.Clear();
        m_translucent.Clear();
    }

    private void Draw(ModelDraw draw, mat4 baseMvp, float tickFraction)
    {
        ModelAsset? asset = GetAsset(draw.Definition, draw.Mapping.ModelIndex);
        if (asset == null)
            return;

        Entity entity = draw.Entity;
        Vec3D position = entity.PrevPosition + ((entity.Position - entity.PrevPosition) * tickFraction);
        Vec3D scale = new(draw.Definition.Scale.X * entity.Scale.X, draw.Definition.Scale.Y * entity.Scale.Y,
            draw.Definition.Scale.Z * entity.Scale.Z);

        mat4 model = CreateTransform(position, entity.AngleRadians, scale, draw.Definition.AngleOffset,
            draw.Definition.ZOffset);

        ModelShader shader = m_program.Program;
        shader.Mvp(baseMvp * model);
        shader.Model(model);
        shader.LightLevel(GetLightLevel(entity));
        shader.Alpha(draw.Alpha);

        for (int i = 0; i < asset.Surfaces.Length; i++)
        {
            ModelSurfaceAsset surface = asset.Surfaces[i];
            VertexPipeline<ModelVertex>? pipeline = surface.GetPipeline(draw.Mapping.ModelFrame);
            if (pipeline == null)
                continue;

            surface.Texture.Bind();
            pipeline.Bind(true);
            pipeline.DrawArrays(PrimitiveType.Triangles);
            pipeline.Unbind();
            surface.Texture.Unbind();
        }
    }

    private static float GetLightLevel(Entity entity)
    {
        Sector sector = entity.LightSector3D ?? entity.Sector;
        return Math.Clamp(sector.LightLevel / 255f, 0f, 1f);
    }

    /// <summary>
    /// The model matrix: the model is rotated to the actor angle plus the MODELDEF
    /// angle offset, lifted by the MODELDEF ZOffset, scaled by the MODELDEF scale
    /// times the actor's own scale, then moved into the world. ZOffset is applied
    /// before the scale because model offsets do not depend on model scaling.
    /// </summary>
    public static mat4 CreateTransform(Vec3D position, double angleRadians, Vec3D scale,
        double angleOffsetDegrees, double zOffset)
    {
        double angle = angleRadians + (angleOffsetDegrees * Math.PI / 180.0);
        return mat4.Translate((float)position.X, (float)position.Y, (float)position.Z)
               * mat4.RotateZ((float)angle)
               * mat4.Translate(0, 0, (float)zOffset)
               * mat4.Scale((float)scale.X, (float)scale.Y, (float)scale.Z);
    }

    private ModelAsset? GetAsset(ModelDefinition definition, int modelIndex)
    {
        ModelFile? file = definition.GetModel(modelIndex);
        if (file == null)
            return null;

        string path = definition.GetModelPath(file);
        if (m_modelCache.TryGetValue(path, out ModelAsset? cached))
            return cached;

        ModelAsset? asset = LoadAsset(path);
        m_modelCache[path] = asset;
        return asset;
    }

    private ModelAsset? LoadAsset(string path)
    {
        byte[]? data = m_archiveCollection.FindEntryByPath(path)?.ReadData();
        if (data == null)
        {
            NLog.LogManager.GetCurrentClassLogger().Warn("Model '{0}' was not found in the loaded archives", path);
            return null;
        }

        Md3Model? model = Md3Model.Load(path, data);
        if (model == null)
            return null;

        ModelSurfaceAsset[] surfaces = new ModelSurfaceAsset[model.Surfaces.Count];
        for (int i = 0; i < surfaces.Length; i++)
        {
            Md3Surface surface = model.Surfaces[i];
            surfaces[i] = new ModelSurfaceAsset(surface, LoadTexture(surface.TexturePath), m_program);
        }

        return new ModelAsset(model, surfaces);
    }

    private GLLegacyTexture LoadTexture(string path)
    {
        if (string.IsNullOrEmpty(path))
            return m_textureManager.NullTexture;

        Image? image = m_archiveCollection.ImageRetriever.Get(path, ResourceNamespace.Global);
        if (image == null)
        {
            NLog.LogManager.GetCurrentClassLogger()
                .Warn("Model texture '{0}' was not found; the null texture is used instead", path);
            return m_textureManager.NullTexture;
        }

        return m_textureManager.CreateTexture(image, path, ResourceNamespace.Global);
    }

    private void Dispose(bool disposing)
    {
        if (m_disposed)
            return;

        foreach (ModelAsset? asset in m_modelCache.Values)
            asset?.Dispose();

        m_modelCache.Clear();
        m_disposed = true;
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    private readonly struct ModelDraw
    {
        public readonly Entity Entity;
        public readonly ModelDefinition Definition;
        public readonly ModelFrameMapping Mapping;
        public readonly float Alpha;

        public ModelDraw(Entity entity, ModelDefinition definition, ModelFrameMapping mapping, float alpha)
        {
            Entity = entity;
            Definition = definition;
            Mapping = mapping;
            Alpha = alpha;
        }
    }

    private sealed class ModelAsset : IDisposable
    {
        public readonly Md3Model Model;
        public readonly ModelSurfaceAsset[] Surfaces;

        public ModelAsset(Md3Model model, ModelSurfaceAsset[] surfaces)
        {
            Model = model;
            Surfaces = surfaces;
        }

        public void Dispose()
        {
            foreach (ModelSurfaceAsset surface in Surfaces)
                surface.Dispose();
        }
    }

    /// <summary>
    /// One surface's frame buffers. A buffer is built on first use, so a model
    /// with many animation frames only pays for the frames it plays.
    /// </summary>
    private sealed class ModelSurfaceAsset : IDisposable
    {
        private readonly Md3Surface m_surface;
        private readonly RenderProgramHandle<ModelShader> m_program;
        private readonly VertexPipeline<ModelVertex>?[] m_frames;

        public readonly GLLegacyTexture Texture;

        public ModelSurfaceAsset(Md3Surface surface, GLLegacyTexture texture,
            RenderProgramHandle<ModelShader> program)
        {
            m_surface = surface;
            m_program = program;
            Texture = texture;
            m_frames = new VertexPipeline<ModelVertex>?[surface.FrameCount];
        }

        public VertexPipeline<ModelVertex>? GetPipeline(int frame)
        {
            if (m_frames.Length == 0)
                return null;

            if (frame < 0)
                frame = 0;
            if (frame >= m_frames.Length)
                frame = m_frames.Length - 1;

            return m_frames[frame] ??= Build(frame);
        }

        private VertexPipeline<ModelVertex> Build(int frame)
        {
            int count = m_surface.Indices.Length;
            StaticVertexBuffer<ModelVertex> buffer =
                new($"Model VBO {m_surface.Name} {frame}", Math.Max(count, 1));

            for (int i = 0; i < count; i++)
            {
                Md3Vertex vertex = m_surface.GetVertex(frame, m_surface.Indices[i]);
                buffer.Data.Add(new ModelVertex
                {
                    Pos = vertex.Position.Float,
                    Normal = vertex.Normal.Float,
                    Uv = vertex.Uv.Float
                });
            }

            buffer.Upload();
            return new VertexPipeline<ModelVertex>(m_program, buffer, $"Model VAO {m_surface.Name} {frame}");
        }

        public void Dispose()
        {
            foreach (VertexPipeline<ModelVertex>? pipeline in m_frames)
                pipeline?.Dispose();
        }
    }
}
