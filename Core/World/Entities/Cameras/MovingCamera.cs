using Cerulion.Geometry.Vectors;
using System;

namespace Cerulion.World.Entities.Cameras;

/// <summary>
/// A <see cref="PathFollower"/> meant to be looked through (editor number 9072). It can
/// also aim at another actor: <c>args[3]</c> names the tid to track, and then the camera's
/// yaw follows that actor, with <c>args[2] &amp; 4</c> also pitching it at the actor's
/// middle.
/// </summary>
public class MovingCamera : PathFollower
{
    private Entity? m_tracer;

    public override void Activate(Entity activator)
    {
        if (Args.Arg3 != 0)
            m_tracer = FindFirst(Args.Arg3);

        base.Activate(activator);
    }

    protected override bool Interpolate()
    {
        if (m_tracer == null || m_tracer.IsDisposed)
            return base.Interpolate();

        if (!base.Interpolate())
            return false;

        double dx = m_tracer.Position.X - Position.X;
        double dy = m_tracer.Position.Y - Position.Y;
        AngleRadians = Math.Atan2(dy, dx);

        if ((Args.Arg2 & 4) != 0)
        {
            // Looking at the tracer's middle: the reference's script pitch is positive
            // downwards, so the sign flips on the way into Entity.PitchRadians.
            double dz = Position.Z - m_tracer.Position.Z - (m_tracer.Height / 2);
            double distance = new Vec2D(dx, dy).Length();
            PitchRadians = distance != 0 ? Math.Atan2(-dz, distance) : 0;
        }

        return true;
    }

    private Entity? FindFirst(int tid)
    {
        // The reference takes the first actor the tid iterator returns.
        return World.FindByTid(tid).Head?.Value;
    }
}
