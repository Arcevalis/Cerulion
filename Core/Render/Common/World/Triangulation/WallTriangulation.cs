using System;
using Cerulion.Geometry.Boxes;
using Cerulion.Geometry.Vectors;
using Cerulion.Render.Common.Textures;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Geometry.Walls;

namespace Cerulion.Render.Common.World.Triangulation;

public readonly record struct WallTriangulation(WallVertex TopLeft, WallVertex TopRight, WallVertex BottomLeft, WallVertex BottomRight)
{    
    private static WallTriangulation FromTwoSided(Wall wall)
    {
        switch (wall.Location)
        {
            case WallLocation.Upper:
                return FromTwoSidedUpper(wall);
            case WallLocation.Middle:
                return FromTwoSidedMiddle(wall);
            case WallLocation.Lower:
                return FromTwoSidedLower(wall);
            default:
                throw new Exception($"Unsupported wall location type when triangulating: {wall.Location}");
        }
    }
    
    private static WallTriangulation FromTwoSidedLower(Wall wall)
    {
        return default;
    }
    
    private static WallTriangulation FromTwoSidedUpper(Wall wall)
    {
        return default;
    }
    
    private static WallTriangulation FromTwoSidedMiddle(Wall wall)
    {
        return default;
    }
}
