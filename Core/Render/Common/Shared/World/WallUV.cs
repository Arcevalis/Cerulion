using Cerulion.Geometry.Vectors;

namespace Cerulion.Render.OpenGL.Shared.World;

public struct WallUV
{
    public Vec2F TopLeft;
    public Vec2F BottomRight;

    public WallUV(Vec2F topLeft, Vec2F bottomRight)
    {
        TopLeft = topLeft;
        BottomRight = bottomRight;
    }
}
