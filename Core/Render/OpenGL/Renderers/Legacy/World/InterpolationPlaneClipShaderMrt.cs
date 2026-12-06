using Cerulion.Render.OpenGL.Shader;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World;

public class InterpolationPlaneClipShaderMrt : InterpolationShader
{
    public InterpolationPlaneClipShaderMrt() : base("PlaneClip MRT")
    {

    }

    public override RenderProgram Recreate()
    {
        Dispose();
        return new InterpolationPlaneClipShaderMrt();
    }
}
