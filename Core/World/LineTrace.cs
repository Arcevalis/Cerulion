using System;
using Cerulion.Geometry.Vectors;
using Cerulion.Util;
using Cerulion.World.Entities;
using Cerulion.World.Geometry.Lines;
using Cerulion.World.Geometry.Sectors;

namespace Cerulion.World;

/// <summary>
/// The flags a script's line trace accepts. The values are the reference port's
/// <c>TRF_*</c> bits (<c>ELineTraceFlags</c>), so a script passes an engine constant
/// straight through and this enum never has to be translated.
/// </summary>
[Flags]
public enum LineTraceOptions
{
    None = 0,

    /// <summary><c>offsetforward</c>, <c>offsetside</c> and <c>offsetz</c> are world coordinates.</summary>
    AbsolutePosition = 1,

    /// <summary>The two horizontal offsets are relative to the trace's angle instead of the actor's axes.</summary>
    AbsoluteOffset = 2,

    /// <summary>Keep tracing past actors of the shooter's own definition.</summary>
    ThroughSpecies = 4,

    /// <summary>Keep tracing past every actor.</summary>
    ThroughActors = 8,

    /// <summary>Ignore a line's <c>ML_BLOCKEVERYTHING</c> flag.</summary>
    ThroughBlockingLines = 16,

    /// <summary>Ignore a line's <c>ML_BLOCKHITSCAN</c> flag.</summary>
    ThroughHitscanLines = 32,

    /// <summary>A sky surface is a miss rather than a hit.</summary>
    NoSky = 64,

    /// <summary>Consider every actor, not only the shootable ones.</summary>
    AllActors = 128,

    /// <summary>Consider solid actors as well as shootable ones.</summary>
    SolidActors = 256,

    /// <summary>A line's <c>ML_BLOCKUSE</c> flag blocks the trace.</summary>
    BlockUse = 512,

    /// <summary>
    /// The lines that block the shooter itself, chosen from its own flags, also block the
    /// trace. Without it only the geometry (and the two flags above) decides.
    /// </summary>
    BlockSelf = 1024
}

/// <summary>
/// What a line trace hit. The values are the reference port's <c>ETraceResult</c>, and
/// only the five a <c>LineTrace</c> can return are named: it never asks for portal
/// reporting, so a portal crossing is not a result here.
/// </summary>
public enum LineTraceHitType
{
    None = 0,
    Floor = 1,
    Ceiling = 2,
    Wall = 3,
    Actor = 4
}

/// <summary>
/// What one script line trace found. The engine fills it, and the script sees it as
/// <c>FLineTraceData</c>.
/// </summary>
/// <remarks>
/// It is a class so a script can declare one and hand it to <c>LineTrace</c> by
/// reference, which is what the reference's <c>out FLineTraceData</c> means. The
/// reference's <c>Hit3DFloor</c> has no counterpart: this engine models a 3D floor as a
/// sector plane, so a hit on one is reported as a floor or ceiling with
/// <see cref="HitSector"/> set and no 3D floor handle.
/// </remarks>
public sealed class LineTraceData
{
    /// <summary>What was hit, as <see cref="LineTraceHitType"/>.</summary>
    public LineTraceHitType HitType;

    /// <summary>The actor that was hit, or null.</summary>
    public Entity? HitActor;

    /// <summary>The line that was hit. Only a wall hit sets it, as in the reference.</summary>
    public Line? HitLine;

    /// <summary>The sector the trace was in when it stopped.</summary>
    public Sector? HitSector;

    /// <summary>
    /// Which side of <see cref="HitLine"/> the trace hit: 0 is the line's front side, 1 its
    /// back, which is the reference's <c>LineSide</c>.
    /// </summary>
    public int LineSide;

    /// <summary>
    /// The sidedef texture the trace hit: 0 is the top, 1 the middle, 2 the bottom, which is
    /// the reference's <c>LinePart</c>. It is 0 unless a wall was hit.
    /// </summary>
    public int LinePart;

    /// <summary>0 when a floor was hit, 1 when a ceiling was, which is the reference's field.</summary>
    public int SectorPlane;

    /// <summary>The texture handle of the surface, or <see cref="Constants.NoTextureIndex"/>.</summary>
    public int TextureHandle = Constants.NoTextureIndex;

    /// <summary>Where the trace stopped. On a miss this is the end of the ray.</summary>
    public Vec3D HitLocation;

    /// <summary>The unit direction the trace travelled in, which is the reference's <c>HitDir</c>.</summary>
    public Vec3D HitDir;

    /// <summary>How far the trace travelled, in map units, along <see cref="HitDir"/>.</summary>
    public double Distance;

    /// <summary>
    /// Portal crossings. Always 0: this engine has no line or sector portals in the
    /// reference's sense, so a trace never crosses one.
    /// </summary>
    public int NumPortals;

    /// <summary>Clears every field, so a reused result cannot report the previous call.</summary>
    public void Reset()
    {
        HitType = LineTraceHitType.None;
        HitActor = null;
        HitLine = null;
        HitSector = null;
        LineSide = 0;
        LinePart = 0;
        SectorPlane = 0;
        TextureHandle = Constants.NoTextureIndex;
        HitLocation = Vec3D.Zero;
        HitDir = Vec3D.Zero;
        Distance = 0;
        NumPortals = 0;
    }
}
