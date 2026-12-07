using System.Collections.Generic;

namespace Cerulion.World.Entities;

/// <summary>
/// A stable walk over the entities that existed when the snapshot was taken.
/// Scripts iterate while spawning and destroying, so a live linked list walk
/// would be unsafe. Ids are resolved through the current world on every step and
/// an entity that died is skipped, which is also how a vanished handle behaves.
/// </summary>
public sealed class EntitySnapshot
{
    private readonly int m_worldId;
    private readonly int[] m_ids;
    private int m_index;

    internal EntitySnapshot(int worldId, int[] ids)
    {
        m_worldId = worldId;
        m_ids = ids;
    }

    public int Count => m_ids.Length;

    /// <summary>
    /// The next entity that still exists, or null when the snapshot is done or
    /// the world it was taken in is gone.
    /// </summary>
    public Entity? Next()
    {
        if (WorldStatic.World.Id != m_worldId)
            return null;

        while (m_index < m_ids.Length)
        {
            int id = m_ids[m_index++];
            Entity? entity = WorldStatic.EntityManager.FindById(id);
            if (entity != null && !entity.IsDisposed)
                return entity;
        }

        return null;
    }
}
