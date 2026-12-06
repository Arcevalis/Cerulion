using System;

namespace Cerulion.Layer.Worlds
{
    [Flags]
    public enum RenderHudOptions
    {
        Weapon = 1,
        Crosshair = 2,
        Hud = 4,
        BackDrop = 8
    }
}
