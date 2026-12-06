using Cerulion.Render.OpenGL.Renderers.Legacy.World.Data;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Geometry.Walls;

namespace Cerulion.Render.OpenGL.Renderers.Legacy.World.Geometry;

public struct RenderWallSliceArgs
{
    public Side Side;
    public Side OtherSide;
    public bool IsFrontSide;
    public bool RenderSkySide;
    public bool AllowAlpha;
    public RenderDataStyle Style;
    public WallLocation WallLocation;
    public Sector WallSector;
    public Sector LightSector;
    public Sector FacingSector;
    public Sector OtherSector;
    public Side? OffsetSide;
    public double StartOffsetY;
    public int Count;
}