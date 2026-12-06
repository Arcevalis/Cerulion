using Cerulion.World.Entities;
using Cerulion.World.Entities.Definition.States;

namespace Cerulion.World;

internal struct HealChaseData
{
    public Entity HealEntity;
    public EntityFrame HealState;
    public string HealSound;
    public bool Healed;
}
