using Cerulion.World.Entities;

namespace Cerulion.World.Special;

public interface IMonsterCounterSpecial
{
    SpecialTickStatus Tick(Entity? ignoreEntity);
    int EntityDefinitionId { get; }
}
