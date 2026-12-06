using Cerulion.Resources.Definitions.Decorate.States;
using Cerulion.World.Entities.Definition.States;

namespace Cerulion.World.Entities.Definition.Composer;

public class UnresolvedGotoFrame
{
    public readonly EntityFrame EntityFrame;
    public readonly ActorFrame ActorFrame;

    public UnresolvedGotoFrame(EntityFrame entityFrame, ActorFrame actorFrame)
    {
        EntityFrame = entityFrame;
        ActorFrame = actorFrame;
    }
}
