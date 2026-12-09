using Cerulion.Util;
using Cerulion.World;
using Cerulion.ZSharp.Runtime.Map;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The engine globals a script reads without declaring them: the console
/// player, the clock, the standard fonts and the few engine flags HudLab needs.
/// </summary>
/// <remarks>
/// Every member resolves through <see cref="WorldStatic"/>, so a global always
/// belongs to the world the script is running in. This engine is single player:
/// <c>consoleplayer</c> is 0 and <c>multiplayer</c>/<c>netgame</c> are false,
/// which is what the reference reports for a single player game.
/// </remarks>
public static class ZGlobals
{
    /// <summary>The local player's index. Always 0: this engine has one player.</summary>
    public const int ConsolePlayer = 0;

    /// <summary>Tics since the engine started, which is ZScript's <c>gametic</c>.</summary>
    public static int Gametic => WorldStatic.World.Gametick;

    /// <summary>Tics the level has been running, which is ZScript's <c>leveltime</c>.</summary>
    public static int LevelTime => WorldStatic.World.LevelTime;

    /// <summary>
    /// ZScript's <c>Level</c> global. It is one stateless object: every member resolves
    /// through <see cref="WorldStatic"/>, so it always describes the world the script is
    /// running in and never keeps a disposed map alive.
    /// </summary>
    public static ZLevelLocals Level { get; } = new();

    /// <summary>True when more than one player is in the game. Always false here.</summary>
    public static bool Multiplayer => false;

    /// <summary>True when the game is networked. Always false here.</summary>
    public static bool Netgame => false;

    /// <summary>
    /// The view is active whenever the world is drawing its own view, which is the
    /// only state this engine renders a HUD in.
    /// </summary>
    public static bool ViewActive => true;

    /// <summary>True while the automap is being shown instead of the 3D view.</summary>
    public static bool AutomapActive => WorldStatic.World.ScriptAutomapActive;

    /// <summary>
    /// ZScript's <c>smallfont</c> and <c>SmallFont</c>. It is the font messages and
    /// a status bar's small text use.
    /// </summary>
    public const string SmallFont = Constants.Fonts.Small;

    /// <summary>ZScript's <c>bigfont</c> and <c>BigFont</c>.</summary>
    public const string BigFont = Constants.Fonts.LargeHud;

    /// <summary>ZScript's <c>ConFont</c>, the console font.</summary>
    public const string ConsoleFont = Constants.Fonts.Console;

    /// <summary>
    /// How many real pixels one unit of the 320 wide HUD grid covers, at least 1.
    /// It is 1 when nothing is being drawn, which is what the reference reports.
    /// </summary>
    public static int CleanXFac => ZScreen.CleanXFac;

    /// <summary>How many real pixels one unit of the 200 high HUD grid covers.</summary>
    public static int CleanYFac => ZScreen.CleanYFac;

    /// <summary>The real width of the 320 pixel HUD grid.</summary>
    public static int CleanWidth => ZScreen.CleanWidth;

    /// <summary>The real height of the 200 pixel HUD grid.</summary>
    public static int CleanHeight => ZScreen.CleanHeight;
}
