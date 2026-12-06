using Cerulion.Maps.Components;
using Cerulion.World.Special.Specials;

namespace Cerulion.Maps.Doom.Components;

public class DoomSector : ISector
{
    public int Id { get; }
    public short FloorZ { get; }
    public short CeilingZ { get; }
    public string FloorTexture { get; }
    public string CeilingTexture { get; }
    public short LightLevel { get; }
    public ushort Tag { get; }
    public readonly int SectorType;

    internal DoomSector(int id, short floorZ, short ceilingZ, string floorTexture, string ceilingTexture,
        short lightLevel, int sectorType, ushort tag)
    {
        Id = id;
        FloorZ = floorZ;
        CeilingZ = ceilingZ;
        FloorTexture = floorTexture;
        CeilingTexture = ceilingTexture;
        LightLevel = lightLevel;
        Tag = tag;
        SectorType = sectorType;
    }
}
