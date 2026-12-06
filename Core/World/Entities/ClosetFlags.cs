using System;

namespace Cerulion.World.Entities;

[Flags]
public enum ClosetFlags
{
    None,
    MonsterCloset = 1,
    ClosetLook = 2,
    ClosetChase = 4
}
