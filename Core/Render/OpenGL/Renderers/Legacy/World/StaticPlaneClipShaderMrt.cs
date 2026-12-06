using Cerulion.Render.OpenGL.Renderers.Legacy.World.Shader;
using Cerulion.Render.OpenGL.Shader;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World;

public class StaticPlaneClipShaderMrt : StaticShader
{
    public StaticPlaneClipShaderMrt() : base("PlaneClipMRT")
    {

    }

    public override RenderProgram Recreate()
    {
        Dispose();
        return new StaticPlaneClipShaderMrt();
    }
}
