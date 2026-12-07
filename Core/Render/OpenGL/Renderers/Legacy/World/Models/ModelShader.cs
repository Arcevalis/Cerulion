using Cerulion.Render.OpenGL.Shader;
using GlmSharp;
using OpenTK.Graphics.OpenGL;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Models;

/// <summary>
/// Textured model shader. It is deliberately small: one diffuse texture, one
/// transform, a sector light level and an alpha. MD3 models are lit by a fixed
/// direction on top of that so a debug box still reads as a box.
/// </summary>
public sealed class ModelShader : RenderProgram
{
    private readonly int m_mvpLocation;
    private readonly int m_modelLocation;
    private readonly int m_lightLocation;
    private readonly int m_alphaLocation;
    private readonly int m_textureLocation;

    public ModelShader() : base("Model")
    {
        m_mvpLocation = Uniforms.GetLocation("mvp");
        m_modelLocation = Uniforms.GetLocation("model");
        m_lightLocation = Uniforms.GetLocation("lightLevel");
        m_alphaLocation = Uniforms.GetLocation("alpha");
        m_textureLocation = Uniforms.GetLocation("boundTexture");
    }

    public override RenderProgram Recreate()
    {
        Dispose();
        return new ModelShader();
    }

    protected override string VertexShader() => """
        #version 330

        layout(location = 0) in vec3 pos;
        layout(location = 1) in vec3 normal;
        layout(location = 2) in vec2 uv;

        uniform mat4 mvp;
        uniform mat4 model;

        out vec2 uvFrag;
        out vec3 normalFrag;

        void main()
        {
            uvFrag = uv;
            normalFrag = mat3(model) * normal;
            gl_Position = mvp * vec4(pos, 1.0);
        }
        """;

    protected override string FragmentShader() => """
        #version 330

        in vec2 uvFrag;
        in vec3 normalFrag;

        // A model surface names its texture by archive path, and the legacy
        // texture manager uploads every texture it creates as a one layer texture
        // array, so a model surface is sampled the same way a sprite is: layer 0 of
        // the bound array. A plain sampler2D would read whatever 2D texture
        // happened to be bound before.
        uniform sampler2DArray boundTexture;
        uniform float lightLevel;
        uniform float alpha;

        out vec4 fragColor;

        void main()
        {
            vec4 tex = texture(boundTexture, vec3(uvFrag, 0.0));
            if (tex.a * alpha < 0.01)
                discard;

            vec3 n = normalize(normalFrag);
            float shade = 0.45 + 0.55 * max(dot(n, normalize(vec3(0.4, 0.3, 0.85))), 0.0);
            float light = mix(0.35, 1.0, clamp(lightLevel, 0.0, 1.0));
            fragColor = vec4(tex.rgb * shade * light, tex.a * alpha);
        }
        """;

    public void Mvp(mat4 mvp) => ProgramUniforms.Set(mvp, m_mvpLocation);

    public void Model(mat4 model) => ProgramUniforms.Set(model, m_modelLocation);

    public void LightLevel(float lightLevel) => ProgramUniforms.Set(lightLevel, m_lightLocation);

    public void Alpha(float alpha) => ProgramUniforms.Set(alpha, m_alphaLocation);

    public void Texture(TextureUnit unit) => ProgramUniforms.Set(unit, m_textureLocation);
}
