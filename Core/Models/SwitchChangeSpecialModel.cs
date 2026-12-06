using Cerulion.World;
using Cerulion.World.Special;

namespace Cerulion.Models;

public struct SwitchChangeSpecialModel : ISpecialModel
{
    public int LineId { get; set; }
    public bool Repeat { get; set; }
    public int Tics { get; set; }
    public int Texture { get; set; }

    public readonly ISpecial? ToWorldSpecial(IWorld world)
    {
        if (!world.IsLineIdValid(LineId))
            return null;

        return world.DataCache.GetSwitchChangeSpecial(world, world.Lines[LineId], this);
    }
}
