using System;
using Cerulion.ZSharp.Runtime;
using Cerulion.World.Entities.Players;

namespace Cerulion.World;

/// <summary>
/// The world's scripted HUD: the status bar a mod owns and, from M3 on, the frame
/// hooks that draw over and under the 3D view.
/// </summary>
/// <remarks>
/// Everything here runs on the simulation thread: the ticks are charged to the
/// script event timer, and a frame's drawing happens inside a captured
/// <see cref="IZScreenTarget"/> so a script's <c>Screen</c> calls have somewhere to
/// write. The drawing entry point is layer independent on purpose, so a test can
/// drive it with a recording target.
/// </remarks>
public abstract partial class WorldBase
{
    private ZStatusBar? m_scriptStatusBar;

    /// <summary>The scripted status bar of this world, or null when the mod declares none.</summary>
    public ZStatusBar? ScriptStatusBar => m_scriptStatusBar;

    /// <summary>True when a script class owns the status bar.</summary>
    public bool HasScriptStatusBar => m_scriptStatusBar != null;

    /// <summary>
    /// True when the scripted bar draws itself, in which case the engine's own bar is
    /// not drawn for it.
    /// </summary>
    public bool ScriptStatusBarReplacesNative =>
        m_scriptStatusBar is { HasCustomDraw: true, IsFaulted: false };

    /// <summary>
    /// Creates the scripted status bar, once the world is populated so it can see the
    /// player. A mod with several bar classes gets the most derived one; a mod with
    /// none gets nothing and the engine's own bar is unaffected.
    /// </summary>
    internal void RegisterScriptStatusBar()
    {
        m_scriptStatusBar = ArchiveCollection.Definitions.ZScript.Runtime.CreateStatusBar();

        if (m_scriptStatusBar == null)
            return;

        // Field and static initializers are part of OnInitialize, so this has to run
        // before any hook: without it a bar's `int top = 100;` would read 0 and a
        // `Font f = "SmallFont";` would stay null.
        m_scriptStatusBar.Initialize();
        m_scriptStatusBar.Init();

        AttachScriptStatusBarToPlayer();
    }

    /// <summary>
    /// Points the bar at the world's first player. Called when the bar is created and
    /// again after a respawn, because a respawn replaces the player object rather than
    /// reviving it, and the bar holds the object it drew the previous frame.
    /// </summary>
    private void AttachScriptStatusBarToPlayer()
    {
        if (m_scriptStatusBar == null)
            return;

        Player? player = EntityManager.Players.Count > 0 ? EntityManager.Players[0] : null;
        m_scriptStatusBar.AttachToPlayer(new ZPlayerInfo(player));
    }

    /// <summary>
    /// Re-attaches the bar to the current player after a respawn. A bar that keeps a
    /// stale player would draw the dead one for the rest of the map.
    /// </summary>
    internal void NotifyScriptStatusBarPlayerRespawned() => AttachScriptStatusBarToPlayer();

    /// <summary>Runs the bar's per tic hook, charged to the same timer as the event handlers.</summary>
    internal void TickScriptStatusBar()
    {
        if (m_scriptStatusBar == null)
            return;

        Cerulion.Util.Profiling.ProfilerStopwatch scriptTime = Profiler.World.TickScriptEvent;
        scriptTime.Start();

        try
        {
            m_scriptStatusBar.Tick();
        }
        finally
        {
            scriptTime.Stop();
        }
    }

    /// <summary>Tells the bar the HUD's size changed, so it can lay itself out again.</summary>
    internal void NotifyScriptStatusBarScreenSizeChanged() => m_scriptStatusBar?.ScreenSizeChanged();

    /// <summary>
    /// True when the bar draws its own crosshair, which then replaces the engine's.
    /// </summary>
    public bool ScriptStatusBarHasCustomCrosshair =>
        m_scriptStatusBar is { HasCustomCrosshair: true, IsFaulted: false };

    /// <summary>
    /// How far above the bottom of the screen the scripted bar's own area starts, in
    /// HUD pixels. The engine raises the weapon by half of it, the same way it does
    /// for its own bar.
    /// </summary>
    /// <param name="target">Where a draw would go, so the hook can measure the surface.</param>
    /// <param name="frame">The camera state of the frame being drawn.</param>
    /// <param name="height">The HUD's height this frame.</param>
    public int ScriptStatusBarWeaponOffset(IZScreenTarget target, in ZRenderFrame frame, int height)
    {
        if (m_scriptStatusBar is not { HasCustomDraw: true, IsFaulted: false } bar)
            return 0;

        // The hook is asked inside a captured frame like any other: a bar answers it
        // with Screen.GetHeight(), which has to report the surface it is drawing on.
        ZScreen.Begin(target, in frame);

        int top;
        try
        {
            top = bar.GetTopOfStatusBar();
        }
        finally
        {
            ZScreen.End();
        }

        // The hook reports the bar's top edge in screen coordinates from the top, so
        // the bar occupies `height - top` and the weapon sits above half of that.
        if (top <= 0 || top > height)
            return 0;

        return (height - top) / 2;
    }

    /// <summary>
    /// Runs the bar's <c>DrawCrosshair</c> hook instead of the engine's crosshair.
    /// </summary>
    public void DrawScriptCrosshair(IZScreenTarget target, in ZRenderFrame frame, double ticFrac)
    {
        if (!ScriptStatusBarHasCustomCrosshair)
            return;

        ZScreen.Begin(target, in frame);

        try
        {
            m_scriptStatusBar!.DrawCrosshair(ticFrac);
        }
        finally
        {
            ZScreen.End();
        }
    }

    /// <summary>
    /// Runs one frame's scripted HUD with <paramref name="target"/> captured. The
    /// engine's own bar is drawn by the caller, so this only runs what the script
    /// owns; a bar that does not override <c>Draw</c> still gets its other hooks.
    /// </summary>
    /// <param name="target">Where the drawing goes.</param>
    /// <param name="frame">The camera state of the frame being drawn.</param>
    /// <param name="state">The reference's <c>EHudState</c>: 0 for the bar, 1 for the fullscreen HUD.</param>
    /// <param name="ticFrac">How far the frame is between two tics.</param>
    public void DrawScriptStatusBar(IZScreenTarget target, in ZRenderFrame frame, int state, double ticFrac)
    {
        if (m_scriptStatusBar == null)
            return;

        ZScreen.Begin(target, in frame);

        try
        {
            m_scriptStatusBar.Draw(state, ticFrac);
        }
        finally
        {
            ZScreen.End();
        }
    }

    /// <summary>
    /// Runs the <c>RenderUnderlay</c> hooks, which draw over the 3D view and under
    /// the HUD. Called at the start of the HUD pass.
    /// </summary>
    public void DrawScriptUnderlay(IZScreenTarget target, in ZRenderFrame frame)
    {
        if (m_scriptEventHandlers.Count == 0)
            return;

        ZRenderEvent renderEvent = BuildRenderEvent(in frame);
        ZScreen.Begin(target, in frame);

        try
        {
            for (int i = 0; i < m_scriptEventHandlers.Count; i++)
                m_scriptEventHandlers[i].RenderUnderlay(renderEvent);
        }
        finally
        {
            ZScreen.End();
        }
    }

    /// <summary>
    /// Runs the <c>RenderOverlay</c> hooks, which draw over everything. Called at the
    /// end of the HUD pass.
    /// </summary>
    public void DrawScriptOverlay(IZScreenTarget target, in ZRenderFrame frame)
    {
        if (m_scriptEventHandlers.Count == 0)
            return;

        ZRenderEvent renderEvent = BuildRenderEvent(in frame);
        ZScreen.Begin(target, in frame);

        try
        {
            for (int i = 0; i < m_scriptEventHandlers.Count; i++)
                m_scriptEventHandlers[i].RenderOverlay(renderEvent);
        }
        finally
        {
            ZScreen.End();
        }
    }

    /// <summary>True when a handler or the status bar draws per frame, so the layer only builds a target when it must.</summary>
    public bool HasScriptHud =>
        m_scriptStatusBar != null || m_scriptEventHandlers.Count > 0;

    private static ZRenderEvent BuildRenderEvent(in ZRenderFrame frame) => new()
    {
        ViewPos = frame.CameraPosition,
        ViewAngle = frame.CameraAngle,
        ViewPitch = frame.CameraPitch,
        ViewRoll = frame.CameraRoll,
        FracTic = frame.FracTic,
        Camera = frame.Camera
    };
}
