using Cerulion.Graphics;
using Cerulion.World.Geometry.Sectors;

namespace Cerulion.World;

public record struct SectorFogEvent(Sector Sector, Color PreviousColor);
