using Cerulion.Render.OpenGL.Shader;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World;

public class StaticCompositeShader : StaticShader
{
    public StaticCompositeShader() : base("OIT Static Composite")
    {

    }

    public override RenderProgram Recreate()
    {
        Dispose();
        return new StaticCompositeShader();
    }
}
