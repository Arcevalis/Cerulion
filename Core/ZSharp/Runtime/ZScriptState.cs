using System.IO;
using Cerulion.Geometry.Vectors;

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
}
