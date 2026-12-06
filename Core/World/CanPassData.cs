using Cerulion.World.Entities;

namespace Cerulion.World;

internal struct CanPassData
{
    public Entity Entity;
    public Entity? HighestFloorEntity;
    public Entity? LowestCeilingEntity;
    public double EntityTopZ;
    public double HighestFloorZ;
    public double LowestCeilZ;
    public bool ClampToLinkedSectors;
    public bool ClippedWithEntity;
}
