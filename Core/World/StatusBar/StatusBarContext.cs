using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.Resources.Definitions.StatusBar;
using Cerulion.Strings;
using Cerulion.World.Entities.Players;

namespace Cerulion.World.StatusBar;

public readonly record struct StatusBarContext(
    IWorld World,
    Player Player,
    MapInfoDef MapInfo,
    StatusBarLayoutDef? ActiveLayout,
    bool AutomapVisible, 
    bool Widescreen,
    bool IsCompact,
    int Fps,
    SpanString? Message,
    bool HasBackPack,
    bool HasTicks
);