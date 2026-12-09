using Cerulion.Geometry.Planes;
using Cerulion.Geometry.Vectors;
using Cerulion.Util;
using Cerulion.World;
using Cerulion.World.Geometry.Sectors;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// A sector's floor or ceiling plane, which is the reference's <c>SecPlane</c>. It is
/// a handle into the sector rather than a copy of the plane, so the values are the
/// ones the renderer and the physics use.
/// </summary>
public sealed class ZSecPlane
{
    /// <summary>The tolerance the reference uses to decide a point is on the plane.</summary>
    private const double EqualEpsilon = 1.0 / 65536.0;

    private readonly int m_worldId;
    private readonly int m_index;
    private readonly bool m_ceiling;

    internal ZSecPlane(int worldId, int sectorIndex, bool ceiling)
    {
        m_worldId = worldId;
        m_index = sectorIndex;
        m_ceiling = ceiling;
    }

    public bool IsValid => Plane() != null;

    /// <summary>The plane normal, where a flat floor is <c>(0, 0, 1)</c> and a flat ceiling <c>(0, 0, -1)</c>.</summary>
    public ZVec3 Normal
    {
        get
        {
            PlaneD? plane = ReferencePlane();
            return plane == null ? ZVec3.Zero : new ZVec3(plane.Value.A, plane.Value.B, plane.Value.C);
        }
    }

    /// <summary>The plane's distance term, which is the reference's <c>D</c>.</summary>
    public double D => ReferencePlane()?.D ?? 0.0;

    /// <summary>True when the plane is tilted, which the reference asks as <c>isSlope()</c>.</summary>
    public bool IsSlope()
    {
        PlaneD? plane = Plane();
        if (plane == null)
            return false;

        // The reference asks whether the normal's XY part is exactly zero, not nearly zero.
        return plane.Value.A != 0 || plane.Value.B != 0;
    }

    /// <summary>
    /// Which side of the plane a point is on: 1 above, -1 below and 0 within the
    /// reference's epsilon of it. "Above" is measured along the plane's normal, so above a
    /// ceiling is -1, as it is in the reference.
    /// </summary>
    public int PointOnSide(ZVec3 point)
    {
        PlaneD? plane = ReferencePlane();
        if (plane == null)
            return 0;

        double value = (plane.Value.A * point.X) + (plane.Value.B * point.Y) + (plane.Value.C * point.Z) +
                       plane.Value.D;

        return value < -EqualEpsilon ? -1 : value > EqualEpsilon ? 1 : 0;
    }

    /// <summary>The plane's height at a map position, which is the reference's <c>ZatPoint</c>.</summary>
    public double ZatPoint(ZVec2 point)
    {
        PlaneD? plane = ReferencePlane();
        return plane == null ? 0.0 : plane.Value.ToZ(new Vec2D(point.X, point.Y));
    }

    private SectorPlane? Resolve()
    {
        IWorld world = WorldStatic.World;
        if (world.Id != m_worldId || m_index < 0 || m_index >= world.Sectors.Count)
            return null;

        Sector sector = world.Sectors[m_index];
        return m_ceiling ? sector.Ceiling : sector.Floor;
    }

    private PlaneD? Plane() => Resolve()?.Plane;

    /// <summary>
    /// The plane in the reference's orientation. This engine stores every sector plane with an
    /// upward normal (<c>z = height</c>), while the reference's ceiling plane is the same plane
    /// seen from below, so a ceiling's four coefficients are negated to report the normal and
    /// <c>D</c> a mod compares against. The plane itself (its height and slope) is unchanged.
    /// </summary>
    private PlaneD? ReferencePlane()
    {
        PlaneD? plane = Plane();
        if (plane == null || !m_ceiling)
            return plane;

        return new PlaneD(-plane.Value.A, -plane.Value.B, -plane.Value.C, -plane.Value.D);
    }

    public bool SameAs(ZSecPlane? other) =>
        other != null && other.m_worldId == m_worldId && other.m_index == m_index &&
        other.m_ceiling == m_ceiling;

    public override string ToString() =>
        IsValid ? $"SecPlane({m_index}, {(m_ceiling ? "ceiling" : "floor")})" : "SecPlane(none)";
}
