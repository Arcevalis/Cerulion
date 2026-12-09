using Cerulion.World;
using Cerulion.World.Entities;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The iterator ZScript's <c>ThinkerIterator.Create</c> returns. It walks a
/// snapshot, so a script that spawns or destroys entities while iterating cannot
/// corrupt the walk, and a destroy is skipped like a vanished handle.
/// </summary>
public sealed class ZThinkerIterator
{
    private readonly EntitySnapshot m_snapshot;
    private readonly string? m_className;

    public ZThinkerIterator(string className)
    {
        m_snapshot = WorldStatic.EntityManager.CreateSnapshot();

        // "Actor" and "Thinker" mean every entity in this engine.
        m_className = string.IsNullOrEmpty(className) ||
                      className.Equals("Actor", System.StringComparison.OrdinalIgnoreCase) ||
                      className.Equals("Thinker", System.StringComparison.OrdinalIgnoreCase)
            ? null
            : className;
    }

    /// <summary>The next matching entity, or an invalid handle at the end.</summary>
    public ZEntityRef Next()
    {
        Entity? entity;
        while ((entity = m_snapshot.Next()) != null)
        {
            if (m_className == null || entity.Definition.IsType(m_className))
                return ZEntityRef.From(entity);
        }

        return ZEntityRef.None;
    }

    /// <summary>
    /// An iterator is always a live object, so a truth test on one is true. It is here
    /// because a wrapper class has to answer the tests the binder emits for every class.
    /// </summary>
#pragma warning disable CA1822 // The script API is instance shaped.
    public bool IsValid => true;
#pragma warning restore CA1822

    /// <summary>Identity, which is the reference's <c>==</c> on two objects.</summary>
    public bool SameAs(ZThinkerIterator? other) => other != null && ReferenceEquals(this, other);
}
