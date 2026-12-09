using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Util;
using Cerulion.World;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// A <c>Sector</c> a script sees: a handle to one of the world's sectors. The handle
/// keeps the world id and the sector index, never the engine object, so it cannot
/// keep a disposed map alive and it can be saved as one number.
/// </summary>
/// <remarks>
/// An invalid handle is inert: every read yields a default and every write does
/// nothing, which is the same policy <see cref="ZEntityRef"/> uses for a destroyed
/// entity. A script that checks <c>if (sector)</c> is safe, and one that forgets does
/// not fault the simulation. A stale index (a handle from another load) reports
/// <see cref="IsValid"/> false and <see cref="Index"/> -1.
/// </remarks>
public sealed class ZSector
{
    /// <summary>0 is the floor and 1 the ceiling, the reference's <c>Sector.EPlane</c>.</summary>
    private const int CeilingPosition = 1;

    private readonly int m_worldId;
    private readonly int m_index;

    /// <summary>A handle to the sector at <paramref name="index"/> in the current world.</summary>
    public ZSector(int index)
    {
        m_worldId = WorldStatic.World.Id;
        m_index = index;
    }

    internal ZSector(int worldId, int index)
    {
        m_worldId = worldId;
        m_index = index;
    }

    /// <summary>An invalid handle, which reports <see cref="IsValid"/> false.</summary>
    internal static ZSector Invalid => new(-1);

    public bool IsValid =>
        WorldStatic.World.Id == m_worldId && m_index >= 0 && m_index < WorldStatic.World.Sectors.Count;

    /// <summary>The sector's index, which is the reference's <c>Index()</c> and <c>sectornum</c>.</summary>
    public int Index() => IsValid ? m_index : -1;

    public int Sectornum => Index();

    public int LightLevel => Resolve()?.LightLevel ?? 0;

    /// <summary>
    /// The sector's special, as this engine interprets it. A Doom format map's special is
    /// translated at load into the engine's enumerated type, so a Doom secret sector reads
    /// 73 (the enum's <c>Secret</c>) where the reference would report the map's raw 9. A
    /// Hexen or UDMF map's number is the map's own.
    /// </summary>
    public int Special => (int)(Resolve()?.SectorSpecialType ?? ZDoomSectorSpecialType.None);

    public double Friction => Resolve()?.Friction ?? Constants.DefaultFriction;

    public double Gravity => Resolve()?.Gravity ?? 1.0;

    public ZSecPlane FloorPlane => new(m_worldId, m_index, ceiling: false);

    public ZSecPlane CeilingPlane => new(m_worldId, m_index, ceiling: true);

    /// <summary>The sector's lines, as a live view of handles.</summary>
    public IZScriptArray<ZLine> Lines
    {
        get
        {
            Sector? sector = Resolve();
            return sector == null
                ? new ZNativeArray<ZLine>(static () => 0, static _ => ZLine.Invalid)
                : new ZNativeArray<ZLine>(() => sector.Lines.Length, index => new ZLine(sector.Lines[index].Id));
        }
    }

    /// <summary>
    /// The floor height at the sector's centre point, which is the reference's
    /// <c>CenterFloor()</c>. For a sloped sector it is the plane's value there, not
    /// the plane's Z at the origin.
    /// </summary>
    public double CenterFloor()
    {
        Sector? sector = Resolve();
        return sector == null ? 0.0 : sector.Floor.Plane.ToZ(CenterSpot(sector));
    }

    public double CenterCeiling()
    {
        Sector? sector = Resolve();
        return sector == null ? 0.0 : sector.Ceiling.Plane.ToZ(CenterSpot(sector));
    }

    /// <summary>
    /// How many tags the sector carries, which counts the first tag and the extra
    /// ones the engine keeps for Hexen-style line tags.
    /// </summary>
    public int CountTags()
    {
        Sector? sector = Resolve();
        if (sector == null)
            return 0;

        return (sector.Tag != Sector.NoTag ? 1 : 0) + sector.MoreTags.Length;
    }

    /// <summary>The <paramref name="index"/>th tag, or 0 when there is none.</summary>
    public int GetTag(int index)
    {
        Sector? sector = Resolve();
        if (sector == null || index < 0)
            return 0;

        if (sector.Tag != Sector.NoTag)
        {
            if (index == 0)
                return sector.Tag;

            index--;
        }

        return index < sector.MoreTags.Length ? sector.MoreTags[index] : 0;
    }

    /// <summary>
    /// The flat on a plane: 0 is the floor and 1 the ceiling, the reference's
    /// <c>Sector.floor</c> and <c>Sector.ceiling</c>. A plane with no flat reads as an
    /// empty texture name.
    /// </summary>
    public string GetTexture(int position)
    {
        SectorPlane? plane = Plane(position);
        return plane == null ? string.Empty : TextureName(plane.TextureHandle);
    }

    public int GetLightLevel() => LightLevel;

    /// <summary>
    /// The plane's texture offset, which is the value the renderer uses. The engine
    /// keeps one offset per plane, so both the floor and the ceiling read their own.
    /// </summary>
    public double GetXOffset(int position) => Plane(position)?.RenderOffsets.Offset.X ?? 0.0;

    public double GetYOffset(int position) => Plane(position)?.RenderOffsets.Offset.Y ?? 0.0;

    /// <summary>
    /// The plane's texture scale. The engine stores zero for "not scaled", which is the
    /// reference's 1.0, so that is what reads back.
    /// </summary>
    public double GetXScale(int position) => ScaleOrOne(Plane(position)?.RenderOffsets.Scale.X ?? 0.0);

    public double GetYScale(int position) => ScaleOrOne(Plane(position)?.RenderOffsets.Scale.Y ?? 0.0);

    private static double ScaleOrOne(double scale) => scale == 0.0 ? 1.0 : scale;

    private static string TextureName(int handle)
    {
        if (handle <= 0)
            return string.Empty;

        return WorldStatic.World.ArchiveCollection.TextureManager.GetTexture(handle).Name;
    }

    /// <summary>
    /// The reference's <c>sector_t::centerspot</c>: the middle of the sector's
    /// bounding box when it has more than three lines, otherwise the average of the
    /// line endpoints. Both are computed at map load in the reference.
    /// </summary>
    private static Vec2D CenterSpot(Sector sector)
    {
        Line[] lines = sector.Lines;

        if (lines.Length > 3)
        {
            double left = double.MaxValue;
            double right = double.MinValue;
            double bottom = double.MaxValue;
            double top = double.MinValue;

            foreach (Line line in lines)
            {
                Extend(line.Segment.Start);
                Extend(line.Segment.End);
            }

            return new Vec2D((left + right) * 0.5, (bottom + top) * 0.5);

            void Extend(Vec2D point)
            {
                left = Math.Min(left, point.X);
                right = Math.Max(right, point.X);
                bottom = Math.Min(bottom, point.Y);
                top = Math.Max(top, point.Y);
            }
        }

        if (lines.Length > 0)
        {
            double x = 0;
            double y = 0;
            foreach (Line line in lines)
            {
                x += line.Segment.Start.X + line.Segment.End.X;
                y += line.Segment.Start.Y + line.Segment.End.Y;
            }

            return new Vec2D(x / (2.0 * lines.Length), y / (2.0 * lines.Length));
        }

        return Vec2D.Zero;
    }

    /// <summary>The floor or ceiling plane, or null when the handle is stale.</summary>
    private SectorPlane? Plane(int position)
    {
        Sector? sector = Resolve();
        if (sector == null)
            return null;

        return position == CeilingPosition ? sector.Ceiling : sector.Floor;
    }

    /// <summary>The engine sector, or null when the handle is stale.</summary>
    private Sector? Resolve()
    {
        IWorld world = WorldStatic.World;
        if (world.Id != m_worldId || m_index < 0 || m_index >= world.Sectors.Count)
            return null;

        return world.Sectors[m_index];
    }

    public bool SameAs(ZSector? other) =>
        other != null && other.m_worldId == m_worldId && other.m_index == m_index;

    public override string ToString() => IsValid ? $"Sector({m_index})" : "Sector(none)";
}
