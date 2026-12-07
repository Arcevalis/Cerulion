using System;
using System.Globalization;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The trailing arguments of a <c>vararg</c> native call, as the generated code
/// boxes them.
/// </summary>
/// <remarks>
/// A ZScript vararg call is a flat list whose meaning depends on the callee: a
/// draw call reads it as <c>DTA_Tag, value, DTA_Tag, value, …</c>. Nothing here
/// knows which tags a call accepts, so every reader is total: a missing value or
/// a value of the wrong kind reads as the type's default instead of throwing.
/// The callee then reports the problem once, in engine terms, rather than
/// faulting the class with a boxed <see cref="InvalidCastException"/>.
/// </remarks>
public readonly struct ZVarArgs
{
    private readonly object?[]? m_values;

    public ZVarArgs(object?[]? values)
    {
        m_values = values;
    }

    public static ZVarArgs Empty => default;

    public int Count => m_values?.Length ?? 0;

    public bool IsEmpty => Count == 0;

    /// <summary>
    /// The index of the value that follows the first occurrence of
    /// <paramref name="tag"/>, or -1 when the tag is absent. Tags are a flat
    /// <c>name, value</c> list, so the value of a tag is always the next slot.
    /// </summary>
    public int IndexOfValue(int tag)
    {
        int count = Count;
        for (int i = 0; i + 1 < count; i += 2)
        {
            if (Int32(i) == tag)
                return i + 1;
        }

        return -1;
    }

    /// <summary>True when the flat list contains <paramref name="tag"/>.</summary>
    public bool Has(int tag) => IndexOfValue(tag) >= 0;

    /// <summary>Reads the value at <paramref name="index"/> as an integer.</summary>
    public long Int(int index) => ValueAt(index) switch
    {
        int value => value,
        uint value => value,
        long value => value,
        double value => (long)value,
        float value => (long)value,
        bool value => value ? 1 : 0,
        string value => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : 0,
        _ => 0
    };

    /// <summary>Reads the value at <paramref name="index"/> as a (clamped) int.</summary>
    public int Int32(int index)
    {
        long value = Int(index);
        return value is < int.MinValue or > int.MaxValue ? 0 : (int)value;
    }

    /// <summary>Reads the value at <paramref name="index"/> as a double.</summary>
    public double Double(int index) => ValueAt(index) switch
    {
        double value => value,
        float value => value,
        int value => value,
        uint value => value,
        long value => value,
        bool value => value ? 1 : 0,
        string value => double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
            ? parsed
            : 0,
        _ => 0
    };

    /// <summary>
    /// Reads the value at <paramref name="index"/> as a bool. A number is true when
    /// it is not zero, which is how ZScript treats a flag written as <c>1</c>.
    /// </summary>
    public bool Bool(int index) => ValueAt(index) switch
    {
        bool value => value,
        string value => !string.IsNullOrEmpty(value),
        null => false,
        _ => Int(index) != 0
    };

    /// <summary>Reads the value at <paramref name="index"/> as a string.</summary>
    public string String(int index) => ValueAt(index) switch
    {
        string value => value,
        null => string.Empty,
        double value => value.ToString("R", CultureInfo.InvariantCulture),
        float value => value.ToString("R", CultureInfo.InvariantCulture),
        bool value => value ? "true" : "false",
        IFormattable value => value.ToString(null, CultureInfo.InvariantCulture),
        object value => value.ToString() ?? string.Empty
    };

    /// <summary>The raw boxed value, or null when the index is out of range.</summary>
    public object? ValueAt(int index)
    {
        if (m_values == null || index < 0 || index >= m_values.Length)
            return null;

        return m_values[index];
    }

    /// <summary>
    /// True when the value at <paramref name="index"/> is a number. A tag that
    /// expects a number but receives a string or an object is reported by the
    /// callee instead of being coerced.
    /// </summary>
    public bool IsNumber(int index) =>
        ValueAt(index) is int or uint or long or double or float or bool;

    /// <summary>True when the value at <paramref name="index"/> is a string.</summary>
    public bool IsString(int index) => ValueAt(index) is string;
}
