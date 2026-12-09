using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.World.Geometry.Lines;

namespace Cerulion.Models;

public struct LineModel
{
    public int Id;
    public int DataChanges;
    public SideModel? Front;
    public SideModel? Back;
    public SpecialArgs? Args;
    public LineBlockFlags? BlockFlags;
    public float? Alpha;
    public bool BlockSound;
    public ZDoomLineSpecialType Special;
    public int? Health;
}
