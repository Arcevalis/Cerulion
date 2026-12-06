using Cerulion.Geometry;
using Cerulion.Geometry.Vectors;

namespace Cerulion.Maps.Bsp.Builder.GLBSP;

public struct GLVertex
{
    public const int Bytes = 8;

    public readonly Fixed X;
    public readonly Fixed Y;

    public GLVertex(Fixed x, Fixed y)
    {
        X = x;
        Y = y;
    }

    public Vec2D ToDouble() => new(X.ToDouble(), Y.ToDouble());
}
