using Cerulion.Render.OpenGL.Renderers.Legacy.Hud;
using Cerulion.Render.OpenGL.Renderers.Legacy.World;
using Cerulion.Render.OpenGL.Shader;

namespace Cerulion.Render.OpenGL.Renderers.Legacy;

public sealed class RenderPrograms
{
    internal WorldRenderPrograms WorldRenderPrograms = new();
    internal RenderProgramHandle<LegacyHudShader> HudProgram = new(new LegacyHudShader());

    public void RecreateWorld()
    {
        WorldRenderPrograms.Recreate();
    }

    public void RecreateHud()
    {
        HudProgram.Recreate();
    }
}
