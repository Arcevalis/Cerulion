using Cerulion.World.Geometry.Sectors;

namespace Cerulion.World;

public readonly struct SectorMoveEvent
{
    public readonly Sector Sector;
    public readonly SectorPlane Plane;

    public SectorMoveEvent(Sector sector, SectorPlane plane)
    {
        Sector = sector;
        Plane = plane;
    }
}
