using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// A fixed size array created by a script's initializer list. The length is the
/// number of elements the script wrote, and an out of range index faults the
/// behavior instead of reading past the end.
/// </summary>
public sealed class ZArray<T> : IZScriptArray<T>
{
    private readonly T[] m_items;

    public ZArray(params T[] items)
    {
        m_items = items ?? Array.Empty<T>();
    }

    public int Length => m_items.Length;

    /// <summary>
    /// The reference's <c>Array&lt;T&gt;.Size()</c>, which is what a mod writes in a
    /// loop. It is the same value as <see cref="Length"/>.
    /// </summary>
    public int Size() => m_items.Length;

    public T this[int index]
    {
        get
        {
            CheckIndex(index);
            return m_items[index];
        }
        set
        {
            CheckIndex(index);
            m_items[index] = value;
        }
    }

    private void CheckIndex(int index)
    {
        if ((uint)index >= (uint)m_items.Length)
            throw new ZSharpScriptException($"Array index {index} is out of range (length {m_items.Length})");
    }
}
