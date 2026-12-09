using Cerulion.Maps.Specials;
using Cerulion.Maps.Specials.ZDoom;
using Cerulion.World;
using Cerulion.World.Geometry.Lines;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// A <c>Line</c> a script sees: a handle to one of the world's lines. Like
/// <see cref="ZSector"/> it keeps a world id and an index, and an invalid handle is
/// inert.
/// </summary>
/// <remarks>
/// The reference's <c>v1</c>/<c>v2</c> are <c>Vertex</c> references and this engine
/// has no shared vertex pool: a line stores its own segment. They are therefore a
/// <c>Vector2</c> here, which is the reference's <c>Vertex.p</c>; a mod that reads
/// <c>l.v1.p</c> gets an unknown member instead of a wrong value.
/// </remarks>
public sealed class ZLine
{
    private readonly int m_worldId;
    private readonly int m_index;

    /// <summary>A handle to the line at <paramref name="index"/> in the current world.</summary>
    public ZLine(int index)
    {
        m_worldId = WorldStatic.World.Id;
        m_index = index;
    }

    internal ZLine(int worldId, int index)
    {
        m_worldId = worldId;
        m_index = index;
    }

    /// <summary>An invalid handle, which reports <see cref="IsValid"/> false.</summary>
    internal static ZLine Invalid => new(-1);

    public bool IsValid =>
        WorldStatic.World.Id == m_worldId && m_index >= 0 && m_index < WorldStatic.World.Lines.Count;

    public int Index() => IsValid ? m_index : -1;

    /// <summary>The first endpoint, as the reference's <c>Vertex.p</c>.</summary>
    public ZVec2 V1
    {
        get
        {
            Line? line = Resolve();
            return line == null ? ZVec2.Zero : new ZVec2(line.Segment.Start.X, line.Segment.Start.Y);
        }
    }

    public ZVec2 V2
    {
        get
        {
            Line? line = Resolve();
            return line == null ? ZVec2.Zero : new ZVec2(line.Segment.End.X, line.Segment.End.Y);
        }
    }

    /// <summary>The precalculated <c>v2 - v1</c>, which is the reference's <c>delta</c>.</summary>
    public ZVec2 Delta
    {
        get
        {
            Line? line = Resolve();
            return line == null ? ZVec2.Zero : new ZVec2(line.Segment.Delta.X, line.Segment.Delta.Y);
        }
    }

    /// <summary>
    /// The line's special number. A Doom format map's special is translated to the
    /// engine's Hexen-style code at load, exactly as the reference does, so this is the
    /// number a mod compares against in both map formats.
    /// </summary>
    /// <remarks>
    /// A write replaces the special and keeps the line's arguments, which is what the
    /// reference's field write does. It goes through
    /// <see cref="IWorld.SetLineSpecial"/> so the blockmap's "this line has a special"
    /// flag follows, or a hitscan would never reach the line with the new special.
    /// </remarks>
    public int Special
    {
        get => (int)(Resolve()?.Special.LineSpecialType ?? ZDoomLineSpecialType.None);
        set
        {
            if (Resolve() is { } line)
                WorldStatic.World.SetLineSpecial(line, (ZDoomLineSpecialType)value, line.Args);
        }
    }

    public ZSector FrontSector
    {
        get
        {
            Line? line = Resolve();
            return line == null ? ZSector.Invalid : new ZSector(line.Front.Sector.Id);
        }
    }

    /// <summary>The back sector, or an invalid handle for a one sided line.</summary>
    public ZSector BackSector
    {
        get
        {
            Line? line = Resolve();
            return line?.Back == null ? ZSector.Invalid : new ZSector(line.Back.Sector.Id);
        }
    }

    /// <summary>
    /// The two sides, the reference's <c>sidedef[2]</c>. The second element is an
    /// invalid handle for a one sided line.
    /// </summary>
    public IZScriptArray<ZSide> Sidedef
    {
        get
        {
            Line? line = Resolve();
            if (line == null)
                return new ZNativeArray<ZSide>(static () => 2, static _ => ZSide.Invalid);

            return new ZNativeArray<ZSide>(static () => 2, index => index == 0
                ? new ZSide(line.Front.Id)
                : line.Back == null ? ZSide.Invalid : new ZSide(line.Back.Id));
        }
    }

    /// <summary>
    /// The five special arguments, the reference's <c>args[5]</c>. This is a live view, so
    /// an element write reaches the line the specials read, and it flags the line so the
    /// change is saved. The reference declares one integer per argument; this engine also
    /// keeps a string form of the first one for UDMF, so writing the integer clears that
    /// form rather than leaving two values for the same argument.
    /// </summary>
    public IZScriptArray<int> Args
    {
        get
        {
            Line? line = Resolve();
            if (line == null)
            {
                // A stale handle must stay inert, an element write included: the view
                // keeps its length so a loop over it still terminates.
                return new ZNativeArray<int>(static () => 5, static _ => 0, static (_, _) => { });
            }

            return new ZNativeArray<int>(static () => 5, index => ReadArg(line.Args, index),
                (index, value) => WriteArg(line, index, value));
        }
    }

    /// <summary>Translucency, where 0 is invisible and 1 opaque.</summary>
    public double Alpha => Resolve()?.Alpha ?? 1.0;

    /// <summary>The line's health, which a shootable line's special can reduce.</summary>
    public int GetHealth() => Resolve()?.ObjectHealth.Health ?? 0;

    /// <summary>
    /// The reference's <c>SetHealth</c>. A line that had no health gets its own value
    /// here, so a script can arm a line the map never made destructible; the engine owns
    /// the write because the default health value is one shared instance.
    /// </summary>
    public void SetHealth(int health)
    {
        if (Resolve() is { } line)
            WorldStatic.World.SetLineHealth(line, health);
    }

    public int GetHealthGroup() => Resolve()?.ObjectHealth.HealthGroup ?? 0;

    private static int ReadArg(SpecialArgs args, int index) => index switch
    {
        0 => args.Arg0,
        1 => args.Arg1,
        2 => args.Arg2,
        3 => args.Arg3,
        4 => args.Arg4,
        _ => 0
    };

    private static void WriteArg(Line line, int index, int value)
    {
        switch (index)
        {
            case 0:
                line.Args.Arg0 = value;
                line.Args.Arg0Str = null;
                break;
            case 1:
                line.Args.Arg1 = value;
                break;
            case 2:
                line.Args.Arg2 = value;
                break;
            case 3:
                line.Args.Arg3 = value;
                break;
            case 4:
                line.Args.Arg4 = value;
                break;
            default:
                return;
        }

        line.DataChanges |= LineDataTypes.Args;
    }

    private Line? Resolve()
    {
        IWorld world = WorldStatic.World;
        if (world.Id != m_worldId || m_index < 0 || m_index >= world.Lines.Count)
            return null;

        return world.Lines[m_index];
    }

    public bool SameAs(ZLine? other) =>
        other != null && other.m_worldId == m_worldId && other.m_index == m_index;

    public override string ToString() => IsValid ? $"Line({m_index})" : "Line(none)";
}
