using System;

namespace Cerulion.Maps.Specials;

[Flags]
public enum SectorEffect
{
    None = 0,
    WindOrPush = 1,
    Friction = 2,
    Secret = 4,
    FoundSecret = 8
}
