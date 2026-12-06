using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.Vanilla;
using Cerulion.Maps.Specials.ZDoom;

namespace Cerulion.Resources.Definitions.MapInfo;

public class BossAction
{
    public BossAction(string actorName, VanillaLineSpecialType action, int tag)
    {
        ActorName = actorName;
        Action = action;
        Tag = tag;
    }

    public BossAction(string actorName, ZDoomLineSpecialType action, SpecialArgs args)
    {
        ActorName = actorName;
        ZDoomAction = action;
        ZDoomSpecialArgs = args;
    }

    public BossAction(int editorNumber, VanillaLineSpecialType action, int tag)
    {
        ActorName = string.Empty;
        EditorNumber = editorNumber;
        Action = action;
        Tag = tag;
    }

    public int? EditorNumber { get; set; }
    public string ActorName { get; set; }
    public VanillaLineSpecialType? Action { get; set; }
    public ZDoomLineSpecialType? ZDoomAction { get; set; }
    public SpecialArgs ZDoomSpecialArgs { get; set; }
    public int Tag { get; set; }
}
