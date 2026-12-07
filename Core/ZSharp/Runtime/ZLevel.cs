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

    /// <summary>
    /// Tics elapsed since the level was loaded. ZScript exposes the game clock in
    /// tics, so a mod can assign it to an <c>int</c>; divide by 35 for seconds.
    /// </summary>
    public static int TotalTime => WorldStatic.World.GlobalData.TotalTime;

    /// <summary>Tics the level has been running with a live player.</summary>
    public static int Time => WorldStatic.World.LevelTime;

    public static string MapName => WorldStatic.World.MapName;
}
