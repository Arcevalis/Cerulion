using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Resources.Definitions.MapInfo;
using Cerulion.World;
using Cerulion.World.Bsp;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Geometry.Subsectors;
using Cerulion.World.Geometry.Lines;

namespace Cerulion.ZSharp.Runtime.Map;

#pragma warning disable CA1822 // The script API is instance shaped: Level holds no state of its own.
/// <summary>
/// The <c>LevelLocals</c> a script sees through the <c>Level</c> global. It holds no
/// state of its own: every member reads the world the script is running in, so a
/// stale reference can never comment on a disposed map.
/// </summary>
/// <remarks>
/// The reference declares <c>LevelLocals</c> as a native struct, which behaves as a
/// reference, so this is a class and <c>Level</c> is one stateless instance. The
/// geometry members return handles (<see cref="ZSector"/>, <see cref="ZLine"/>,
/// <see cref="ZSide"/>) that keep a world id and an index rather than the engine
/// object, and the arrays are live views over the world's own lists.
/// </remarks>
public sealed class ZLevelLocals
{
    /// <summary>The tolerance the reference uses to decide which side of a line a point is on.</summary>
    private const double EqualEpsilon = 1.0 / 65536.0;

    /// <summary>
    /// Doom's 4:3 pixel aspect ratio, which the reference calls
    /// <c>Level.pixelstretch</c> and declares as a <c>float</c>.
    /// </summary>
    public float PixelStretch => 1.2f;

    /// <summary>
    /// Tics the level has been running. ZScript exposes the game clock in tics, so a
    /// mod can assign it to an <c>int</c>; divide by 35 for seconds.
    /// </summary>
    public int Time => World.LevelTime;

    /// <summary>Tics elapsed since the engine started, across levels.</summary>
    public int TotalTime => World.GlobalData.TotalTime;

    /// <summary>The par time the MAPINFO entry declares, in seconds.</summary>
    public int ParTime => World.MapInfo.ParTime;

    public int LevelNum => World.MapInfo.LevelNumber;

    public int Cluster => World.MapInfo.Cluster;

    public int SuckTime => World.MapInfo.SuckTime;

    /// <summary>
    /// The MAPINFO level name, which is the reference's <c>Level.LevelName</c>. A
    /// lookup string (<c>"$MAP01"</c>) resolves through the language table, and a map
    /// that declares neither reads its lump name instead of an empty string.
    /// </summary>
    public string LevelName
    {
        get
        {
            MapInfoDef mapInfo = World.MapInfo;
            if (mapInfo.NiceName.Length > 0)
                return mapInfo.NiceName;

            if (mapInfo.LookupName.Length > 0)
            {
                string text = World.ArchiveCollection.Language.GetMessage(mapInfo.LookupName);
                if (text.Length > 0)
                    return text;
            }

            return World.MapName;
        }
    }

    /// <summary>The lump name of the map, such as <c>MAP01</c>.</summary>
    public string MapName => World.MapName;

    /// <summary>
    /// How long a player can stay submerged, in tics. MAPINFO writes it in seconds and
    /// the parser converts; zero means the level never drowns anyone, which is the
    /// reference's rule for <c>airsupply 0</c>.
    /// </summary>
    public int AirSupply => World.MapInfo.AirSupply;

    public int TotalSecrets => World.LevelStats.TotalSecrets;
    public int FoundSecrets => World.LevelStats.SecretCount;
    public int TotalItems => World.LevelStats.TotalItems;
    public int FoundItems => World.LevelStats.ItemCount;
    public int TotalMonsters => World.LevelStats.TotalMonsters;
    public int KilledMonsters => World.LevelStats.KillCount;

    /// <summary>The level's sectors, as a live view. The element is a handle.</summary>
    public IZScriptArray<ZSector> Sectors =>
        new ZNativeArray<ZSector>(() => World.Sectors.Count, index => new ZSector(index));

    public IZScriptArray<ZLine> Lines =>
        new ZNativeArray<ZLine>(() => World.Lines.Count, index => new ZLine(index));

    public IZScriptArray<ZSide> Sides =>
        new ZNativeArray<ZSide>(() => World.Sides.Count, index => new ZSide(index));

    /// <summary>
    /// The sector a point is in, which is the reference's <c>Level.PointInSector</c>.
    /// A point outside the map yields the sector its subsector belongs to, exactly as
    /// the reference's BSP lookup does.
    /// </summary>
    public ZSector PointInSector(ZVec2 point)
    {
        Sector sector = World.ToSubsector(point.X, point.Y).Sector;
        return new ZSector(sector.Id);
    }

    /// <summary>
    /// True when a point is inside the map rather than in the void: it must be on the
    /// front side of every one-sided line of its subsector and between that sector's
    /// planes. The reference's <c>Level.IsPointInLevel</c>.
    /// </summary>
    public bool IsPointInLevel(ZVec3 point)
    {
        IWorld world = World;
        Subsector subsector = world.ToSubsector(point.X, point.Y);

        SubsectorSegment[] segments = world.BspTree.Segments;
        for (int i = 0; i < subsector.SegCount; i++)
        {
            SubsectorSegment segment = segments[subsector.SegIndex + i];

            // A two sided line has a sector on both sides, so it cannot border the void.
            if (segment.BackSectorId >= 0)
                continue;

            // A degenerate edge (a node split with no side behind it) borders nothing.
            if (segment.LineId < 0)
                continue;

            // The reference makes its divline from the linedef, not from the render seg:
            // a GL node's edges run clockwise, which can reverse the seg against the line
            // the map declared. P_PointOnDivlineSide answers "back" only when this value is
            // more than EQUAL_EPSILON, and IsPointInMap treats anything else (the front
            // side, including a point on the line) as inside.
            Line line = world.Lines[segment.LineId];
            double side = ((line.Segment.End.X - line.Segment.Start.X) * (point.Y - line.Segment.Start.Y)) -
                          ((line.Segment.End.Y - line.Segment.Start.Y) * (point.X - line.Segment.Start.X));

            if (side > EqualEpsilon)
                return false;
        }

        Sector sector = subsector.Sector;
        Vec2D position = new(point.X, point.Y);

        if (point.Z > sector.Ceiling.Plane.ToZ(position))
            return false;

        return point.Z >= sector.Floor.Plane.ToZ(position);
    }

    /// <summary>
    /// The reference's <c>Vec2Diff</c>, which subtracts through the portal transform.
    /// There are no portals here, so it is the difference.
    /// </summary>
    public ZVec2 Vec2Diff(ZVec2 first, ZVec2 second) => new(first.X - second.X, first.Y - second.Y);

    public ZVec3 Vec3Diff(ZVec3 first, ZVec3 second) =>
        new(first.X - second.X, first.Y - second.Y, first.Z - second.Z);

    /// <summary>
    /// The reference's <c>Vec2Offset</c>, which adds an offset through the portal
    /// transform unless <paramref name="absolute"/> is set. There are no portals here,
    /// so both forms add.
    /// </summary>
    public ZVec2 Vec2Offset(ZVec2 position, ZVec2 offset, bool absolute) =>
        new(position.X + offset.X, position.Y + offset.Y);

    public ZVec3 Vec3Offset(ZVec3 position, ZVec3 offset, bool absolute) =>
        new(position.X + offset.X, position.Y + offset.Y, position.Z + offset.Z);

    /// <summary>
    /// Walks the sectors that carry a tag, which is the reference's replacement for
    /// iterating the sector array and testing each tag.
    /// </summary>
    public ZSectorTagIterator CreateSectorTagIterator(int tag) => new(tag);

    /// <summary>The current world. Always the live one, never a captured reference.</summary>
    private static IWorld World => WorldStatic.World;

    /// <summary>
    /// <c>Level</c> always refers to the world the script is running in, so it is
    /// always valid and every instance is the same level.
    /// </summary>
    public bool IsValid => true;

    public bool SameAs(ZLevelLocals? other) => other != null;

    public override string ToString() => $"LevelLocals({World.MapName})";
}
#pragma warning restore CA1822
