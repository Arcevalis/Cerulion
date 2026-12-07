using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The ambient drawing surface a script's <c>Screen</c> calls write into.
/// </summary>
/// <remarks>
/// A script draws only while the engine is running a frame hook: the world layer
/// captures its target for the duration of
/// <c>BaseStatusBar.Draw</c>, <c>RenderOverlay</c> and <c>RenderUnderlay</c>, and
/// <see cref="End"/> releases it. There is no command list and no cross thread
/// handoff: every native call writes into the captured target immediately, on the
/// simulation thread, which is also the thread that renders.
/// <para>
/// <see cref="Begin"/> and <see cref="End"/> are not nested. The caller owns the
/// pairing and must release the target in a <c>finally</c>, so a throwing hook
/// cannot leave it captured for the rest of the tick.
/// </para>
/// </remarks>
public static class ZScreen
{
    [ThreadStatic]
    private static IZScreenTarget? s_target;

    [ThreadStatic]
    private static ZRenderFrame s_frame;

    [ThreadStatic]
    private static int s_offsetX;

    [ThreadStatic]
    private static int s_offsetY;

    /// <summary>True while a frame hook is running, i.e. while drawing is allowed.</summary>
    public static bool IsActive => s_target != null;

    /// <summary>The camera state of the frame being drawn.</summary>
    public static ZRenderFrame Frame => s_frame;

    /// <summary>
    /// The active target, or null when drawing is not allowed. Every native uses this:
    /// outside a frame hook there is nothing to draw into, and the caller reports that
    /// once per class instead of faulting the script.
    /// </summary>
    public static IZScreenTarget? Current => s_target;

    /// <summary>
    /// Captures the target for one frame hook.
    /// </summary>
    public static void Begin(IZScreenTarget target, in ZRenderFrame frame)
    {
        s_target = target;
        s_frame = frame;
        s_offsetX = 0;
        s_offsetY = 0;
    }

    /// <summary>Releases the captured target. Safe to call when nothing is captured.</summary>
    public static void End()
    {
        s_target = null;
        s_frame = default;
        s_offsetX = 0;
        s_offsetY = 0;
    }

    /// <summary>
    /// The offset a script's drawing is currently shifted by, which
    /// <c>Screen.SetOffset</c> changes.
    /// </summary>
    public static (int X, int Y) Offset => (s_offsetX, s_offsetY);

    /// <summary>
    /// Replaces the offset and returns the previous one. This is the state behind
    /// <c>Screen.SetOffset</c>; the drawing natives apply the difference to the
    /// target, which owns the offset the renderer actually uses.
    /// </summary>
    public static (int X, int Y) SetOffset(int x, int y)
    {
        (int X, int Y) previous = (s_offsetX, s_offsetY);
        s_offsetX = x;
        s_offsetY = y;
        return previous;
    }

    /// <summary>
    /// How many real pixels one unit of the 320x200 HUD grid covers. The factor is the
    /// same on both axes, exactly as the reference computes it, so a grid element keeps
    /// its proportions on a widescreen display.
    /// </summary>
    public static int CleanXFac => CleanFactor();

    public static int CleanYFac => CleanFactor();

    /// <summary>The width of the HUD in clean units, i.e. real pixels divided by the factor.</summary>
    public static int CleanWidth
    {
        get
        {
            IZScreenTarget? target = s_target;
            return target == null ? 320 : target.Width / CleanXFac;
        }
    }

    /// <summary>The height of the HUD in clean units, i.e. real pixels divided by the factor.</summary>
    public static int CleanHeight
    {
        get
        {
            IZScreenTarget? target = s_target;
            return target == null ? 200 : target.Height / CleanYFac;
        }
    }

    /// <summary>
    /// The reference's clean factor: one factor for both axes, derived from the screen
    /// against a 400x240 grid, at least 1 and stepped down from 4 because the menus no
    /// longer fit at that size. Outside a frame hook there is no surface to measure, so
    /// it is 1, which is what the reference reports when nothing is being drawn.
    /// </summary>
    private static int CleanFactor()
    {
        IZScreenTarget? target = s_target;
        if (target == null)
            return 1;

        int factor = Math.Min(target.Width / 400, target.Height / 240);
        if (factor < 1)
            return 1;

        return factor >= 4 ? factor - 1 : factor;
    }
}
