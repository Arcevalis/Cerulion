using Cerulion.World.Entities;

namespace Cerulion.World;

internal struct NewTracerTargetData
{
    public Entity Entity;
    public Entity Owner;
    public Entity? TargetEntity;
    public double FieldOfViewRadians;
}
