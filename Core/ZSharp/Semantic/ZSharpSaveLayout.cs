using System.Collections.Generic;
using System.Text;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// How one script field travels in a behavior's saved state blob.
/// </summary>
/// <remarks>
/// This is the byte layout, not the ZScript type: <c>String</c>, <c>Name</c>,
/// <c>TextureID</c> and <c>Font</c> all save as text and share <see cref="String"/>.
/// The generated writer and reader are both derived from this one classification, so
/// they cannot disagree about what a save contains.
/// </remarks>
public enum ZSharpSaveEncoding
{
    /// <summary>The field has no serialized form and is not part of the blob.</summary>
    NotSaved = 0,

    Bool,
    Int,
    Uint,
    Float,
    Double,
    String,
    Vector3,
    Vector2,
    Color,
    Entity,
    Sector,
    Line,
    Side
}

/// <summary>
/// What a class's saved fields look like, and the signature that identifies that
/// layout in a save.
/// </summary>
/// <remarks>
/// A saved blob is written positionally, so a save has to be able to tell whether
/// the class that wrote it still has the same fields. The signature is that check: a
/// hash of the class's saved field names and their declared types, so a save made
/// before the mod changed the class can be recognized and dropped instead of being
/// read into the wrong fields.
/// </remarks>
public static class ZSharpSaveLayout
{
    // FNV-1a, 64 bit. The exact function does not matter, only that it is stable:
    // it is compared with the signature a save recorded, which may have been
    // written by another build of this engine.
    private const ulong FnvOffset = 14695981039346656037UL;
    private const ulong FnvPrime = 1099511628211UL;

    /// <summary>Terminates one hashed component, so that no two component lists collapse.</summary>
    private const byte ComponentSeparator = 0x1F;

    /// <summary>The fields of <paramref name="boundClass"/> itself that a save carries, in write order.</summary>
    /// <remarks>
    /// Static fields belong to the class rather than to the object and are rebuilt
    /// from their initializers, so they are not part of the blob.
    /// </remarks>
    public static List<ZSharpFieldInfo> SavedFields(ZSharpBoundClass boundClass)
    {
        List<ZSharpFieldInfo> fields = [];
        foreach (var field in boundClass.Fields)
        {
            if (field.Field.IsStatic || EncodingOf(field.Field) == ZSharpSaveEncoding.NotSaved)
                continue;

            fields.Add(field.Field);
        }

        return fields;
    }

    /// <summary>
    /// How a field is stored, or <see cref="ZSharpSaveEncoding.NotSaved"/> when it has
    /// no serialized form. The generated writer and reader switch on this, so a type
    /// that is not classified here is neither written nor read.
    /// </summary>
    public static ZSharpSaveEncoding EncodingOf(ZSharpFieldInfo field)
    {
        // A wrapper class that is not a geometry handle has no serialized form. A class
        // whose fields are saved has already rejected one at bind time; the only classes
        // that reach here are the ones the world rebuilds (a status bar), so the field is
        // simply not part of the blob.
        if (field.Type.Class is { ClrName: not null, Handle: ZSharpHandleKind.None })
            return ZSharpSaveEncoding.NotSaved;

        return field.Type.Kind switch
        {
            ZSharpTypeKind.Bool => ZSharpSaveEncoding.Bool,
            ZSharpTypeKind.Int => ZSharpSaveEncoding.Int,
            ZSharpTypeKind.Uint => ZSharpSaveEncoding.Uint,
            ZSharpTypeKind.Float => ZSharpSaveEncoding.Float,
            ZSharpTypeKind.Double => ZSharpSaveEncoding.Double,
            ZSharpTypeKind.String or ZSharpTypeKind.Name or ZSharpTypeKind.TextureID or ZSharpTypeKind.Font =>
                ZSharpSaveEncoding.String,
            ZSharpTypeKind.Vector3 => ZSharpSaveEncoding.Vector3,
            ZSharpTypeKind.Vector2 => ZSharpSaveEncoding.Vector2,
            ZSharpTypeKind.Color => ZSharpSaveEncoding.Color,
            ZSharpTypeKind.Class or ZSharpTypeKind.Null => field.Type.Class?.Handle switch
            {
                ZSharpHandleKind.Sector => ZSharpSaveEncoding.Sector,
                ZSharpHandleKind.Line => ZSharpSaveEncoding.Line,
                ZSharpHandleKind.Side => ZSharpSaveEncoding.Side,
                _ => ZSharpSaveEncoding.Entity
            },
            _ => ZSharpSaveEncoding.NotSaved
        };
    }

    /// <summary>
    /// The signature of the layout the generated code for <paramref name="boundClass"/>
    /// publishes, or 0 when the class and its generated bases save nothing at all.
    /// </summary>
    /// <remarks>
    /// The generated writer chains <c>base.SaveScriptState</c>, so the outermost base's
    /// fields come first: the chain is hashed root first. A class name is only hashed
    /// when that class actually writes something, which is what makes a subclass that
    /// declares no fields inherit its base's signature instead of computing its own.
    /// A field contributes its name and its declared type, so any edit to the saved
    /// field list changes the signature, including one between two types that happen to
    /// share a byte layout (<c>String</c> and <c>Name</c>). Nothing positional takes
    /// part — not a slot number, not a generated field name — so recompiling the same
    /// script yields the same signature, which is what lets a save survive a rebuild of
    /// the mod it came from.
    /// </remarks>
    public static ulong SignatureOf(ZSharpBoundClass boundClass)
    {
        List<ZSharpBoundClass> chain = [];
        for (ZSharpBoundClass? current = boundClass; current != null; current = current.BehaviorBase)
            chain.Add(current);

        chain.Reverse();

        ulong hash = FnvOffset;
        bool wrote = false;

        foreach (var current in chain)
        {
            List<ZSharpFieldInfo> fields = SavedFields(current);
            if (fields.Count == 0)
                continue;

            hash = Append(hash, current.Name);
            foreach (var field in fields)
            {
                hash = Append(hash, field.Name);
                hash = Append(hash, field.Type.DisplayName);
            }

            wrote = true;
        }

        return wrote ? hash : 0;
    }

    /// <summary>
    /// Hashes one component and a terminator, so that ("ab", "c") and ("a", "bc")
    /// hash differently.
    /// </summary>
    private static ulong Append(ulong hash, string component)
    {
        foreach (byte b in Encoding.UTF8.GetBytes(component))
        {
            hash ^= b;
            hash *= FnvPrime;
        }

        hash ^= ComponentSeparator;
        hash *= FnvPrime;
        return hash;
    }
}
