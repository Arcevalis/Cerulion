using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using Cerulion.Geometry.Vectors;
using NLog;

namespace Cerulion.Resources.Models;

/// <summary>One vertex of a model surface for a given frame.</summary>
public readonly struct Md3Vertex
{
    public readonly Vec3D Position;
    public readonly Vec3D Normal;
    public readonly Vec2D Uv;

    public Md3Vertex(Vec3D position, Vec3D normal, Vec2D uv)
    {
        Position = position;
        Normal = normal;
        Uv = uv;
    }
}

/// <summary>
/// One drawable piece of an MD3 model. Positions are stored per frame, while UVs
/// and triangles are shared by all frames.
/// </summary>
/// <remarks>
/// Normals are rebuilt from the triangle winding instead of read from the file.
/// MD3 normals are stored in a spherical encoding, and some exporters that emit
/// MD3 variant layouts leave the normal block out entirely (RadiusDebug's model
/// is one), so deriving them is both simpler and more robust. Face normals are
/// exactly what a debug model wants anyway.
/// </remarks>
public sealed class Md3Surface
{
    private const double PositionScale = 1.0 / 64.0;

    private readonly short[] m_positions;
    private readonly Vec3D[] m_normals;
    private readonly float[] m_uvs;
    private readonly int m_vertexCount;

    public readonly string Name;
    public readonly string TexturePath;
    public readonly int FrameCount;
    public readonly int VertexCount;
    public readonly int[] Indices;

    internal Md3Surface(string name, string texturePath, int frameCount, int vertexCount,
        short[] positions, Vec3D[] normals, float[] uvs, int[] indices)
    {
        Name = name;
        TexturePath = texturePath;
        FrameCount = frameCount;
        VertexCount = vertexCount;
        m_positions = positions;
        m_normals = normals;
        m_uvs = uvs;
        Indices = indices;
        m_vertexCount = vertexCount;
    }

    /// <summary>
    /// Reads a frame's vertex. A frame outside the surface clamps to the last one,
    /// so a FrameIndex that names a missing frame still draws something.
    /// </summary>
    public Md3Vertex GetVertex(int frame, int index)
    {
        if (index < 0 || index >= m_vertexCount)
            return default;

        if (frame < 0)
            frame = 0;
        if (frame >= FrameCount)
            frame = FrameCount - 1;

        int vertex = frame * m_vertexCount + index;
        int position = vertex * 3;
        int uv = index * 2;

        Vec3D pos = new(m_positions[position] * PositionScale, m_positions[position + 1] * PositionScale,
            m_positions[position + 2] * PositionScale);
        Vec2D texCoord = new(m_uvs[uv], m_uvs[uv + 1]);
        return new Md3Vertex(pos, m_normals[index], texCoord);
    }

    /// <summary>Rebuilds per vertex normals by adding each adjacent triangle's normal.</summary>
    internal static Vec3D[] BuildNormals(short[] positions, int vertexCount, int[] indices)
    {
        Vec3D[] normals = new Vec3D[vertexCount];
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            int a = indices[i];
            int b = indices[i + 1];
            int c = indices[i + 2];

            Vec3D pa = ReadPosition(positions, a);
            Vec3D pb = ReadPosition(positions, b);
            Vec3D pc = ReadPosition(positions, c);
            Vec3D ab = pb - pa;
            Vec3D ac = pc - pa;
            Vec3D normal = new(ab.Y * ac.Z - ab.Z * ac.Y, ab.Z * ac.X - ab.X * ac.Z,
                ab.X * ac.Y - ab.Y * ac.X);
            normals[a] += normal;
            normals[b] += normal;
            normals[c] += normal;
        }

        for (int i = 0; i < normals.Length; i++)
        {
            double length = normals[i].Length();
            normals[i] = length > 0 ? normals[i] / length : new Vec3D(0, 0, 1);
        }

        return normals;
    }

    private static Vec3D ReadPosition(short[] positions, int vertex)
    {
        int position = vertex * 3;
        return new Vec3D(positions[position] * PositionScale, positions[position + 1] * PositionScale,
            positions[position + 2] * PositionScale);
    }
}

/// <summary>
/// An IDP3 (MD3) model. The loader validates offsets against the file length and
/// caps the counts, so a malformed or hostile model is a warning and a skipped
/// model instead of a crash. It accepts the standard 6 byte position layout and
/// the 8 byte layout some exporters write, where bytes 7 and 8 are a packed
/// normal.
/// </summary>
public sealed class Md3Model
{
    private const int HeaderSize = 108;
    private const int FrameSize = 56;
    private const int MaxSurfaces = 64;
    private const int MaxFrames = 256;
    private const int MaxVerticesPerSurface = 65536;
    private const int MaxTrianglesPerSurface = 65536;

    private static readonly Logger Log = LogManager.GetCurrentClassLogger();

    public readonly string Name;
    public readonly IReadOnlyList<Md3Surface> Surfaces;

    private Md3Model(string name, IReadOnlyList<Md3Surface> surfaces)
    {
        Name = name;
        Surfaces = surfaces;
    }

    /// <summary>Loads a model, or returns null with a warning when it is invalid.</summary>
    public static Md3Model? Load(string path, ReadOnlySpan<byte> data)
    {
        if (data.Length < HeaderSize)
        {
            Log.Warn("Model '{0}' is too small to be an MD3 file", path);
            return null;
        }

        if (data[0] != 'I' || data[1] != 'D' || data[2] != 'P' || data[3] != '3')
        {
            Log.Warn("Model '{0}' is not an MD3 file (bad identifier)", path);
            return null;
        }

        int version = ReadInt(data, 4);
        if (version != 15)
        {
            Log.Warn("Model '{0}' uses MD3 version {1}; only version 15 is supported", path, version);
            return null;
        }

        string name = ReadFixedString(data, 8, 64);
        int numFrames = ReadInt(data, 76);
        int numSurfaces = ReadInt(data, 84);
        int ofsFrames = ReadInt(data, 92);
        int ofsSurfaces = ReadInt(data, 100);

        if (numFrames <= 0 || numFrames > MaxFrames)
        {
            Log.Warn("Model '{0}' declares {1} frames, which is out of range", path, numFrames);
            return null;
        }

        if (numSurfaces <= 0 || numSurfaces > MaxSurfaces)
        {
            Log.Warn("Model '{0}' declares {1} surfaces, which is out of range", path, numSurfaces);
            return null;
        }

        if (ofsFrames < 0 || (long)ofsFrames + (long)numFrames * FrameSize > data.Length || ofsSurfaces < 0 ||
            ofsSurfaces >= data.Length)
        {
            Log.Warn("Model '{0}' has frame or surface offsets outside the file", path);
            return null;
        }

        // The header's own end offset is not trusted: some exporters write the
        // start of the last surface block there instead of the file end. Each
        // surface computes its own end from its block offsets, and the file
        // length is the hard cap.
        int fileEnd = data.Length;

        List<Md3Surface> surfaces = [];
        int surfaceStart = ofsSurfaces;
        for (int i = 0; i < numSurfaces; i++)
        {
            Md3Surface? surface = LoadSurface(path, data, surfaceStart, fileEnd, out int nextSurface);
            if (surface == null)
                return null;

            surfaces.Add(surface);
            if (nextSurface <= surfaceStart || nextSurface > data.Length)
            {
                Log.Warn("Model '{0}' has a surface with an invalid end offset", path);
                return null;
            }

            surfaceStart = nextSurface;
        }

        return new Md3Model(name, surfaces);
    }

    private static Md3Surface? LoadSurface(string path, ReadOnlySpan<byte> data, int surfaceStart, int fileEnd,
        out int nextSurface)
    {
        nextSurface = 0;

        // ident, name[64], flags, numFrames, numShaders, numVertices,
        // numTriangles, ofsTriangles, ofsShaders, ofsSt, ofsXyz, ofsNormals,
        // ofsEnd. The last field ends at 112, so a shorter block cannot be a
        // header even though the field before it starts at 108.
        const int surfaceHeaderSize = 112;
        if (surfaceStart + surfaceHeaderSize > data.Length)
        {
            Log.Warn("Model '{0}' has a truncated surface header", path);
            return null;
        }

        if (data[surfaceStart] != 'I' || data[surfaceStart + 1] != 'D' ||
            data[surfaceStart + 2] != 'P' || data[surfaceStart + 3] != '3')
        {
            Log.Warn("Model '{0}' has a surface with a bad identifier", path);
            return null;
        }

        string name = ReadFixedString(data, surfaceStart + 4, 64);
        int numFrames = ReadInt(data, surfaceStart + 72);
        int numShaders = ReadInt(data, surfaceStart + 76);
        int numVertices = ReadInt(data, surfaceStart + 80);
        int numTriangles = ReadInt(data, surfaceStart + 84);
        int ofsTriangles = ReadInt(data, surfaceStart + 88);
        int ofsShaders = ReadInt(data, surfaceStart + 92);
        int ofsSt = ReadInt(data, surfaceStart + 96);
        int ofsXyz = ReadInt(data, surfaceStart + 100);
        int ofsNormals = ReadInt(data, surfaceStart + 104);
        int ofsEnd = ReadInt(data, surfaceStart + 108);

        if (numFrames <= 0 || numFrames > MaxFrames ||
            numVertices <= 0 || numVertices > MaxVerticesPerSurface ||
            numTriangles < 0 || numTriangles > MaxTrianglesPerSurface ||
            numShaders <= 0)
        {
            Log.Warn("Model '{0}' surface '{1}' has counts out of range", path, name);
            return null;
        }

        if (ofsTriangles < 0 || ofsShaders < 0 || ofsSt < 0 || ofsXyz < 0 || ofsNormals < 0)
        {
            Log.Warn("Model '{0}' surface '{1}' has negative offsets", path, name);
            return null;
        }

        // Every offset is relative to the surface start. One larger than the whole
        // file cannot point at anything, and rejecting it here keeps the block
        // end sums below representable.
        if (ofsTriangles > data.Length || ofsShaders > data.Length || ofsSt > data.Length ||
            ofsXyz > data.Length || ofsNormals > data.Length)
        {
            Log.Warn("Model '{0}' surface '{1}' has offsets outside the file", path, name);
            return null;
        }

        // Block ends use 64 bit arithmetic: a malicious count and offset can
        // overflow an int and wrap past the bounds checks below.
        long trianglesEnd = (long)surfaceStart + ofsTriangles + (long)numTriangles * 12;
        long shadersEnd = (long)surfaceStart + ofsShaders + (long)numShaders * 68;
        long stEnd = (long)surfaceStart + ofsSt + (long)numVertices * 8;
        long positionsEnd6 = (long)surfaceStart + ofsXyz + (long)numFrames * numVertices * 6;
        long positionsEnd8 = (long)surfaceStart + ofsXyz + (long)numFrames * numVertices * 8;

        // Positions are either three shorts per vertex or three shorts plus a
        // packed normal. The wider layout has no separate normal block, which is
        // exactly what "the normal offset is the end of the wide vertex block"
        // means. RadiusDebug's model is written that way.
        bool interleavedNormals = ofsNormals == ofsXyz + (long)numFrames * numVertices * 8;
        int positionStride = interleavedNormals ? 8 : 6;
        long positionsEnd = interleavedNormals ? positionsEnd8 : positionsEnd6;

        // ofsEnd is a file offset in the original layout and is sometimes zero or
        // misused. The block ends are authoritative, and ofsEnd is only trusted
        // when it is at least as far as they reach.
        long computedEnd = Math.Max(Math.Max(trianglesEnd, shadersEnd), Math.Max(stEnd, positionsEnd));
        long declaredEnd = surfaceStart + (long)ofsEnd;
        long surfaceEnd = declaredEnd > surfaceStart && declaredEnd <= fileEnd && ofsEnd != 0
            ? Math.Max(declaredEnd, computedEnd)
            : computedEnd;

        // A vertex block that does not fit means the layout was guessed wrong.
        if (positionsEnd > surfaceEnd && !interleavedNormals)
        {
            positionStride = 8;
            positionsEnd = positionsEnd8;
            computedEnd = Math.Max(Math.Max(trianglesEnd, shadersEnd), Math.Max(stEnd, positionsEnd));
            surfaceEnd = declaredEnd > surfaceStart && declaredEnd <= fileEnd && ofsEnd != 0
                ? Math.Max(declaredEnd, computedEnd)
                : computedEnd;
        }

        if (surfaceEnd > data.Length || surfaceEnd > fileEnd)
        {
            Log.Warn("Model '{0}' surface '{1}' has data outside the file", path, name);
            return null;
        }

        nextSurface = (int)surfaceEnd;

        if (trianglesEnd > surfaceEnd || shadersEnd > surfaceEnd || stEnd > surfaceEnd ||
            positionsEnd > surfaceEnd)
        {
            Log.Warn("Model '{0}' surface '{1}' has data outside its own block", path, name);
            return null;
        }

        // The first shader names the surface texture, which is what RadiusDebug
        // relies on.
        string texturePath = ReadFixedString(data, surfaceStart + ofsShaders, 64);

        int[] indices = new int[numTriangles * 3];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = ReadInt(data, surfaceStart + ofsTriangles + i * 4);

        float[] uvs = new float[numVertices * 2];
        for (int i = 0; i < uvs.Length; i++)
            uvs[i] = ReadFloat(data, surfaceStart + ofsSt + i * 4);

        short[] positions = new short[numFrames * numVertices * 3];
        for (int i = 0; i < numFrames * numVertices; i++)
        {
            int source = surfaceStart + ofsXyz + i * positionStride;
            positions[i * 3] = ReadShort(data, source);
            positions[i * 3 + 1] = ReadShort(data, source + 2);
            positions[i * 3 + 2] = ReadShort(data, source + 4);
        }

        for (int i = 0; i < indices.Length; i++)
        {
            if (indices[i] < 0 || indices[i] >= numVertices)
            {
                Log.Warn("Model '{0}' surface '{1}' has a triangle index out of range", path, name);
                return null;
            }
        }

        Vec3D[] normals = Md3Surface.BuildNormals(positions, numVertices, indices);
        return new Md3Surface(name, texturePath, numFrames, numVertices, positions, normals, uvs, indices);
    }

    private static int ReadInt(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));

    private static short ReadShort(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt16LittleEndian(data.Slice(offset, 2));

    private static float ReadFloat(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset, 4));

    private static string ReadFixedString(ReadOnlySpan<byte> data, int offset, int length)
    {
        ReadOnlySpan<byte> span = data.Slice(offset, length);
        int end = span.IndexOf((byte)0);
        if (end < 0)
            end = span.Length;

        return Encoding.ASCII.GetString(span[..end]);
    }
}
