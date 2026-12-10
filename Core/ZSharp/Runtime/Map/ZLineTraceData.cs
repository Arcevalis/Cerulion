using Cerulion.World;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// The script's <c>FLineTraceData</c>: what one <c>Actor.LineTrace</c> call found.
/// </summary>
/// <remarks>
/// <para>
/// The reference declares this as a struct with <c>native</c> fields and passes it to
/// <c>LineTrace</c> as an <c>out</c> parameter, which is a pointer in its VM. Here it is a
/// CLR reference like every other wrapper, which is what makes the reference's <c>out</c>
/// work without any ref plumbing: a script declares one, the engine fills it, and the
/// script reads it. That also means an assignment between two of them shares the object
/// instead of copying the fields, which is the one place this type does not behave like
/// the reference's value.
/// </para>
/// <para>
/// It owns one engine result and refills it in place, so a trace per tic allocates nothing
/// after the local is declared. A value that outlives its world reads inert defaults, the
/// same policy the geometry handles follow, because the surfaces it names are indices into
/// the world it was filled from.
/// </para>
/// </remarks>
public sealed class ZLineTraceData
{
    private readonly int m_worldId;
    private readonly LineTraceData m_data = new();

    /// <summary>A new, empty result. The script declares one and hands it to every trace.</summary>
    public ZLineTraceData()
    {
        m_worldId = WorldStatic.World.Id;
    }

    /// <summary>The engine result this wrapper belongs to, which the world fills in place.</summary>
    internal LineTraceData Data => m_data;

    /// <summary>
    /// True while the result still describes the current world. A result is not a handle, but
    /// its fields name surfaces by index, so one from an earlier map reads inert defaults and
    /// reports false here, exactly as a stale geometry handle does. The binder emits a truth
    /// test for every wrapper class, and this is what one on a trace result means.
    /// </summary>
    public bool IsValid => Current;

    /// <summary>
    /// The reference's <c>ETraceResult</c>: 0 none, 1 floor, 2 ceiling, 3 wall, 4 actor.
    /// </summary>
    public int HitType => Current ? (int)m_data.HitType : 0;

    /// <summary>The actor that was hit, or the null handle.</summary>
    public ZEntityRef HitActor => Current ? ZEntityRef.From(m_data.HitActor) : ZEntityRef.None;

    /// <summary>The line that was hit. Only a wall hit fills it, as in the reference.</summary>
    public ZLine HitLine => Current && m_data.HitLine != null ? new ZLine(m_data.HitLine.Id) : ZLine.Invalid;

    /// <summary>The sector the trace was in when it stopped.</summary>
    public ZSector HitSector =>
        Current && m_data.HitSector != null ? new ZSector(m_data.HitSector.Id) : ZSector.Invalid;

    /// <summary>
    /// The texture of the surface that was hit, by name, or the empty string. The reference
    /// hands out a resolved <c>TextureID</c>; this engine resolves the name the same way
    /// every other texture read does.
    /// </summary>
    public string HitTexture => Current ? TextureName(m_data.TextureHandle) : string.Empty;

    /// <summary>Where the trace stopped. On a miss it is the end of the ray.</summary>
    public ZVec3 HitLocation => Current
        ? new ZVec3(m_data.HitLocation.X, m_data.HitLocation.Y, m_data.HitLocation.Z)
        : ZVec3.Zero;

    /// <summary>The unit direction the trace travelled in.</summary>
    public ZVec3 HitDir => Current
        ? new ZVec3(m_data.HitDir.X, m_data.HitDir.Y, m_data.HitDir.Z)
        : ZVec3.Zero;

    /// <summary>How far the trace travelled along <see cref="HitDir"/>.</summary>
    public double Distance => Current ? m_data.Distance : 0;

    /// <summary>Portal crossings, always 0: this engine has none a trace could cross.</summary>
    public int NumPortals => Current ? m_data.NumPortals : 0;

    /// <summary>Which side of <see cref="HitLine"/> was hit: 0 the front side, 1 the back.</summary>
    public int LineSide => Current ? m_data.LineSide : 0;

    /// <summary>
    /// Which of the side's textures the wall hit: 0 the top, 1 the middle, 2 the bottom. It is
    /// 0 unless a wall was hit.
    /// </summary>
    public int LinePart => Current ? m_data.LinePart : 0;

    /// <summary>0 for a floor hit, 1 for a ceiling.</summary>
    public int SectorPlane => Current ? m_data.SectorPlane : 0;

    /// <summary>True when <paramref name="other"/> is this same result.</summary>
    public bool SameAs(ZLineTraceData? other) => ReferenceEquals(this, other);

    /// <summary>Whether the world this result was filled from is still the current one.</summary>
    private bool Current => WorldStatic.World.Id == m_worldId;

    private static string TextureName(int handle) => handle <= 0
        ? string.Empty
        : WorldStatic.World.ArchiveCollection.TextureManager.GetTexture(handle).Name;

    public override string ToString() => $"FLineTraceData({HitType})";
}
