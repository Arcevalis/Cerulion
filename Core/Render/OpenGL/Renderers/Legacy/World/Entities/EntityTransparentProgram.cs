using Cerulion.Render.OpenGL.Shader;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Entities;

sealed class EntityTransparentProgram : EntityProgram
{
    public EntityTransparentProgram() : base("OIT Transparent")
    {

    }

    public override RenderProgram Recreate()
    {
        Dispose();
        return new EntityTransparentProgram();
    }
}
