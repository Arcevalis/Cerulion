using Cerulion.Render.OpenGL.Shader;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Entities;

internal sealed class EntityCompositeProgram : EntityProgram
{
    public EntityCompositeProgram() : base("OIT Composite")
    {

    }

    public override RenderProgram Recreate()
    {
        Dispose();
        return new EntityCompositeProgram();
    }
}
