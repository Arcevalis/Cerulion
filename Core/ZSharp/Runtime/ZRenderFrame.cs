namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The camera state a frame hook may read: where the view is, which way it looks
/// and how far the current frame is between the previous and the next tic.
/// </summary>
/// <remarks>
/// A script needs it to place something in the world's direction, which is what
/// <c>RenderOverlay</c> is for: an overlay that tracks the view has to know where
/// the view is. The values are the interpolated ones the engine is about to draw,
/// not the last tic's.
/// </remarks>
public readonly struct ZRenderFrame
{
    /// <summary>The camera's world position.</summary>
    public readonly ZVec3 CameraPosition;

    /// <summary>The camera's yaw in degrees, counter clockwise from east.</summary>
    public readonly double CameraAngle;

    /// <summary>The camera's pitch in degrees, positive looking down.</summary>
    public readonly double CameraPitch;

    /// <summary>The camera's roll in degrees. Zero without a camera roll special.</summary>
    public readonly double CameraRoll;

    /// <summary>How far this frame is between the previous and the next tic, in 0..1.</summary>
    public readonly double FracTic;

    /// <summary>The entity the camera is attached to, or an invalid handle.</summary>
    public readonly ZEntityRef Camera;

    public ZRenderFrame(ZVec3 cameraPosition, double cameraAngle, double cameraPitch, double cameraRoll,
        double fracTic, ZEntityRef camera)
    {
        CameraPosition = cameraPosition;
        CameraAngle = cameraAngle;
        CameraPitch = cameraPitch;
        CameraRoll = cameraRoll;
        FracTic = fracTic;
        Camera = camera;
    }
}
