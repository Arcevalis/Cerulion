using Cerulion.Maps.Specials.ZDoom;
using Cerulion.World.Geometry.Lines;

namespace Cerulion.World.Special;

public static class LockSpecialUtil
{
    public static bool IsLockSpecial(Line line, out int key)
    {
        if (line.LockNumber != ZDoomKeyType.None)
        {
            key = (int)line.LockNumber;
            return true;
        }

        if (line.Special.LineSpecialType == ZDoomLineSpecialType.DoorLockedRaise)
        {
            key = line.Args.Arg3;
            return true;
        }

        if (line.Special.LineSpecialType == ZDoomLineSpecialType.DoorGeneric)
        {
            key = line.Args.Arg4;
            return key != 0;
        }

        key = -1;
        return false;
    }
}
