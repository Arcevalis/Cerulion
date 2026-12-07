using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Cerulion.Resources.Models;
using FluentAssertions;
using Xunit;

namespace Cerulion.Tests.Unit.Model;

/// <summary>
/// The MD3 reader. The fixture is built in code so the test owns every byte and
/// does not depend on a binary asset.
/// </summary>
public class Md3ModelTests
{
    private const int HeaderSize = 108;
    private const int FrameSize = 56;

    [Fact(DisplayName = "MD3 loader reads a single surface model")]
    public void LoadsSurface()
    {
        byte[] data = BuildModel();

        Md3Model? model = Md3Model.Load("models/test.md3", data);

        model.Should().NotBeNull();
        model!.Name.Should().Be("testmodel");
        model.Surfaces.Should().HaveCount(1);

        Md3Surface surface = model.Surfaces[0];
        surface.TexturePath.Should().Be("models/test.png");
        surface.VertexCount.Should().Be(3);
        surface.FrameCount.Should().Be(1);
        surface.Indices.Should().Equal(0, 1, 2);

        Md3Vertex vertex = surface.GetVertex(0, 0);
        vertex.Position.X.Should().BeApproximately(64.0 / 64.0, 0.0001);
        vertex.Position.Y.Should().BeApproximately(0, 0.0001);
        vertex.Position.Z.Should().BeApproximately(0, 0.0001);
        vertex.Uv.X.Should().BeApproximately(0, 0.0001);
        vertex.Uv.Y.Should().BeApproximately(0, 0.0001);
    }

    [Fact(DisplayName = "MD3 loader clamps a frame outside the surface")]
    public void ClampsFrame()
    {
        Md3Model model = Md3Model.Load("models/test.md3", BuildModel())!;

        Md3Vertex vertex = model.Surfaces[0].GetVertex(5, 0);
        vertex.Position.X.Should().BeApproximately(1.0, 0.0001);
    }

    [Fact(DisplayName = "MD3 loader rejects a bad identifier")]
    public void RejectsBadIdentifier()
    {
        byte[] data = BuildModel();
        data[0] = (byte)'X';

        Md3Model.Load("models/test.md3", data).Should().BeNull();
    }

    [Fact(DisplayName = "MD3 loader rejects a truncated file")]
    public void RejectsTruncated()
    {
        byte[] data = BuildModel();
        byte[] truncated = data[..(data.Length - 20)];

        Md3Model.Load("models/test.md3", truncated).Should().BeNull();
    }

    [Fact(DisplayName = "MD3 loader rejects a triangle index out of range")]
    public void RejectsBadIndex()
    {
        byte[] data = BuildModel();
        // The first triangle index sits right after the surface header and shader.
        int surface = HeaderSize + FrameSize;
        int triangles = surface + 112 + 68;
        BitConverter.GetBytes(99).CopyTo(data, triangles);

        Md3Model.Load("models/test.md3", data).Should().BeNull();
    }

    [Fact(DisplayName = "MD3 loader rejects a surface header cut before its end offset")]
    public void RejectsSurfaceHeaderWindow()
    {
        byte[] data = BuildModel();

        // 108 is where the last header field starts, not where the header ends.
        // The reader must not read ofsEnd from outside the file.
        int surface = HeaderSize + FrameSize;
        byte[] truncated = data[..(surface + 110)];

        Md3Model.Load("models/test.md3", truncated).Should().BeNull();
    }

    [Fact(DisplayName = "MD3 loader rejects an offset outside the file instead of throwing")]
    public void RejectsHostileOffset()
    {
        byte[] data = BuildModel();
        int surface = HeaderSize + FrameSize;

        // ofsTriangles past the end of the file would overflow an int sum.
        BitConverter.GetBytes(int.MaxValue).CopyTo(data, surface + 88);

        Md3Model.Load("models/test.md3", data).Should().BeNull();
    }

    [Fact(DisplayName = "MD3 loader reads the interpolated 8 byte vertex layout")]
    public void LoadsInterleavedLayout()
    {
        // RadiusDebug's exporter writes 8 byte vertices (a packed normal in the
        // last two bytes) and points the normal offset at the end of that block.
        byte[] data = BuildModel(wideVertices: true);

        Md3Model? model = Md3Model.Load("models/test.md3", data);

        model.Should().NotBeNull();
        model!.Surfaces[0].GetVertex(0, 0).Position.X.Should().BeApproximately(1.0, 0.0001);
        model.Surfaces[0].GetVertex(0, 2).Position.Z.Should().BeApproximately(1.0, 0.0001);
    }

    [Fact(DisplayName = "MD3 loader reads the real RadiusDebug model")]
    public void LoadsRadiusDebug()
    {
        byte[]? data = ReadRealWorldModel();
        if (data == null)
        {
            // The asset is copied with the test output; skip rather than fail when
            // the suite is run from a directory without it.
            return;
        }

        Md3Model? model = Md3Model.Load("models/RadiusDebug/RadiusDebug.md3", data);

        model.Should().NotBeNull();
        model!.Surfaces.Should().HaveCount(1);
        model.Surfaces[0].VertexCount.Should().Be(24);
        model.Surfaces[0].Indices.Should().HaveCount(36);

        // A hundred unit cube around the origin, quantized to 1/64.
        for (int i = 0; i < model.Surfaces[0].VertexCount; i++)
        {
            Md3Vertex vertex = model.Surfaces[0].GetVertex(0, i);
            Math.Abs(vertex.Position.X).Should().BeLessThanOrEqualTo(101);
            Math.Abs(vertex.Position.Y).Should().BeLessThanOrEqualTo(101);
            vertex.Position.Z.Should().BeInRange(-1, 101);
        }
    }

    private static byte[]? ReadRealWorldModel()
    {
        string path = Path.Combine("Resources", "realworld.zip");
        if (!File.Exists(path))
            return null;

        using ZipArchive outer = ZipFile.OpenRead(path);
        ZipArchiveEntry? pk3 = outer.GetEntry("radiusdebug.pk3");
        if (pk3 == null)
            return null;

        using Stream pk3Stream = pk3.Open();
        using MemoryStream pk3Memory = new();
        pk3Stream.CopyTo(pk3Memory);
        pk3Memory.Position = 0;

        using ZipArchive inner = new(pk3Memory, ZipArchiveMode.Read);
        ZipArchiveEntry? model = inner.GetEntry("models/RadiusDebug/RadiusDebug.md3");
        if (model == null)
            return null;

        using Stream modelStream = model.Open();
        using MemoryStream modelMemory = new();
        modelStream.CopyTo(modelMemory);
        return modelMemory.ToArray();
    }

    /// <summary>
    /// Builds a one frame, one surface, one triangle model: a triangle with
    /// vertices at (1,0,0), (0,1,0) and (0,0,1).
    /// </summary>
    private static byte[] BuildModel(bool wideVertices = false)
    {
        int vertexStride = wideVertices ? 8 : 6;
        int surfaceStart = HeaderSize + FrameSize;
        int shaderStart = surfaceStart + 112;
        int triangleStart = shaderStart + 68;
        int stStart = triangleStart + 12;
        int xyzStart = stStart + 3 * 8;
        int normalStart = xyzStart + 3 * vertexStride;
        int surfaceEnd = wideVertices ? normalStart : normalStart + 3 * 4;
        int total = surfaceEnd;

        byte[] data = new byte[total];
        using MemoryStream stream = new(data);
        using BinaryWriter writer = new(stream);

        // Header.
        writer.Write(Encoding.ASCII.GetBytes("IDP3"));
        writer.Write(15);
        WriteString(writer, "testmodel", 64);
        writer.Write(0); // flags
        writer.Write(1); // frames
        writer.Write(0); // tags
        writer.Write(1); // surfaces
        writer.Write(0); // skins
        writer.Write(HeaderSize + FrameSize); // ofsFrames
        writer.Write(0); // ofsTags
        writer.Write(surfaceStart); // ofsSurfaces
        writer.Write(total); // ofsEnd

        // Frame.
        stream.Position = HeaderSize + FrameSize;
        WriteString(writer, "frame0", 16);
        for (int i = 0; i < 3; i++)
            writer.Write(0); // mins
        for (int i = 0; i < 3; i++)
            writer.Write(0); // maxs
        for (int i = 0; i < 3; i++)
            writer.Write(0); // origin
        writer.Write(0.0f); // radius

        // Surface header.
        stream.Position = surfaceStart;
        writer.Write(Encoding.ASCII.GetBytes("IDP3"));
        WriteString(writer, "triangle", 64);
        writer.Write(0); // flags
        writer.Write(1); // frames
        writer.Write(1); // shaders
        writer.Write(3); // vertices
        writer.Write(1); // triangles
        writer.Write(triangleStart - surfaceStart);
        writer.Write(shaderStart - surfaceStart);
        writer.Write(stStart - surfaceStart);
        writer.Write(xyzStart - surfaceStart);
        writer.Write(normalStart - surfaceStart);
        writer.Write(surfaceEnd - surfaceStart);

        // Shader.
        stream.Position = shaderStart;
        WriteString(writer, "models/test.png", 64);
        writer.Write(0);

        // Triangle.
        writer.Write(0);
        writer.Write(1);
        writer.Write(2);

        // UVs.
        writer.Write(0.0f);
        writer.Write(0.0f);
        writer.Write(1.0f);
        writer.Write(0.0f);
        writer.Write(0.0f);
        writer.Write(1.0f);

        // Positions, quantized to 1/64.
        if (wideVertices)
        {
            WritePosition(writer, 64, 0, 0);
            writer.Write((short)0);
            WritePosition(writer, 0, 64, 0);
            writer.Write((short)0);
            WritePosition(writer, 0, 0, 64);
            writer.Write((short)0);
        }
        else
        {
            WritePosition(writer, 64, 0, 0);
            WritePosition(writer, 0, 64, 0);
            WritePosition(writer, 0, 0, 64);

            // The loader rebuilds normals from the triangle, so this block only
            // has to exist.
            for (int i = 0; i < 3; i++)
            {
                writer.Write((short)0);
                writer.Write((short)0);
            }
        }

        return data;
    }

    private static void WritePosition(BinaryWriter writer, short x, short y, short z)
    {
        writer.Write(x);
        writer.Write(y);
        writer.Write(z);
    }

    private static void WriteString(BinaryWriter writer, string text, int length)
    {
        byte[] bytes = Encoding.ASCII.GetBytes(text);
        writer.Write(bytes);
        for (int i = bytes.Length; i < length; i++)
            writer.Write((byte)0);
    }
}
