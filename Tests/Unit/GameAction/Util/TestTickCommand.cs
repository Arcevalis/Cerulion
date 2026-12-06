using Cerulion.World.Entities.Players;

namespace Cerulion.Tests.Unit.GameAction.Util;

internal sealed class TestTickCommand : TickCommand
{
    public override void TickHandled()
    {
        // The WorldLayer handles clearing the tick command. Just clear it on tick handled for unit tests.
        base.TickHandled();
        Clear();
    }
}
