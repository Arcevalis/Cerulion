using Cerulion.Graphics;
using Cerulion.World.Entities.Players;

namespace Cerulion.World;

public record struct DisplayMessageArgs(string Message, Player? Player, Player? Other, bool IsCentered = false,
    bool ForAllPlayers = false, Color? Color = null);
