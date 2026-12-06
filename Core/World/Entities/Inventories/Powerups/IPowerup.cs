using Cerulion.Graphics;
using Cerulion.Models;
using Cerulion.World.Entities.Definition;
using Cerulion.World.Entities.Players;

namespace Cerulion.World.Entities.Inventories.Powerups;

public interface IPowerup
{
    EntityDefinition EntityDefinition { get; }
    PowerupType PowerupType { get; }
    Color? DrawColor { get; }
    float DrawAlpha { get; }
    bool DrawPowerupEffect { get; }
    bool DrawEffectActive { get; }
    PowerupEffectType EffectType { get; }
    public int Ticks { get; }
    public int EffectTicks { get; }
    InventoryTickStatus Tick(Player player);
    void Reset();
    void Destroy();
    PowerupModel ToPowerupModel();
}
