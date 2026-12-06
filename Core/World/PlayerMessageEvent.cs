using Cerulion.World.Entities.Players;

namespace Cerulion.World;

public readonly struct PlayerMessageEvent(Player player, DisplayMessageArgs args)
{
    public readonly Player Player = player;
    public readonly DisplayMessageArgs Args = args;
}
