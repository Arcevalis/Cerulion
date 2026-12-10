using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Util;
using Cerulion.World.Blockmap;
using Cerulion.World.Entities;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Physics;
using Cerulion.World.Physics.Blockmap;

namespace Cerulion.World;

/// <summary>
/// The script facing line trace: the reference's <c>Actor.LineTrace</c>, which casts a ray
/// from an actor and reports what it hit.
/// </summary>
/// <remarks>
/// <para>
/// The traversal is the engine's own hit scan with the damage free sentinel, so a trace
/// stops exactly where a bullet would and cannot drift from it; what this file adds is the
/// reference's argument handling (where the ray starts, how the direction is built, which
/// surfaces block it) and the result description the engine's traversal does not return.
/// </para>
/// <para>
/// This engine has no line or sector portals and no <c>F3DFloor</c> objects, so a trace
/// never crosses a portal and a 3D floor is reported as the sector plane it is here.
/// </para>
/// </remarks>
public abstract partial class WorldBase
{
    /// <summary>
    /// The horizontal extent below which a ray is traced as a vertical one. A 2D blockmap
    /// traversal cannot express a ray that does not move in X or Y, and looking straight
    /// down or up is a normal thing for a mod to do.
    /// </summary>
    private const double LineTraceMinimumHorizontalExtent = 1e-4;

    /// <summary>How close two computed heights have to be to count as the same one.</summary>
    private const double LineTraceEpsilon = 1e-6;

    /// <summary>
    /// The result a trace fills when the caller does not want one. It lives on the world, so
    /// a caller that only asks "is something there" does not allocate per call.
    /// </summary>
    private readonly LineTraceData m_lineTraceScratch = new();

    /// <summary>
    /// Casts a ray from <paramref name="shooter"/> and reports what it hit.
    /// </summary>
    /// <param name="shooter">The actor the ray starts from. It is never one of the hits.</param>
    /// <param name="angle">The trace's yaw in radians.</param>
    /// <param name="distance">How far to trace, along the ray rather than in X and Y.</param>
    /// <param name="pitch">
    /// The trace's pitch in radians, positive up — the engine's convention, not the script's.
    /// </param>
    /// <param name="options">The reference's <c>TRF_*</c> flags.</param>
    /// <param name="offsetZ">
    /// The height to start at. On its own it is added to the actor's own height, so zero
    /// starts the ray at the actor's feet, exactly as the reference does.
    /// </param>
    /// <param name="offsetForward">How far forward (along the trace angle) to start.</param>
    /// <param name="offsetSide">How far to the right to start.</param>
    /// <param name="result">Where to describe the hit, or null when only the answer matters.</param>
    /// <returns>True when the ray hit something.</returns>
    public virtual bool TraceLine(Entity shooter, double angle, double distance, double pitch, LineTraceOptions options,
        double offsetZ, double offsetForward, double offsetSide, LineTraceData? result)
    {
        LineTraceData data = result ?? m_lineTraceScratch;
        data.Reset();

        double cosPitch = Math.Cos(pitch);
        double sinPitch = Math.Sin(pitch);
        double cosAngle = Math.Cos(angle);
        double sinAngle = Math.Sin(angle);
        var direction = new Vec3D(cosPitch * cosAngle, cosPitch * sinAngle, sinPitch);
        data.HitDir = direction;

        Vec3D start = LineTraceStart(shooter, cosAngle, sinAngle, offsetZ, offsetForward, offsetSide, options);

        // The ray's end is the direction itself scaled, so a pitch beyond 90 degrees points the
        // ray where the reference's own direction does instead of mirroring it.
        var end = new Vec3D(start.X + (direction.X * distance), start.Y + (direction.Y * distance),
            start.Z + (direction.Z * distance));

        double horizontalDistance = end.XY.Distance(start.XY);
        if (horizontalDistance < LineTraceMinimumHorizontalExtent)
            return TraceLineVertically(start, direction, distance, sinPitch, options, data);

        var intersect = Vec3D.Zero;

        // The traversal measures its segment in X and Y, so it is given the horizontal extent
        // and the gradient that reproduces the ray's real Z at every point along it.
        double tanPitch = (end.Z - start.Z) / horizontalDistance;
        BlockmapIntersect? bi = FireHitScan(shooter, start, end, angle, pitch, horizontalDistance,
            Constants.HitscanTestDamage, HitScanOptionsFor(options), tanPitch, ref intersect, out Sector? hitSector,
            out SectorPlane? hitPlane3D);

        return DescribeLineTrace(bi, intersect, hitSector, hitPlane3D, start, end, distance, options, data);
    }

    /// <summary>
    /// Where the ray starts. The reference places it one of four ways, and which one is
    /// entirely up to the flags.
    /// </summary>
    private static Vec3D LineTraceStart(Entity shooter, double cosAngle, double sinAngle, double offsetZ,
        double offsetForward, double offsetSide, LineTraceOptions options)
    {
        // The reference starts at the actor's own height minus its floor clip, which this
        // engine does not track, so the actor's position is the whole of it.
        double startZ = shooter.Position.Z + offsetZ;

        if ((options & LineTraceOptions.AbsolutePosition) != 0)
            return new Vec3D(offsetForward, offsetSide, offsetZ);

        if ((options & LineTraceOptions.AbsoluteOffset) != 0)
            return new Vec3D(shooter.Position.X + offsetForward, shooter.Position.Y + offsetSide, startZ);

        if (offsetForward == 0 && offsetSide == 0)
            return new Vec3D(shooter.Position.X, shooter.Position.Y, startZ);

        // Forward along the trace angle and side to its right, which is the reference's
        // rotation of the two offsets into the trace's own frame.
        return new Vec3D(
            shooter.Position.X + (offsetForward * cosAngle) + (offsetSide * sinAngle),
            shooter.Position.Y + (offsetForward * sinAngle) - (offsetSide * cosAngle),
            startZ);
    }

    /// <summary>The hit scan options a script trace asks for. It always wants the sky.</summary>
    private static HitScanOptions HitScanOptionsFor(LineTraceOptions options)
    {
        HitScanOptions scan = HitScanOptions.NoIgnoreSky;

        if ((options & LineTraceOptions.ThroughActors) != 0)
            scan |= HitScanOptions.PassThroughEntities;

        if ((options & LineTraceOptions.ThroughSpecies) != 0)
            scan |= HitScanOptions.ThroughSpecies;

        if ((options & LineTraceOptions.ThroughBlockingLines) != 0)
            scan |= HitScanOptions.ThroughBlockingLines;

        if ((options & LineTraceOptions.ThroughHitscanLines) != 0)
            scan |= HitScanOptions.ThroughHitscanLines;

        if ((options & LineTraceOptions.BlockUse) != 0)
            scan |= HitScanOptions.BlockUse;

        if ((options & LineTraceOptions.BlockSelf) != 0)
            scan |= HitScanOptions.BlockSelf;

        if ((options & LineTraceOptions.AllActors) != 0)
            scan |= HitScanOptions.AllActors;

        if ((options & LineTraceOptions.SolidActors) != 0)
            scan |= HitScanOptions.SolidActors;

        return scan;
    }

    /// <summary>
    /// A ray that does not move in X or Y: it can only meet the start sector's own floor or
    /// ceiling, because a 2D traversal cannot be asked about anything else.
    /// </summary>
    private bool TraceLineVertically(in Vec3D start, in Vec3D direction, double distance, double sinPitch,
        LineTraceOptions options, LineTraceData data)
    {
        Sector sector = ToSubsector(start.X, start.Y).Sector;
        bool ceiling = sinPitch > 0;
        double planeZ = ceiling ? sector.ToCeilingZ(start) : sector.ToFloorZ(start);
        double travel = Math.Abs(sinPitch) < LineTraceEpsilon
            ? Math.Abs(planeZ - start.Z)
            : (planeZ - start.Z) / sinPitch;

        if (travel < 0 || travel > distance)
        {
            data.HitLocation = start + (direction * distance);
            data.Distance = distance;
            return false;
        }

        data.HitType = ceiling ? LineTraceHitType.Ceiling : LineTraceHitType.Floor;
        data.SectorPlane = ceiling ? 1 : 0;
        data.HitSector = sector;
        data.TextureHandle = ceiling ? sector.Ceiling.TextureHandle : sector.Floor.TextureHandle;
        data.HitLocation = start + (direction * travel);
        data.HitLocation.Z = planeZ;
        data.Distance = travel;

        return !IsNoSkyLineTraceHit(options, data);
    }

    /// <summary>
    /// Turns what the traversal found into the reference's result. The traversal reports the
    /// winner as a line, an entity or a sector plane; the reference also says which surface
    /// of it was hit, which side and which texture, and that is what this reconstructs from
    /// the same geometry the traversal used.
    /// </summary>
    private bool DescribeLineTrace(BlockmapIntersect? bi, in Vec3D intersect, Sector? hitSector,
        SectorPlane? hitPlane3D, in Vec3D start, in Vec3D end, double distance, LineTraceOptions options,
        LineTraceData data)
    {
        data.HitLocation = intersect;

        if (hitPlane3D != null)
        {
            // A 3D sector's plane. The reference hands out the 3D floor that owns it; this
            // engine has no such object, so the plane stands for itself.
            bool ceiling = hitPlane3D.Facing == SectorPlaneFace.Ceiling;
            data.HitType = ceiling ? LineTraceHitType.Ceiling : LineTraceHitType.Floor;
            data.SectorPlane = ceiling ? 1 : 0;
            data.HitSector = hitSector ?? hitPlane3D.Sector;
            data.TextureHandle = hitPlane3D.TextureHandle;

            // The traversal lowers a top plane hit by the puff offset, as it does for a sector
            // ceiling. A trace reports the plane itself.
            if (ceiling)
                data.HitLocation.Z += Constants.CeilingPlaneOffset;
        }
        else if (bi != null && bi.Value.GetIndex(out int index) == IntersectType.Entity)
        {
            Entity hit = DataCache.Entities[index];
            data.HitType = LineTraceHitType.Actor;
            data.HitActor = hit;
            data.HitSector = hit.Sector;
        }
        else if (bi != null)
        {
            bi.Value.GetIndex(out int lineIndex);
            DescribeLineTraceLine(lineIndex, start, data);
        }
        else if (hitSector != null)
        {
            DescribeLineTraceSectorPlane(hitSector, data);
        }
        else
        {
            data.HitLocation = end;
            data.Distance = distance;
            return false;
        }

        data.Distance = data.HitLocation.Distance(start);

        return !IsNoSkyLineTraceHit(options, data);
    }

    /// <summary>
    /// A hit on a line: either a wall, or the floor or ceiling the ray met at the line. The
    /// traversal moves the intersection onto the plane when it clamps it, so a surface hit is
    /// exactly the case where the point it reports sits on one; a wall hit is strictly between
    /// the two, which is the test the traversal itself makes.
    /// </summary>
    private void DescribeLineTraceLine(int index, in Vec3D start, LineTraceData data)
    {
        ref BlockLine blockLine = ref Blockmap.BlockLines[index];
        Line line = Lines[blockLine.LineId];

        Sector front;
        Sector? back = null;
        if (blockLine.OneSided)
        {
            // The reference reports a one-sided line as side 0 of the sector it faces, from
            // whichever side the ray reached it, because it has no second side to name.
            front = blockLine.FrontSector;
        }
        else
        {
            GetOrderedSectors(blockLine, start, out front, out Sector backSector);
            back = backSector;
        }

        double floorZ = front.ToFloorZ(data.HitLocation);

        if (Math.Abs(data.HitLocation.Z - floorZ) <= LineTraceEpsilon)
        {
            data.HitType = LineTraceHitType.Floor;
            data.HitSector = front;
            data.TextureHandle = front.Floor.TextureHandle;
            return;
        }

        double ceilingZ = front.ToCeilingZ(data.HitLocation);
        double ceilingHitZ = ceilingZ - Constants.CeilingPlaneOffset;

        if (Math.Abs(data.HitLocation.Z - ceilingHitZ) <= LineTraceEpsilon ||
            Math.Abs(data.HitLocation.Z - ceilingZ) <= LineTraceEpsilon)
        {
            // The engine lowers a ceiling hit by a few units so a bullet puff does not clip the
            // ceiling. A trace reports the plane itself, as the reference's HitPos does.
            data.HitLocation.Z = ceilingZ;
            data.HitType = LineTraceHitType.Ceiling;
            data.SectorPlane = 1;
            data.HitSector = front;
            data.TextureHandle = front.Ceiling.TextureHandle;
            return;
        }

        int side = blockLine.OneSided || blockLine.Segment.PerpDot(start) <= 0 ? 0 : 1;
        Side? hitSide = side == 0 ? line.Front : line.Back;
        int part = 1;
        int textureHandle = hitSide?.Middle.TextureHandle ?? Constants.NoTextureIndex;

        if (back != null)
        {
            LineOpening opening = PhysicsManager.GetLineOpening(front, back);
            if (data.HitLocation.Z <= opening.FloorZ && data.HitLocation.Z > floorZ)
            {
                part = 2;
                textureHandle = hitSide?.Lower.TextureHandle ?? Constants.NoTextureIndex;
            }
            else if (data.HitLocation.Z >= opening.CeilingZ && data.HitLocation.Z < ceilingZ)
            {
                part = 0;
                textureHandle = hitSide?.Upper.TextureHandle ?? Constants.NoTextureIndex;
            }
        }

        data.HitType = LineTraceHitType.Wall;
        data.HitLine = line;
        data.LineSide = side;
        data.LinePart = part;
        data.HitSector = front;
        data.TextureHandle = textureHandle;
    }

    /// <summary>
    /// A hit on the start sector's own floor or ceiling, which is what a ray that nothing else
    /// stopped is clamped to. The traversal already moved the point onto the plane it chose, so
    /// the same exact height test decides which one it was.
    /// </summary>
    private static void DescribeLineTraceSectorPlane(Sector sector, LineTraceData data)
    {
        double floorZ = sector.ToFloorZ(data.HitLocation);
        double ceilingZ = sector.ToCeilingZ(data.HitLocation);
        double ceilingHitZ = ceilingZ - Constants.CeilingPlaneOffset;

        bool ceiling = Math.Abs(data.HitLocation.Z - ceilingHitZ) <= LineTraceEpsilon ||
                       Math.Abs(data.HitLocation.Z - ceilingZ) <= LineTraceEpsilon ||
                       (Math.Abs(data.HitLocation.Z - floorZ) > LineTraceEpsilon &&
                        ceilingZ - data.HitLocation.Z < data.HitLocation.Z - floorZ);

        data.HitType = ceiling ? LineTraceHitType.Ceiling : LineTraceHitType.Floor;
        data.SectorPlane = ceiling ? 1 : 0;
        data.HitSector = sector;
        data.TextureHandle = ceiling ? sector.Ceiling.TextureHandle : sector.Floor.TextureHandle;
        data.HitLocation.Z = ceiling ? ceilingZ : floorZ;
    }

    /// <summary>
    /// The reference's <c>TRF_NOSKY</c>: a sky the ray hit becomes a miss, and the call
    /// reports it. The plane, side and tier fields are cleared with it, because the reference
    /// fills them from the hit type it kept rather than the one it filtered.
    /// </summary>
    private bool IsNoSkyLineTraceHit(LineTraceOptions options, LineTraceData data)
    {
        if ((options & LineTraceOptions.NoSky) == 0)
            return false;

        if (data.HitType is LineTraceHitType.Floor or LineTraceHitType.Ceiling)
        {
            if (!ArchiveCollection.TextureManager.IsSkyTexture(data.TextureHandle))
                return false;

            data.HitType = LineTraceHitType.None;
            data.SectorPlane = 0;
            return true;
        }

        // A wall is sky when its upper tier is the sky hack: both sectors see sky there.
        if (data.HitType == LineTraceHitType.Wall && data.LinePart == 0 && data.HitLine is { } wall &&
            wall.Back != null &&
            ArchiveCollection.TextureManager.IsSkyTexture(wall.Front.Sector.Ceiling.TextureHandle) &&
            ArchiveCollection.TextureManager.IsSkyTexture(wall.Back.Sector.Ceiling.TextureHandle))
        {
            data.HitType = LineTraceHitType.None;
            data.LineSide = 0;
            data.LinePart = 0;
            return true;
        }

        return false;
    }
}
