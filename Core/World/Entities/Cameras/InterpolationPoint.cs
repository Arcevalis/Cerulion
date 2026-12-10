using Cerulion.Util;
using NLog;
using System;

namespace Cerulion.World.Entities.Cameras;

/// <summary>
/// One node of a camera path. A map places these with editor number 9070 and links them
/// into a chain; a <see cref="PathFollower"/> walks the chain.
/// </summary>
/// <remarks>
/// The argument layout is the reference's <c>InterpolationPoint</c>
/// (<c>wadsrc/static/zscript/actors/shared/movingcamera.zs</c>): <c>args[0]</c> is the
/// node's pitch as a signed byte, <c>args[1]</c> the octics to reach this node from the
/// previous one, <c>args[2]</c> the octics to hold here, and
/// <c>args[3] + 256 * args[4]</c> the tid of the next node. A node does no thinking, as
/// the reference's empty <c>Tick</c> says.
/// </remarks>
public class InterpolationPoint : Entity
{
    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    /// <summary>
    /// The next node on the path, or null when this is the last one. Named apart from
    /// <see cref="Entity.Next"/>, which is the world's entity list.
    /// </summary>
    public InterpolationPoint? NextNode;

    /// <summary>
    /// Set once the chain has walked through this node, so a path that loops terminates.
    /// </summary>
    public bool Visited;

    /// <summary>
    /// Set while <see cref="ScanForLoop"/> walks past this node. The reference keeps the
    /// same mark in the actor's <c>special1</c> field, which this engine does not have.
    /// </summary>
    public bool LoopScanned;

    public override void Tick()
    {
        // A node does no thinking.
    }

    /// <summary>
    /// Follows the next-node tids from here, linking <see cref="NextNode"/> until the
    /// chain ends, loops back to a node already visited, or points at nothing.
    /// </summary>
    public void FormChain()
    {
        InterpolationPoint? node = this;

        while (node != null)
        {
            if (node.Visited)
                return;

            node.Visited = true;

            int nextTid = node.Args.Arg3 + (256 * node.Args.Arg4);
            node.NextNode = FindNode(nextTid);

            int pitch = (sbyte)(node.Args.Arg0 & 0xFF);

            // The reference's actor pitch is positive downwards (its missiles use
            // -Pitch.Sin() for the vertical speed), while Entity.PitchRadians is positive
            // up, so the node value is clamped in its own convention and then negated.
            node.PitchRadians = -MathHelper.ToRadians(Math.Clamp(pitch, -89, 89));

            if (node.NextNode == null && nextTid != 0)
                Log.Warn("Can't find target for camera node {Tid}", node.ThingId);

            node = node.NextNode;
        }
    }

    /// <summary>
    /// Returns the node whose next link points back at this one when this node is part of
    /// a loop, so a spline can interpolate through the seam. Null for an open path.
    /// </summary>
    public InterpolationPoint? ScanForLoop()
    {
        InterpolationPoint? node = this;

        while (node.NextNode != null && !ReferenceEquals(node.NextNode, this) && !node.LoopScanned)
        {
            node.LoopScanned = true;
            node = node.NextNode;
        }

        return ReferenceEquals(node.NextNode, this) ? node : null;
    }

    private InterpolationPoint? FindNode(int tid)
    {
        if (tid == 0)
            return null;

        // The reference takes the first InterpolationPoint with the tid and skips itself,
        // so a node that names its own tid does not form a one-node loop.
        for (var link = World.FindByTid(tid).Head; link != null; link = link.Next)
        {
            if (link.Value is InterpolationPoint point && !ReferenceEquals(point, this))
                return point;
        }

        return null;
    }
}
