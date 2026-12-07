using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Render.OpenGL.Buffer.Array.Vertex;
using Cerulion.Render.OpenGL.Renderers.Legacy.World.Entities;
using Cerulion.Render.OpenGL.Renderers.Legacy.World.Shader;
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

    /// <summary>
    /// Draws the queued models. The queue is kept until the next world traversal
    /// replaces it, so a frame that lands between two ticks still draws the models
    /// of the last tick instead of blinking them off.
    /// </summary>
    public void RenderOpaque(RenderInfo renderInfo)
    {
        if (m_opaque.Count == 0 && m_translucent.Count == 0)
            return;

        ModelShader shader = m_program.Program;
        shader.Bind();
        shader.Texture(TextureUnit.Texture0);

        // The world runs with reversed Z when clip control is available: the
        // projection writes near = 1, so a nearer fragment has a larger depth and
        // the test has to be Greater, exactly like the engine's own passes (and Less
        // when reversed Z is off). Testing with Less here kept the fragments of
        // models behind walls and dropped the ones in front of them.
        //
        // Everything this pass changes is restored afterwards. The passes that follow
        // (the transparent entity pass, the screen flashes and the HUD) set up none of
        // it themselves: the renderer enables depth, culling and blending once and
        // expects them to still be on. Leaving blending off drew an opaque black box
        // behind every transparent sprite, the first person weapon among them, and
        // leaving the blend function swapped made the hurt and pickup flashes blend as
        // if they were translucent instead of additive.
        ModelGlState state = ModelGlState.Capture();

        try
        {
            GL.Enable(EnableCap.DepthTest);
            GL.DepthMask(true);
            GL.DepthFunc(ShaderVars.ReversedZ ? DepthFunction.Greater : DepthFunction.Less);
            GL.Disable(EnableCap.Blend);
            // A model is closed geometry, so its back faces are always hidden. Culling
            // them is also what stops a camera that sits inside one (RadiusDebug puts a
            // box around every actor, the player included) from drawing the inside of
            // the box across the screen. MD3 triangles are wound clockwise as seen from
            // the outside, which is why clockwise is declared as the front face.
            GL.Enable(EnableCap.CullFace);
            GL.FrontFace(FrontFaceDirection.Cw);
            GL.CullFace(TriangleFace.Back);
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
        }
        finally
        {
            // Always, including when a draw throws: this state belongs to the passes
            // that come after (transparent entities, flashes, HUD), and none of them
            // set it up themselves.
            state.Restore();
            shader.Unbind();
        }
    }

    /// <summary>
    /// The fixed function state the model pass touches, saved so the pass can put
    /// the pipeline back as it found it. Everything here is global state that later
    /// passes assume they inherited from the renderer setup.
    /// </summary>
    private readonly struct ModelGlState
    {
        private readonly bool m_depthTest;
        private readonly bool m_depthMask;
        private readonly bool m_cull;
        private readonly DepthFunction m_depthFunc;
        private readonly FrontFaceDirection m_frontFace;
        private readonly TriangleFace m_cullMode;
        private readonly TextureUnit m_activeTexture;

        private ModelGlState(bool depthTest, bool depthMask, bool cull, DepthFunction depthFunc,
            FrontFaceDirection frontFace, TriangleFace cullMode, TextureUnit activeTexture)
        {
            m_depthTest = depthTest;
            m_depthMask = depthMask;
            m_cull = cull;
            m_depthFunc = depthFunc;
            m_frontFace = frontFace;
            m_cullMode = cullMode;
            m_activeTexture = activeTexture;
        }

        public static ModelGlState Capture()
        {
            return new ModelGlState(
                GL.IsEnabled(EnableCap.DepthTest),
                GL.GetBoolean(GetPName.DepthWritemask),
                GL.IsEnabled(EnableCap.CullFace),
                (DepthFunction)GL.GetInteger(GetPName.DepthFunc),
                (FrontFaceDirection)GL.GetInteger(GetPName.FrontFace),
                (TriangleFace)GL.GetInteger(GetPName.CullFaceMode),
                (TextureUnit)GL.GetInteger(GetPName.ActiveTexture));
        }

        public void Restore()
        {
            GL.DepthFunc(m_depthFunc);
            GL.DepthMask(m_depthMask);
            GL.FrontFace(m_frontFace);
            GL.CullFace(m_cullMode);
            GL.ActiveTexture(m_activeTexture);
            SetEnabled(EnableCap.DepthTest, m_depthTest);
            SetEnabled(EnableCap.CullFace, m_cull);
            // Blending goes back to the renderer's setup rather than to its captured
            // value: the opaque sprite pass that runs before this one switches it off,
            // and the screen flashes and the HUD leave their own blend function
            // behind, which would otherwise leak into the next frame's sprites.
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        }
    }

    private static void SetEnabled(EnableCap cap, bool enabled)
    {
        if (enabled)
            GL.Enable(cap);
        else
            GL.Disable(cap);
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

        // A script's Scale is two dimensional like the reference engine's: X is the
        // horizontal stretch and Y the vertical one, which Entity keeps on its Z
        // axis. Both model axes that lie in the floor plane take the horizontal
        // scale, the way a model treats the actor's 2D sprite scale.
        Vec3D scale = new(draw.Definition.Scale.X * entity.Scale.X, draw.Definition.Scale.Y * entity.Scale.X,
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

        // An MD3 surface names its texture by archive path ("models/.../x.png"), so
        // it is looked up by path rather than as a texture or sprite name.
        Image? image = m_archiveCollection.ImageRetriever.GetByFullPath(path, ResourceNamespace.Undefined);
        if (image == null)
        {
            NLog.LogManager.GetCurrentClassLogger()
                .Warn("Model texture '{0}' was not found; the null texture is used instead", path);
            return m_textureManager.NullTexture;
        }

        return m_textureManager.CreateTexture(image, path, ResourceNamespace.Undefined);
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

            // The upload goes through glBufferData on the buffer that is bound
            // right now, and the pipeline is what would bind this one. Uploading
            // unbound sent the data to whatever buffer was last bound and left this
            // one without storage, so the VAO pointed its attributes at a buffer
            // that never existed and the driver read vertices from address 0.
            buffer.Bind();
            buffer.Upload();
            buffer.Unbind();

            return new VertexPipeline<ModelVertex>(m_program, buffer, $"Model VAO {m_surface.Name} {frame}");
        }

        public void Dispose()
        {
            foreach (VertexPipeline<ModelVertex>? pipeline in m_frames)
                pipeline?.Dispose();
        }
    }
}
