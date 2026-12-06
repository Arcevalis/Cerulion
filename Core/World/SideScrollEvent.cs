using Cerulion.World.Geometry.Sides;
using Cerulion.World.Static;

namespace Cerulion.World;

public readonly struct SideScrollEvent
{
    public readonly Side Side;
    public readonly SideTexture Textures;

    public SideScrollEvent(Side side, SideTexture textures)
    {
        Side = side;
        Textures = textures;
    }
}
