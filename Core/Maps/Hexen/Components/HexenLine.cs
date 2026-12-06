using Cerulion.Geometry.Vectors;
using Cerulion.Maps.Components;
using Cerulion.Maps.Doom.Components;
using Cerulion.Maps.Shared;
using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;

namespace Cerulion.Maps.Hexen.Components;

public class HexenLine : ILine
{
    public int Id { get; }
    public DoomVertex Start;
    public DoomVertex End;
    public DoomSide Front;
    public DoomSide? Back;
    public MapLineFlags Flags { get; }
    public ZDoomLineSpecialType LineType;
    public SpecialArgs Args;

    public Vec2D StartPosition => Start.Position;
    public Vec2D EndPosition => End.Position;
    public bool OneSided => Back == null;
    public int Special => (int)LineType;
    public int SectorTag => 0;

    internal HexenLine(int id, DoomVertex start, DoomVertex end, DoomSide front, DoomSide? back,
        MapLineFlags flags, ZDoomLineSpecialType lineType, SpecialArgs args)
    {
        Id = id;
        Start = start;
        End = end;
        Front = front;
        Back = back;
        Flags = flags;
        LineType = lineType;
        Args = args;
    }

    public ISide GetFront() => Front;
    public ISide? GetBack() => Back;
}
