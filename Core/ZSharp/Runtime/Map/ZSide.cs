using Cerulion.Resources;
using Cerulion.World;
using Cerulion.World.Geometry.Sides;
using Cerulion.World.Geometry.Walls;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// A <c>Side</c> a script sees: a handle to one of the world's sidedefs. Like
/// <see cref="ZSector"/> it keeps a world id and an index, and an invalid handle is
/// inert.
/// </summary>
/// <remarks>
/// This engine keeps one texture offset per side and applies it to all three tiers,
/// while the reference stores one per tier. Reading the same value for every tier is
/// therefore what the engine actually draws. The wall flags are named fields here
/// rather than the reference's bit mask, so <c>Flags</c> is not exposed: a bit test
/// would report false for a flag the map set.
/// </remarks>
public sealed class ZSide
{
    /// <summary>0 is the top, 1 the middle and 2 the bottom, the reference's <c>Side.ETexpart</c>.</summary>
    private const int MiddleTexture = 1;
    private const int BottomTexture = 2;

    private readonly int m_worldId;
    private readonly int m_index;

    /// <summary>A handle to the side at <paramref name="index"/> in the current world.</summary>
    public ZSide(int index)
    {
        m_worldId = WorldStatic.World.Id;
        m_index = index;
    }

    internal ZSide(int worldId, int index)
    {
        m_worldId = worldId;
        m_index = index;
    }

    /// <summary>An invalid handle, which reports <see cref="IsValid"/> false.</summary>
    internal static ZSide Invalid => new(-1);

    public bool IsValid =>
        WorldStatic.World.Id == m_worldId && m_index >= 0 && m_index < WorldStatic.World.Sides.Count;

    public int Index() => IsValid ? m_index : -1;

    /// <summary>The sector this side faces.</summary>
    public ZSector Sector
    {
        get
        {
            Side? side = Resolve();
            return side == null ? ZSector.Invalid : new ZSector(side.Sector.Id);
        }
    }

    /// <summary>The line this side belongs to.</summary>
    public ZLine Linedef
    {
        get
        {
            Side? side = Resolve();
            return side == null ? ZLine.Invalid : new ZLine(side.Line.Id);
        }
    }

    /// <summary>
    /// The side's light level. The engine keeps it absolute or relative in a separate
    /// flag, and the value here is the raw level, as the reference's <c>Light</c> is.
    /// </summary>
    public int Light => Resolve()?.LightLevel ?? 0;

    /// <summary>
    /// The wall texture on a tier: 0 top, 1 middle, 2 bottom. A wall with no texture
    /// reads as an empty texture name.
    /// </summary>
    public string GetTexture(int which)
    {
        Wall? wall = WallFor(which);
        if (wall == null || wall.TextureHandle <= 0)
            return string.Empty;

        return WorldStatic.World.ArchiveCollection.TextureManager.GetTexture(wall.TextureHandle).Name;
    }

    /// <summary>
    /// The horizontal texture offset. The engine keeps one offset for the whole side and
    /// applies it to every tier, so all three read the same value.
    /// </summary>
    public double GetTextureXOffset(int which) => Resolve()?.Offset.X ?? 0;

    public double GetTextureYOffset(int which) => Resolve()?.Offset.Y ?? 0;

    /// <summary>The tier's horizontal texture scale. The engine normalizes a missing scale to 1.</summary>
    public double GetTextureXScale(int which) => WallFor(which)?.Scale.X ?? 1.0;

    public double GetTextureYScale(int which) => WallFor(which)?.Scale.Y ?? 1.0;

    /// <summary>
    /// Sets a tier's wall texture by name, through the engine so the renderer rebuilds the
    /// wall. The name is looked up in the wall texture namespace, and a name the mapset
    /// does not define leaves the tier as it was.
    /// </summary>
    public void SetTexture(int which, string name)
    {
        Side? side = Resolve();
        if (side != null && ZTexture.TryResolve(name, ResourceNamespace.Textures, out int handle))
            WorldStatic.World.SetSideTexture(side, WallLocationFor(which), handle);
    }

    private Wall? WallFor(int which)
    {
        Side? side = Resolve();
        if (side == null)
            return null;

        return which switch
        {
            0 => side.Upper,
            MiddleTexture => side.Middle,
            BottomTexture => side.Lower,
            _ => side.Middle
        };
    }

    /// <summary>The tier's wall location, matching <see cref="WallFor"/>'s numbering.</summary>
    private static WallLocation WallLocationFor(int which) => which switch
    {
        0 => WallLocation.Upper,
        MiddleTexture => WallLocation.Middle,
        BottomTexture => WallLocation.Lower,
        _ => WallLocation.Middle
    };

    private Side? Resolve()
    {
        IWorld world = WorldStatic.World;
        if (world.Id != m_worldId || m_index < 0 || m_index >= world.Sides.Count)
            return null;

        return world.Sides[m_index];
    }

    public bool SameAs(ZSide? other) =>
        other != null && other.m_worldId == m_worldId && other.m_index == m_index;

    public override string ToString() => IsValid ? $"Side({m_index})" : "Side(none)";
}
