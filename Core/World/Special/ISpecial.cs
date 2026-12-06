using Cerulion.Models;
using Cerulion.World.Entities;

namespace Cerulion.World.Special;

public interface ISpecial
{
    SpecialTickStatus Tick();
    bool Use(Entity entity);
    void ResetInterpolation() { }
    void Destroy() { }
    SectorBaseSpecialType SectorBaseSpecialType => SectorBaseSpecialType.Default;
    // For integration testing
    bool OverrideEquals => false;
}
