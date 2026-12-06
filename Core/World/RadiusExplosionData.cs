using Cerulion.World.Entities;
using Cerulion.World.Physics;

namespace Cerulion.World;

internal struct RadiusExplosionData
{
    public Entity DamageSource;
    public Entity? AttackSource;
    public int Radius;
    public int MaxDamage;
    public Thrust Thrust;
}
