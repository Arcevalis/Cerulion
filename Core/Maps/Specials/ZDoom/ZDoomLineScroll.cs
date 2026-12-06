using System;

namespace Cerulion.Maps.Specials.ZDoom;

[Flags]
public enum ZDoomLineScroll
{
    All,
    UpperTexture = 1,
    MiddleTexture = 2,
    LowerTexture = 4,
    BothSides = 8
}
