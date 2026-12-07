namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The <c>RenderEvent</c> a <c>RenderOverlay</c> or <c>RenderUnderlay</c> hook
/// receives: where the view is, which way it looks and how far the frame is between
/// the previous and the next tic.
/// </summary>
/// <remarks>
/// The values are the interpolated ones the engine is about to draw with, so an
/// overlay that tracks the view lines up with the frame it is drawn on.
/// </remarks>
public sealed class ZRenderEvent
{
    /// <summary>The camera's world position.</summary>
    public ZVec3 ViewPos;

    /// <summary>The camera's yaw in degrees.</summary>
    public double ViewAngle;

    /// <summary>The camera's pitch in degrees, positive looking down.</summary>
    public double ViewPitch;

    /// <summary>The camera's roll in degrees.</summary>
    public double ViewRoll;

    /// <summary>How far this frame is between two tics, in 0..1.</summary>
    public double FracTic;

    /// <summary>The camera's body, or an invalid handle when the view has none.</summary>
    public ZEntityRef Camera;
}
