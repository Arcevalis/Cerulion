using Cerulion.Geometry;
using Cerulion.Geometry.Vectors;
using Cerulion.Maps.Components;
using Cerulion.Maps.Shared;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Maps.Specials;

namespace Cerulion.Maps.Doom.Components;

public class DoomThing : IThing
{
    public int Id { get; }
    public int ThingId { get; }
    public Vec3D Position { get; }
    public ushort Angle { get; }
    public ushort EditorNumber { get; }
    public ThingFlags Flags { get; }
    public ZDoomLineSpecialType Special { get; set; }
    public ref SpecialArgs Args => ref _args;

    private SpecialArgs _args;
    public float? Alpha => null;
    public float Gravity => 1f;
    public int? Health => null;

    internal DoomThing(int id, Vec2Fixed position, ushort angle, ushort editorNumber, ThingFlags flags)
    {
        Id = id;
        Position = new Vec3D(position.X.ToDouble(), position.Y.ToDouble(), double.MinValue);
        Angle = angle;
        EditorNumber = editorNumber;
        Flags = flags;
    }
}
