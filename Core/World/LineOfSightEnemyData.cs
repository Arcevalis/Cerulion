using Cerulion.World.Entities;

namespace Cerulion.World;

internal struct LineOfSightEnemyData
{
    public Entity Entity;
    public bool AllAround;
    public Entity? SightEntity;
}
