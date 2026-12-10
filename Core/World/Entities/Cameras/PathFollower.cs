using Cerulion.Geometry.Vectors;
using Cerulion.Util;
using Cerulion.World.Geometry.Subsectors;
using NLog;
using System;

namespace Cerulion.World.Entities.Cameras;

/// <summary>
/// Flies along a chain of <see cref="InterpolationPoint"/> nodes. A map places one with
/// editor number 9071, or a subclass such as the <see cref="MovingCamera"/> (9072), and
/// starts it with <c>Thing_Activate</c>.
/// </summary>
/// <remarks>
/// <para>
/// This is the reference's <c>PathFollower</c> (<c>movingcamera.zs</c>).
/// <c>args[0] + 256 * args[1]</c> is the tid of the first node and <c>args[2]</c> selects
/// the path: bit 0 is a linear path (two nodes are enough, otherwise it is a Catmull-Rom
/// spline that needs four), bit 1 sets the yaw from the node angles, bit 2 the pitch, and
/// bit 3 makes both come from the direction of travel instead.
/// </para>
/// <para>
/// The final node deactivates the follower, so a path runs once per activation. Path
/// progress is not saved, the same way the ACS HUD is not: a save taken mid-cutscene
/// resumes the script with the camera still the view source but no longer moving.
/// </para>
/// </remarks>
public class PathFollower : Entity
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>The node being interpolated towards.</summary>
    protected InterpolationPoint? CurrNode;

    /// <summary>The node before it, which a spline needs to start on a segment.</summary>
    protected InterpolationPoint? PrevNode;

    /// <summary>Runs from 0 to 1 between <see cref="CurrNode"/> and its next node.</summary>
    protected double Time;

    /// <summary>The tic until which the current node holds before the path continues.</summary>
    protected int HoldTime;

    private bool m_active;
    private bool m_stepHolds;
    private bool m_chainBuilt;
    private InterpolationPoint? m_startNode;
    private InterpolationPoint? m_startPrevNode;

    /// <summary>True between <see cref="Activate"/> and the end of the path.</summary>
    public bool Active => m_active;

    /// <summary>
    /// A linear path takes a straight line between two nodes; a spline needs a node on
    /// either side of the segment.
    /// </summary>
    protected bool IsLinear => (Args.Arg2 & 1) != 0;

    public override void Activate(Entity activator)
    {
        if (m_active)
            return;

        if (!m_chainBuilt)
        {
            BuildChain();
            m_chainBuilt = true;
        }

        if (m_startNode == null)
            return;

        CurrNode = m_startNode;
        PrevNode = m_startPrevNode;
        Time = 0;
        HoldTime = 0;
        m_stepHolds = true;
        m_active = true;
        MoveTo(CurrNode.Position);

        // The jump to the start node is not movement: without this the view would
        // interpolate from wherever the camera spawned.
        ResetInterpolation();
    }

    public override void Deactivate(Entity activator) => m_active = false;

    public override void Tick()
    {
        // The base tick runs first: it captures the angles this tic started with, which
        // is what the rendered view interpolates from.
        base.Tick();

        if (!m_active || CurrNode == null)
            return;

        if (m_stepHolds)
        {
            m_stepHolds = false;
            int holdOctics = CurrNode.Args.Arg2;
            if (holdOctics != 0)
            {
                HoldTime = World.GameTicker + (holdOctics * (int)Constants.TicksPerSecond) / 8;
                MoveTo(CurrNode.Position);
            }
        }

        if (HoldTime > World.GameTicker)
            return;

        // A spline cannot start without a node behind the current one, and no path can
        // continue without a next node.
        if ((PrevNode == null && !IsLinear) || CurrNode.NextNode == null)
        {
            m_active = false;
            return;
        }

        if (!Interpolate())
            return;

        // One tic advances the path by 8 / (octics * 35) of a segment, so the node's
        // args[1] octics are the time the segment takes (the reference's formula).
        Time += 8.0 / (Math.Max(1, CurrNode.Args.Arg1) * Constants.TicksPerSecond);

        if (Time <= 1.0)
            return;

        Time -= 1.0;
        m_stepHolds = true;
        PrevNode = CurrNode;
        CurrNode = CurrNode.NextNode;

        // The path ends once the next segment cannot be drawn: after the final node, or
        // two nodes early for a spline, which needs the node beyond the segment.
        if (CurrNode?.NextNode == null || (!IsLinear && CurrNode.NextNode.NextNode == null))
            Deactivate(this);
    }

    /// <summary>
    /// Places the follower on this tic's point of the segment and points its angles the
    /// way <c>args[2]</c> asks.
    /// </summary>
    protected virtual bool Interpolate()
    {
        if (CurrNode?.NextNode is not { } next)
            return false;

        var previousPosition = Position;
        Vec3D newPosition;

        if (IsLinear)
        {
            newPosition = new Vec3D(
                Lerp(CurrNode.Position.X, next.Position.X),
                Lerp(CurrNode.Position.Y, next.Position.Y),
                Lerp(CurrNode.Position.Z, next.Position.Z));
        }
        else
        {
            if (next.NextNode is not { } after)
                return false;

            newPosition = new Vec3D(
                Splerp(PrevNode!.Position.X, CurrNode.Position.X, next.Position.X, after.Position.X),
                Splerp(PrevNode.Position.Y, CurrNode.Position.Y, next.Position.Y, after.Position.Y),
                Splerp(PrevNode.Position.Z, CurrNode.Position.Z, next.Position.Z, after.Position.Z));
        }

        MoveTo(newPosition);

        // Only bits 1 and 2 ask for angles.
        if ((Args.Arg2 & 6) == 0)
            return true;

        if ((Args.Arg2 & 8) != 0)
        {
            // The angles come from the direction of travel. At the very start of a
            // segment there is no movement to sample yet, so the segment's own direction
            // stands in for it.
            Vec3D direction = Time > 0 ? newPosition - previousPosition : next.Position - CurrNode.Position;

            if ((Args.Arg2 & 2) != 0)
                AngleRadians = Math.Atan2(direction.Y, direction.X);

            if ((Args.Arg2 & 4) != 0)
            {
                // The reference's script pitch is positive downwards, so the vertical
                // component is negated when it becomes Entity.PitchRadians.
                double distance = direction.XY.Length();
                PitchRadians = distance != 0 ? Math.Atan2(direction.Z, distance) : 0;
            }

            return true;
        }

        if ((Args.Arg2 & 2) != 0)
        {
            // The node angles are shortest-arc blended, so a turn across the seam does
            // not spin the view the long way round.
            double from = NormalizeToPi(CurrNode.AngleRadians);
            double to = from + ShortestDelta(from, next.AngleRadians);
            AngleRadians = Lerp(from, to);
        }

        if ((Args.Arg2 & 4) != 0)
        {
            PitchRadians = IsLinear
                ? Lerp(CurrNode.PitchRadians, next.PitchRadians)
                : Splerp(PrevNode!.PitchRadians, CurrNode.PitchRadians, next.PitchRadians, next.NextNode!.PitchRadians);
        }

        return true;
    }

    private void BuildChain()
    {
        int pathTid = Args.Arg0 + (256 * Args.Arg1);
        InterpolationPoint? first = FindNode(pathTid);

        if (first == null)
        {
            Log.Warn("PathFollower {Tid}: Can't find interpolation point {PathTid}", ThingId, pathTid);
            return;
        }

        first.FormChain();

        if (IsLinear)
        {
            if (first.NextNode == null)
            {
                Log.Warn("PathFollower {Tid}: Path needs at least 2 nodes", ThingId);
                return;
            }

            m_startNode = first;
            m_startPrevNode = null;
            return;
        }

        if (first.NextNode?.NextNode?.NextNode == null)
        {
            Log.Warn("PathFollower {Tid}: Path needs at least 4 nodes", ThingId);
            return;
        }

        // A spline starts on the second node unless the first one sits in a loop, in
        // which case the node pointing back at it is its predecessor.
        InterpolationPoint? loop = first.ScanForLoop();
        if (loop == null || !ReferenceEquals(loop.NextNode, first))
        {
            m_startPrevNode = first;
            m_startNode = first.NextNode;
        }
        else
        {
            m_startPrevNode = loop;
            m_startNode = first;
        }
    }

    private InterpolationPoint? FindNode(int tid)
    {
        if (tid == 0)
            return null;

        for (var link = World.FindByTid(tid).Head; link != null; link = link.Next)
        {
            if (link.Value is InterpolationPoint point)
                return point;
        }

        return null;
    }

    /// <summary>
    /// Moves the follower and re-derives the sector it is in. The actor stays in its
    /// spawn sector's link lists (it is outside the blockmap but the engine still links
    /// <c>+NOSECTOR</c> actors into sector lists), and relinking each tic would also run
    /// the floor/ceiling clamp over the path; the renderer only needs these three fields,
    /// which is what the view reads for its island, fog and water.
    /// </summary>
    private void MoveTo(in Vec3D position)
    {
        Position = position;

        Subsector subsector = World.ToSubsector(position.X, position.Y);
        Sector = subsector.Sector;
        SectorId = subsector.Sector.Id;
        SubsectorId = subsector.Id;
    }

    private double Lerp(double from, double to) => from + (Time * (to - from));

    /// <summary>
    /// Interpolates between <paramref name="p2"/> and <paramref name="p3"/> along a
    /// Catmull-Rom spline, with <paramref name="p1"/> and <paramref name="p4"/> as the
    /// nodes on either side.
    /// </summary>
    private double Splerp(double p1, double p2, double p3, double p4)
    {
        double t = Time;
        double result = 2 * p2;
        result += (p3 - p1) * Time;
        t *= Time;
        result += ((2 * p1) - (5 * p2) + (4 * p3) - p4) * t;
        t *= Time;
        result += ((3 * p2) - (3 * p3) + p4 - p1) * t;
        return 0.5 * result;
    }

    /// <summary>Wraps an angle into -pi..pi.</summary>
    private static double NormalizeToPi(double angle)
    {
        angle %= MathHelper.TwoPi;

        if (angle > MathHelper.Pi)
            angle -= MathHelper.TwoPi;
        else if (angle < -MathHelper.Pi)
            angle += MathHelper.TwoPi;

        return angle;
    }

    /// <summary>The shortest signed rotation from one angle to another.</summary>
    private static double ShortestDelta(double from, double to) => NormalizeToPi(to - from);
}
