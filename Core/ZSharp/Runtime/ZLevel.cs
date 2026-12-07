using Cerulion.Util;
using Cerulion.World;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The read-only <c>Level</c> values a script can see. Only the few RadiusDebug
/// needs are exposed here; level geometry and mutation are out of scope until a
/// later milestone.
/// </summary>
public static class ZLevel
{
    /// <summary>
    /// Doom's 4:3 pixel aspect ratio, which ZScript calls
    /// <c>Level.pixelstretch</c>.
    /// </summary>
    public const double PixelStretch = 1.2;

    /// <summary>Seconds elapsed since the level was loaded.</summary>
    public static double TotalTime => WorldStatic.World.GlobalData.TotalTime / Constants.TicksPerSecond;

    /// <summary>Seconds the level has been running with a live player.</summary>
    public static double Time => WorldStatic.World.LevelTime / Constants.TicksPerSecond;

    public static string MapName => WorldStatic.World.MapName;
}
