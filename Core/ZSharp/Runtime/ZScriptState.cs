using System;
using System.IO;
using Cerulion.Geometry.Vectors;
using Cerulion.ZSharp.Runtime.Map;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// Save helpers for the script field types that are not a single primitive.
/// Generated code calls these from its <c>SaveScriptState</c> and
/// <c>LoadScriptState</c> overrides, in field order.
/// </summary>
public static class ZScriptState
{
    public static void WriteVector(BinaryWriter writer, ZVec3 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    public static ZVec3 ReadVector(BinaryReader reader) =>
        new(reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble());

    public static void WriteVector2(BinaryWriter writer, ZVec2 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
    }

    public static ZVec2 ReadVector2(BinaryReader reader) => new(reader.ReadDouble(), reader.ReadDouble());

    public static void WriteEntity(BinaryWriter writer, ZEntityRef value) => value.WriteState(writer);

    public static ZEntityRef ReadEntity(BinaryReader reader) => ZEntityRef.ReadState(reader);

    /// <summary>
    /// Writes a geometry handle as its index, with -1 for an invalid one. The index is
    /// stable for the life of a map and is restored with the save, so a handle points at
    /// the same sector, line or side after a load; the world id is re-stamped on read.
    /// </summary>
    /// <remarks>
    /// A handle field's CLR default is null, and <c>mark = null;</c> is legal ZScript, so
    /// the write tolerates it: a null handle is the invalid handle.
    /// </remarks>
    public static void WriteSector(BinaryWriter writer, ZSector? value) => writer.Write(value?.Index() ?? -1);

    public static ZSector ReadSector(BinaryReader reader) => Restore(reader, static index => new ZSector(index));

    public static void WriteLine(BinaryWriter writer, ZLine? value) => writer.Write(value?.Index() ?? -1);

    public static ZLine ReadLine(BinaryReader reader) => Restore(reader, static index => new ZLine(index));

    public static void WriteSide(BinaryWriter writer, ZSide? value) => writer.Write(value?.Index() ?? -1);

    public static ZSide ReadSide(BinaryReader reader) => Restore(reader, static index => new ZSide(index));

    /// <summary>
    /// A handle is valid against the world that loads it, so the world id comes from the
    /// live world rather than from the file.
    /// </summary>
    private static T Restore<T>(BinaryReader reader, Func<int, T> create) where T : class
    {
        int index = reader.ReadInt32();
        return create(index);
    }
}
