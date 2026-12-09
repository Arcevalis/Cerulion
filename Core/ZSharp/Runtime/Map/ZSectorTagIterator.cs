using System;
using System.Collections.Generic;
using Cerulion.World;
using Cerulion.World.Geometry.Sectors;

namespace Cerulion.ZSharp.Runtime.Map;

/// <summary>
/// The sectors that carry a tag, which is what <c>Level.CreateSectorTagIterator</c>
/// returns in the reference. <c>Next()</c> yields a sector index and then -1.
/// </summary>
/// <remarks>
/// The matching sectors are collected when the iterator is created, because this
/// engine never adds or removes sectors at run time, so the set cannot change while a
/// script walks it.
/// </remarks>
public sealed class ZSectorTagIterator
{
    private readonly int m_worldId;
    private readonly int[] m_sectors;
    private int m_position = -1;

    internal ZSectorTagIterator(int tag)
    {
        IWorld world = WorldStatic.World;
        m_worldId = world.Id;

        List<int> sectors = [];
        foreach (Sector sector in world.Sectors)
        {
            if (sector.Tag == tag || Array.IndexOf(sector.MoreTags, tag) >= 0)
                sectors.Add(sector.Id);
        }

        m_sectors = [.. sectors];
    }

    /// <summary>The next sector index, or -1 when the walk is done.</summary>
    public int Next()
    {
        // A handle from an earlier load must not report sectors of the new map.
        if (WorldStatic.World.Id != m_worldId)
            return -1;

        m_position++;
        return m_position < m_sectors.Length ? m_sectors[m_position] : -1;
    }

    /// <summary>
    /// An iterator is always a live object, so a truth test on one is true. It is here
    /// because a wrapper class has to answer the tests the binder emits for every class.
    /// </summary>
#pragma warning disable CA1822 // The script API is instance shaped.
    public bool IsValid => true;
#pragma warning restore CA1822

    /// <summary>Identity, which is the reference's <c>==</c> on two objects.</summary>
    public bool SameAs(ZSectorTagIterator? other) => other != null && ReferenceEquals(this, other);

    public override string ToString() => $"SectorTagIterator({m_sectors.Length})";
}
