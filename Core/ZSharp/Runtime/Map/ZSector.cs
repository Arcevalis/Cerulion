using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Graphics;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.Resources;
using Cerulion.Util;
using Cerulion.World;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;
using Cerulion.World.Physics;
using Cerulion.World.Special.SectorMovement;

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

    /// <summary>The reference's <c>EMoveResult</c>, which <c>MoveFloor</c> and <c>MoveCeiling</c> report.</summary>
    private const int MoveOk = 0;
    private const int MoveCrushed = 1;
    private const int MovePastDest = 2;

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

    /// <summary>
    /// The sector's light, which the reference declares as a plain writable field and
    /// this engine writes through <see cref="IWorld.SetSectorLightLevel"/>, the same
    /// setter every light special uses, so the renderer's light pass sees it.
    /// </summary>
    /// <remarks>
    /// The engine's setter also writes both planes' light, so a later plane-only write is
    /// what a reader sees afterwards, and a plane light set earlier is lost. That is the
    /// engine's own model (its light specials behave the same way), and it differs from
    /// the reference, whose sector setter touches only the sector's field.
    /// </remarks>
    public int LightLevel
    {
        get => Resolve()?.LightLevel ?? 0;
        set
        {
            if (Resolve() is { } sector)
                WorldStatic.World.SetSectorLightLevel(sector, ClampLight(value));
        }
    }

    /// <summary>
    /// The sector's special, as this engine interprets it. A Doom format map's special is
    /// translated at load into the engine's enumerated type, so a Doom secret sector reads
    /// 73 (the enum's <c>Secret</c>) where the reference would report the map's raw 9. A
    /// Hexen or UDMF map's number is the map's own.
    /// </summary>
    public int Special => (int)(Resolve()?.SectorSpecialType ?? ZDoomSectorSpecialType.None);

    /// <summary>
    /// The sector's friction, which the reference declares as a writable field. It is a
    /// physics value with no renderer state behind it, so the write is the engine's own
    /// <see cref="Sector.SetFriction"/> and needs no reconciliation pass.
    /// </summary>
    public double Friction
    {
        get => Resolve()?.Friction ?? Constants.DefaultFriction;
        set => Resolve()?.SetFriction(value);
    }

    /// <summary>The sector's gravity, written through the engine so the save keeps it.</summary>
    public double Gravity
    {
        get => Resolve()?.Gravity ?? 1.0;
        set
        {
            if (Resolve() is { } sector)
                WorldStatic.World.SetSectorGravity(sector, value);
        }
    }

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

    /// <summary>The reference's <c>SetLightLevel</c>, which clamps to the sector's short.</summary>
    public void SetLightLevel(int lightLevel) => LightLevel = lightLevel;

    /// <summary>
    /// The reference's <c>ChangeLightLevel</c>, which adds to the current level and clamps
    /// the sum rather than the argument.
    /// </summary>
    public void ChangeLightLevel(int delta)
    {
        if (Resolve() is { } sector)
            WorldStatic.World.SetSectorLightLevel(sector, ClampLight(sector.LightLevel + delta));
    }

    /// <summary>
    /// One plane's light, which is the flat's own light level and may differ from the
    /// sector's after <see cref="SetPlaneLight"/>.
    /// </summary>
    public int GetPlaneLight(int position) => Plane(position)?.LightLevel ?? 0;

    /// <summary>
    /// Sets one plane's light through the engine's plane setter. The reference writes the
    /// plane field directly and does not clamp; the cast to the engine's <c>short</c> is
    /// the same one the sector setter applies.
    /// </summary>
    public void SetPlaneLight(int position, int level)
    {
        Sector? sector = Resolve();
        if (sector == null)
            return;

        if (position == CeilingPosition)
            WorldStatic.World.SetSectorCeilingLightLevel(sector, ClampLight(level));
        else
            WorldStatic.World.SetSectorFloorLightLevel(sector, ClampLight(level));
    }

    public void SetXOffset(int position, double offset) =>
        SetOffset(position, offset, Plane(position)?.RenderOffsets.Offset.Y ?? 0.0);

    public void SetYOffset(int position, double offset) =>
        SetOffset(position, Plane(position)?.RenderOffsets.Offset.X ?? 0.0, offset);

    public void AddXOffset(int position, double offset)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null)
            SetOffset(position, plane.RenderOffsets.Offset.X + offset, plane.RenderOffsets.Offset.Y);
    }

    public void AddYOffset(int position, double offset)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null)
            SetOffset(position, plane.RenderOffsets.Offset.X, plane.RenderOffsets.Offset.Y + offset);
    }

    /// <summary>Sets the horizontal scale, leaving the vertical one alone.</summary>
    public void SetXScale(int position, double scale)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null)
            WorldStatic.World.SetSectorPlaneScale(plane, new Vec2D(scale, plane.RenderOffsets.Scale.Y));
    }

    /// <summary>Sets the vertical scale, leaving the horizontal one alone.</summary>
    public void SetYScale(int position, double scale)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null)
            WorldStatic.World.SetSectorPlaneScale(plane, new Vec2D(plane.RenderOffsets.Scale.X, scale));
    }

    /// <summary>
    /// The plane's texture rotation, in degrees, which is what the reference's <c>SetAngle</c>
    /// takes. The engine keeps the rotation in radians, so the value is converted the same
    /// way every other script angle is (<see cref="MathHelper.ToRadians"/>).
    /// </summary>
    public void SetAngle(int position, double degrees)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null)
            WorldStatic.World.SetSectorPlaneAngle(plane, MathHelper.ToRadians(degrees));
    }

    /// <summary>
    /// Sets a plane's flat by name. Unlike the reference, whose argument is a handle the
    /// mod already resolved, the name is looked up in the flat namespace, and a name the
    /// mapset does not define leaves the plane as it was.
    /// </summary>
    public void SetTexture(int position, string name)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null && ZTexture.TryResolve(name, ResourceNamespace.Flats, out int handle))
            WorldStatic.World.SetPlaneTexture(plane, handle);
    }

    /// <summary>
    /// The reference's <c>SetFade</c>: the colour of the sector's fog. The engine keeps
    /// the colour and the density together, so the current density is passed back in.
    /// </summary>
    public void SetFade(int color)
    {
        Sector? sector = Resolve();
        if (sector == null)
            return;

        // The engine keeps a fog colour with no alpha, so the colour is built without one
        // and the engine's own SetFog normalizes it the same way.
        var fade = new Color(0, (byte)ZColors.Red(color), (byte)ZColors.Green(color), (byte)ZColors.Blue(color));
        WorldStatic.World.SetSectorFogColor(sector, fade, sector.FogDensity);
    }

    /// <summary>The reference's <c>SetFogDensity</c>, keeping the sector's fog colour.</summary>
    public void SetFogDensity(int density)
    {
        if (Resolve() is { } sector)
            WorldStatic.World.SetSectorFogColor(sector, sector.FogColor, density);
    }

    /// <summary>
    /// One step of a floor move, which is the reference's <c>MoveFloor</c>.
    /// </summary>
    /// <remarks>
    /// <paramref name="dest"/> is the reference's destination <em>plane distance</em> (<c>D</c>),
    /// not a height: a flat floor's <c>D</c> is the negated height and a flat ceiling's is the
    /// height, and a mod reads the current one from <c>floorplane.D</c>. It is converted here
    /// through the plane normal, which is the exact inverse of the reference's
    /// <c>PointToDist</c> (this engine builds flat sector planes, so the tuned path is only
    /// reached by a plane the engine does not currently create).
    /// <paramref name="speed"/> is a positive height per call and <paramref name="direction"/>
    /// picks the sign: -1 down and 1 up, which are the only two the reference handles; anything
    /// else moves nothing. A negative <paramref name="crush"/> means the move does not crush
    /// anything. <paramref name="instant"/> is accepted because the reference declares it, but it
    /// is not implemented: the reference uses it to snap the entities a plane carries instead of
    /// interpolating them, which this engine's mover does not distinguish.
    /// </remarks>
    public int MoveFloor(double speed, double dest, int crush, int direction, bool hexencrush, bool instant = false) =>
        MovePlane(SectorPlaneFace.Floor, speed, dest, crush, direction, hexencrush);

    /// <summary>
    /// One step of a ceiling move, which is the reference's <c>MoveCeiling</c>. The reference
    /// has no <c>instant</c> argument here, and neither does this.
    /// </summary>
    public int MoveCeiling(double speed, double dest, int crush, int direction, bool hexencrush) =>
        MovePlane(SectorPlaneFace.Ceiling, speed, dest, crush, direction, hexencrush);

    private int MovePlane(SectorPlaneFace face, double speed, double dest, int crush, int direction,
        bool hexencrush)
    {
        Sector? sector = Resolve();
        if (sector == null)
            return MoveOk;

        // The reference's switch has only these two cases; any other direction falls through it
        // without moving and reports ok.
        MoveDirection moveDirection = direction switch
        {
            -1 => MoveDirection.Down,
            1 => MoveDirection.Up,
            _ => MoveDirection.None
        };

        SectorPlane plane = sector.GetSectorPlane(face);

        // This engine stores a plane with an upward normal (D = -height) whichever plane it is,
        // while the reference's ceiling plane is the same plane seen from below, so its normal
        // and D are negated. The conversion below is the inverse of the reference's
        // PointToDist over that orientation, which is how a mod computes the value it passes.
        double orientation = face == SectorPlaneFace.Ceiling ? -1.0 : 1.0;
        double normalZ = plane.Plane.C * orientation;
        double startD = plane.Plane.D * orientation;
        if (moveDirection == MoveDirection.None || normalZ == 0.0)
            return MoveOk;

        double destZ = plane.Z + ((startD - dest) / normalZ);

        CrushData? crushData = crush < 0
            ? null
            : new CrushData(hexencrush ? ZDoomCrushMode.Hexen : ZDoomCrushMode.DoomWithSlowDown, crush);

        SectorMoveStatus status =
            WorldStatic.World.MoveSectorPlane(plane, moveDirection, speed, destZ, crushData);

        // The reference reports the step that reached the destination as pastdest, even when it
        // crushed or blocked something on the way, and reports crushed only for a step that was
        // stopped before the destination; a blocked mid step therefore reads as MOVE_CRUSHED.
        if (plane.Z == destZ)
            return MovePastDest;

        if ((status & (SectorMoveStatus.Crushed | SectorMoveStatus.Blocked | SectorMoveStatus.Stop)) != 0)
            return MoveCrushed;

        return MoveOk;
    }

    private void SetOffset(int position, double x, double y)
    {
        SectorPlane? plane = Plane(position);
        if (plane != null)
            WorldStatic.World.SetSectorPlaneOffset(plane, new Vec2D(x, y));
    }

    /// <summary>
    /// The reference clamps a light level to the engine's short range, not to 0..255: a
    /// sector may be darker than 0 and brighter than 255, and the renderer clamps only
    /// when it converts to a byte.
    /// </summary>
    private static short ClampLight(int level) =>
        (short)Math.Clamp(level, short.MinValue, short.MaxValue);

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
