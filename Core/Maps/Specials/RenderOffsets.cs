using Cerulion.Geometry.Vectors;

namespace Cerulion.Maps.Specials;

public struct RenderOffsets
{
    public int Gametick;
    public Vec2D Offset;
    public Vec2D LastOffset;
    public Vec2D Scale;
    public double Rotate;
}
