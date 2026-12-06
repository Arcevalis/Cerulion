using Cerulion.World;
using Cerulion.World.Special;
using Cerulion.World.Special.Specials;

namespace Cerulion.Models;

public struct LightPulsateSpecialModel : ISpecialModel
{
    public int SectorId { get; set; }
    public short Max { get; set; }
    public short Min { get; set; }
    public int Inc { get; set; }

    public readonly ISpecial? ToWorldSpecial(IWorld world)
    {
        if (!world.IsSectorIdValid(SectorId))
            return null;

        return new LightPulsateSpecial(world, world.Sectors[SectorId], this);
    }
}
