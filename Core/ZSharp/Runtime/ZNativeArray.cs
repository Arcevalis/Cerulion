using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// A live view over an engine collection, such as <c>Level.Sectors</c> or a
/// sector's line list. It never copies: the length and the elements are read from
/// the world each time, so a script sees the same geometry the engine does.
/// </summary>
/// <remarks>
/// Only a native member that owns the collection creates one, and it is created per
/// access. Reads and writes are delegates into that collection, which is what lets
/// <c>Sector.lines</c> be a plain array of handles while <c>Line.args</c> writes
/// back through the line. An index outside the collection faults the behavior, the
/// same way a script-made array does; an element the engine has no object for
/// (a one-sided line's back side) reads as that type's invalid handle.
/// </remarks>
public sealed class ZNativeArray<T> : IZScriptArray<T>
{
    private readonly Func<int> m_length;
    private readonly Func<int, T> m_get;
    private readonly Action<int, T>? m_set;

    public ZNativeArray(Func<int> length, Func<int, T> get, Action<int, T>? set = null)
    {
        m_length = length ?? throw new ArgumentNullException(nameof(length));
        m_get = get ?? throw new ArgumentNullException(nameof(get));
        m_set = set;
    }

    public int Length => m_length();

    public int Size() => Length;

    public T this[int index]
    {
        get
        {
            CheckIndex(index, Length);
            return m_get(index);
        }
        set
        {
            int length = Length;
            CheckIndex(index, length);

            if (m_set == null)
                throw new ZSharpScriptException($"This array is read only (length {length})");

            m_set(index, value);
        }
    }

    private static void CheckIndex(int index, int length)
    {
        if ((uint)index >= (uint)length)
            throw new ZSharpScriptException($"Array index {index} is out of range (length {length})");
    }
}
