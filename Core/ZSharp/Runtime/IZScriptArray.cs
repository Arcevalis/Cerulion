namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// The shape a ZScript <c>Array&lt;T&gt;</c> has at run time. A script cannot tell
/// the two implementations apart: <see cref="ZArray{T}"/> is a fixed size array a
/// script built from an initializer list, and <see cref="ZNativeArray{T}"/> is a live
/// view over an engine collection such as <c>Level.Sectors</c>.
/// </summary>
/// <remarks>
/// The reference declares one array type for both, so the binder keeps one array
/// type too and the generated code declares these variables as this interface.
/// Only the two members the reference lets a script use are here: indexing and
/// <c>Size()</c>. The mutation methods (<c>Push</c>, <c>Pop</c>, <c>Resize</c>,
/// <c>Clear</c>, …) stay unsupported so a mod gets an unknown member rather than a
/// silent no-op.
/// </remarks>
public interface IZScriptArray<T>
{
    /// <summary>The number of elements. An engine view reads it live.</summary>
    int Length { get; }

    /// <summary>The reference's <c>Array&lt;T&gt;.Size()</c>.</summary>
    int Size();

    /// <summary>
    /// The element at <paramref name="index"/>. An index outside the array faults
    /// the behavior (the generated code reports it as <c>ZS0020</c>) instead of
    /// reading past the end.
    /// </summary>
    T this[int index] { get; set; }
}
