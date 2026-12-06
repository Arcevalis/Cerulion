using Cerulion.Geometry.Vectors;
using Cerulion.Maps.Components;

namespace Cerulion.Maps.Udmf.Components;

public class UdmfVertex : IVertex
{
    public UdmfVertex(int id, Vec2D position)
    {
        Id = id;
        Position = position;
    }

    public int Id { get; set; }

    public Vec2D Position { get; set; }
}
